#ifndef P10_ENVIRONMENT_INTERACTION_INPUT_INCLUDED
#define P10_ENVIRONMENT_INTERACTION_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

struct appdata
{
    half4 positionOS : POSITION;
    half4 color : COLOR0; // r: normal intensity, g: foam intensity
    half2 uv : TEXCOORD0;
    half3 normalOS : NORMAL;
    half4 tangentOS : TANGENT;
};

struct v2f
{
    half4 positionCS : SV_POSITION;
    half4 color : COLOR0;
    half2 uv : TEXCOORD0;
    half2 screenUv : TEXCOORD1;
    half4 normalWS : TEXCOORD2;    // xyz: normal, w: viewDir.x
    half4 tangentWS : TEXCOORD3;    // xyz: tangent, w: viewDir.y
    half4 bitangentWS : TEXCOORD4;    // xyz: bitangent, w: viewDir.z
};

TEXTURE2D(_BrushNormalMap);
SAMPLER(sampler_BrushNormalMap);

TEXTURE2D(_FoamMap);
SAMPLER(sampler_FoamMap);
float4 _FoamMap_TexelSize;

TEXTURE2D(_Mask1Map);
SAMPLER(sampler_Mask1Map);

CBUFFER_START(UnityPerMaterial)
    half4 _BrushNormalMap_ST;

    half _BrushNormalScale;
    // half _BlueTearSize;
    // half _BlueTearMaxValue;
    half _BlueTearIntensity;

    half4 _FoamMap_ST;
    half4 _FoamColor;

    half4 _Mask1Map_ST;
CBUFFER_END

#endif