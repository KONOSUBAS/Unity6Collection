#ifndef PLANTS_LIB_INPUT_INCLUDED
#define PLANTS_LIB_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../EnvironmentInteraction/EnvironmentInteractionCommon.hlsl"
#if defined(LOD_FADE_CROSSFADE)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

// 原项目溶解/近裁等宏：标准 URP 工程下关闭
#ifndef DISSOLVE_OBJECT_SLICE
#define DISSOLVE_OBJECT_SLICE 0
#endif
#ifndef DISSOLVE_OBJECT
#define DISSOLVE_OBJECT 0
#endif
#define APPLY_DISSOLVE_SLICE_VERTEX(o, positionWS)
#define APPLY_DISSOLVE_SLICE_CLIP(slicePos, uv)
#define APPLY_DISSOLVE_CLIP(uv)
#define APPLY_DISSOLVE_COLOR(color)
#define APPLY_DISSOLVE_SLICE_COLOR(color)
#define DISSOLVE_SLICE_COORD(idx)
#define P10_APPLY_NEARFADE_CROSSFADE(positionCS)

void ApplyGlobalSnow(float3 worldPos, float3 worldPos2, half3 normalWS, half3 normalWS2, float height,
	inout half3 baseColor, inout half smoothness, half3 normalTS, half ao, half one, half upDot, half stableMask, inout half coverageMetallic)
{
}

CBUFFER_START(UnityPerMaterial)
	half _WindPower;
	half _Cutoff;
	half _TransShadow;
	half _ClipFadeIntensity;
	half3 _Color;
	half _ColorBlend;
	half _AOMin;
	half _AOMax;
	half _SubsurfaceIntensity;
	half _TransmissionIntensity;
	half3 _SubsurfaceColor;
	half _ShadowStrength;
	half3 _OcclusionColor;
	half3 _TintHighlightColor;
	// ── FoliageWind 参数（与 FoliageWindInput 字段 1:1 对应） ──────────────────
	half2 _WindDirWS;            // 风向水平分量（x=WorldX, y=WorldZ）
	half _WindDirY;              // 风向世界 Y（上下）；0 则与旧版纯水平风一致
	half _WindTimeSpeed;         // windTimeSpeed  风噪声时间推进速度
	half _WindNoiseUVScale;      // windNoiseUVScale  风噪声 UV 缩放
	half _TrunkFrequency;        // trunkFrequency  主干摆动频率
	half _TrunkAmplitude;        // trunkAmplitude  主干摆动幅度（度）
	half _TrunkMaskThreshold;    // trunkMaskThreshold  根部遮罩阈值
	half _BranchMultiplier;      // branchMultiplier  枝干摆动幅度
	half _LeafAmplitude;         // leafAmplitude  叶片颤动幅度
	half _LeafFrequency;         // leafFrequency  叶片颤动频率
	// ── 草地专用（保留，供 GrassShader/PlantsShader 使用，树木 shader 不暴露）─
	half _PivotAOStrength;       // 草地根部 AO 遮罩范围
	half _BendAmplitude;         // 草地弯曲幅度（CalculateOffsetPos）
	half _InteractionAmplitude;  // 草地环境交互强度
	half _MotionNoiseTilling;    // 草地 NoiseSample UV 缩放（树木用 _WindNoiseUVScale）
	half _MotionSpeed;           // 草地 NoiseSample 时间缩放（树木用 _WindTimeSpeed）
	half _FlutterAmplitude;      // 草地颤动幅度（树木用 _LeafAmplitude）
	// ─────────────────────────────────────────────────────────────────────────
	half _NormalUpDirWeight;
	half4 _BaseMap_ST;
	half4 _MaskMap_ST;
	half _Roughness;
	half _OcclusionStrength;
	half _NormalScale;
	half3 _EmissionColor;
	half _Dither;
	half _NoiseScale;
	half _NoiseJitter;
	half _NoiseSize;
	half3 _NoiseColor;
	half3 _PivotPositionOffset;
	half4 _TerrainPos;
	half _TerrainColorBlend;
	half _SnowEnable;
	half _SnowFoliageUpDotFloor;
	half _SnowFoliageStableMask;
CBUFFER_END

TEXTURE2D(_BaseMap);              SAMPLER(sampler_BaseMap);
TEXTURE2D(_NormalMap);            SAMPLER(sampler_NormalMap);
TEXTURE2D(_GlobalNoise);          SAMPLER(sampler_GlobalNoise);
TEXTURE2D(_MaskMap);              SAMPLER(sampler_MaskMap);
TEXTURE2D(_CameraDepthTexture);   SAMPLER(sampler_CameraDepthTexture);

#ifdef _TERRAIN_COLOR_BLEND
TEXTURE2D(_TerrainColorMap);      SAMPLER(sampler_TerrainColorMap);
#endif

float3 _LightDirection;
float3 _LightPosition;

struct VertexInput
{
	float4 positionOS : POSITION;
	float3 normalOS : NORMAL;
	float4 tangentOS : TANGENT;
	float4 vertexCol : COLOR;
	float4 uv : TEXCOORD0;
#if defined(LIGHTMAP_ON)
	float4 staticLightmapUV : TEXCOORD1;
#endif
	float4 uv3 : TEXCOORD2;
#if defined(DYNAMICLIGHTMAP_ON)
	float4 dynamicLightmapUV : TEXCOORD3;
#endif
#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	UNITY_VERTEX_INPUT_INSTANCE_ID
#endif
};

struct VertexOutput
{
	float4 positionCS : SV_POSITION;
	float4 lightmapUVOrVertexSH : TEXCOORD0;
	half4 fogFactorAndVertexLight : TEXCOORD1;
#ifdef NORMAL_TEX
	float4 normalWS : TEXCOORD2;
	float4 tangentWS : TEXCOORD3;
	float4 bitangentWS : TEXCOORD4;
#else
	float3 normalWS : TEXCOORD2;
	float3 positionWS : TEXCOORD3;
#endif
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
	float4 shadowCoord : TEXCOORD5;
#endif
#if defined(DYNAMICLIGHTMAP_ON)
	float2 dynamicLightmapUV : TEXCOORD6;
#endif
	float2 uv : TEXCOORD7;
	half tintHighlight : TEXCOORD8;
	float4 color : TEXCOORD9;
	float3 positionOS_Coverage : TEXCOORD12;
	float3 normalOS_Coverage : TEXCOORD13;
#if DISSOLVE_OBJECT_SLICE
	DISSOLVE_SLICE_COORD(11)
#endif
#ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
	uint instanceID : TEXCOORD10;
#else
	UNITY_VERTEX_INPUT_INSTANCE_ID
#endif
};

#define _Specular (0.04,0.04,0.04)
#define _EnvironmentReflectionStrength 0.1
#define _AmbientStrength 0.2
#define _AddLightIntensity 1.0
#define _LightDirWrapToNormal 0.0
#define _Metallic 0

#if SHADER_TARGET >= 45
StructuredBuffer<float3x4> _PivotMatrixBuffer;
#endif

struct PlantsAttributes
{
	float4 positionOS : POSITION;
	float3 normalOS : NORMAL;
	float2 texcoord : TEXCOORD0;
	half4 vertexCol : COLOR;
	float4 uv3 : TEXCOORD2;
#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	UNITY_VERTEX_INPUT_INSTANCE_ID
#endif
};

struct PlantsVaryings
{
	float2 uv : TEXCOORD0;
	float4 positionCS : SV_POSITION;
	float3 positionWS : TEXCOORD1;
#if DISSOLVE_OBJECT_SLICE
	DISSOLVE_SLICE_COORD(2)
#endif
#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	UNITY_VERTEX_INPUT_INSTANCE_ID
#endif
};

#endif // PLANTS_LIB_INPUT_INCLUDED
