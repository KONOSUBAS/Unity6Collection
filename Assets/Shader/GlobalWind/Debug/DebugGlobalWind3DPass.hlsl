#ifndef DEBUG_GLOBAL_WIND_3D_PASS_INCLUDED
#define DEBUG_GLOBAL_WIND_3D_PASS_INCLUDED

#include "Assets/Shader/GlobalWind/SampleGlobalWind3D.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

CBUFFER_START(UnityPerMaterial)
    float _BaseSize;
    float _MaxSpeed;
CBUFFER_END

#if SHADER_TARGET >= 45
    StructuredBuffer<float4> _PositionOffset;
#endif

struct Attributes
{
    float4 positionOS : POSITION;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 windDir    : TEXCOORD0;
};

Varyings DebugWindPassVertex(Attributes input, uint instanceID : SV_InstanceID)
{
    Varyings output = (Varyings)0;

    #if SHADER_TARGET >= 45
        float4 data = _PositionOffset[instanceID];
    #else
        float4 data = 0;
    #endif

    float3 instancePos = data.xyz + _WindVolumeCenterPosition.xyz;
    float4 windData = SampleWindVolume(float4(data + _WindVolumeCenterPosition).xyz);

    float speed = windData.w;
    float3 windDir = windData.xyz;
    output.windDir = windDir;

    // 构建旋转矩阵：从 +Y 旋转到 windDir
    float3 meshUp = float3(0, 1, 0);
    float cosA = dot(meshUp, windDir);
    float3 axis = cross(meshUp, windDir);
    float axisLen = length(axis);
    axis = axisLen > 0.001 ? axis / axisLen : float3(1, 0, 0);
    float s = sqrt(max(0.0, 1.0 - cosA * cosA));
    float c = cosA;
    float t = 1.0 - c;
    float3x3 rot = float3x3(
        t * axis.x * axis.x + c,           t * axis.x * axis.y - axis.z * s,  t * axis.x * axis.z + axis.y * s,
        t * axis.x * axis.y + axis.z * s,  t * axis.y * axis.y + c,           t * axis.y * axis.z - axis.x * s,
        t * axis.x * axis.z - axis.y * s,  t * axis.y * axis.z + axis.x * s,  t * axis.z * axis.z + c
    );

    // 沿风向（Y轴=长度方向）拉伸，风速越大三角越长
    float stretch = _BaseSize * (0.5 + saturate(speed / max(_MaxSpeed, 0.001)) * 2.0);
    float3 scaled = input.positionOS.xyz;
    scaled.y *= stretch;
    scaled.xz *= _BaseSize;

    float3 rotated = mul(rot, scaled);
    float3 positionWS = instancePos + rotated;
    output.positionCS = TransformWorldToHClip(positionWS);

    return output;
}

half4 DebugWindPassFragment(Varyings input) : SV_Target
{
    // 颜色 = 风向映射到 [0,1]
    half3 col = input.windDir * 0.5 + 0.5;
    return half4(col, 1.0);
}

#endif
