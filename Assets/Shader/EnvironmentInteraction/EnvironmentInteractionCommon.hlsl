#ifndef ENVIRONMENT_INTERACTION_COMMON_INCLUDED
#define ENVIRONMENT_INTERACTION_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

TEXTURE2D(_EnvironmentInteractionTexture0);
float4 _EnvironmentInteractionTexture0_TexelSize;

TEXTURE2D(_EnvironmentInteractionTexture1);

float4x4 _EnvironmentInteractionTexture0ViewProjMatrix;

float4 GetEnvironmentInteractionUv0(in float3 posWS)
{
    float4 uv0 = mul(_EnvironmentInteractionTexture0ViewProjMatrix, float4(posWS, 1));
    uv0.xyz /= uv0.w;
    uv0.xy = uv0.xy * 0.5 + 0.5;
    return uv0;
}

#endif