#ifndef P10_ENVIRONMENT_INTERACTION_PASS_INPUT_INCLUDED
#define P10_ENVIRONMENT_INTERACTION_PASS_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

//https://developer.download.nvidia.cn/cg/pack.html
v2f vert(appdata input)
{
    v2f output;

    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);
    half3 viewDirWS = GetWorldSpaceViewDir(vertexInput.positionWS);
    output.normalWS = half4(normalInput.normalWS, viewDirWS.x);
    output.tangentWS = half4(normalInput.tangentWS, viewDirWS.y);
    output.bitangentWS = half4(normalInput.bitangentWS, viewDirWS.z);

    output.positionCS = vertexInput.positionCS;
    output.uv = input.uv;
    output.color = input.color;

    output.screenUv = (vertexInput.positionCS.xy / vertexInput.positionCS.w) * 0.5 + 0.5;

    return output;
}

// 边缘渐隐, 防止拍不到的地方突然消失
half GetEdgeFadeAlpha(half2 screenUv)
{
    half screenUvDis = distance(screenUv, half2(0.5, 0.5));
    half edgeAlpha = smoothstep(0.45, 0.5, screenUvDis);
    return edgeAlpha;
}

half4 fragRt0(v2f input, half facing : VFACE) : SV_Target
{
    half4 normalTS = SAMPLE_TEXTURE2D(_BrushNormalMap, sampler_BrushNormalMap, TRANSFORM_TEX(input.uv, _BrushNormalMap));
    normalTS.xy = (normalTS.xy * 2 - 1) * _BrushNormalScale;
    normalTS.z = (1 - normalTS.z) * 2 - 1;
    half height = normalTS.a;

    normalTS *= facing;
    normalTS *= input.color.r;
    normalTS *= height;

    half4 foamMap = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, TRANSFORM_TEX(input.uv, _FoamMap));
    half foam = foamMap.r;
    foam *= input.color.g;
    foam *= _FoamColor.r * _FoamColor.a;
    
    half edgeAlpha = GetEdgeFadeAlpha(input.screenUv);
    
    half4 output= 0;
    output.xyz = lerp(normalTS.xyz, float3(0, 0, 0), edgeAlpha);
    output.w = lerp(foam, 0, edgeAlpha);
    
    return output;
}

half fragRt1(v2f input) : SV_Target
{
    half output = 0;

    half4 maskMap = 0;
    maskMap = SAMPLE_TEXTURE2D(_Mask1Map, sampler_Mask1Map, TRANSFORM_TEX(input.uv, _Mask1Map));
    // float factor = length(input.uv - float2(0.5, 0.5));
    // maskMap.r = lerp(_BlueTearMaxValue, 0, smoothstep(0, _BlueTearSize * 2, factor * factor));
    float blueTear = maskMap.r * input.color.r * _BlueTearIntensity;

    output.r = blueTear;

    half edgeAlpha = GetEdgeFadeAlpha(input.screenUv);
    output = lerp(output, 0, edgeAlpha);

    return output;
}

#endif