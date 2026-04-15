#ifndef PLANTS_LIB_INPUT_INCLUDED
#define PLANTS_LIB_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../EnvironmentInteraction/EnvironmentInteractionCommon.hlsl"
#if defined(GLOBAL_WIND_3D)
#include "../GlobalWind/SampleGlobalWind3D.hlsl"
#endif
#if defined(LOD_FADE_CROSSFADE)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

///////////////////////////////////
/////   Material Properties  //////
///////////////////////////////////

CBUFFER_START(UnityPerMaterial)
	// ── 基础外观 ─────────────────────────────────────────────────────────
	half3 _Color;
	half _ColorBlend;
	half3 _OcclusionColor;
	half3 _TintHighlightColor;
	half4 _BaseMap_ST;
	half4 _MaskMap_ST;
	half _Roughness;
	half _OcclusionStrength;
	half _NormalScale;
	half3 _EmissionColor;
	half _AOMin;
	half _AOMax;

	// ── Alpha / Cutoff ───────────────────────────────────────────────────
	half _Cutoff;
	half _ClipFadeIntensity;
	half _Dither;

	// ── 透射 / 次表面散射 ────────────────────────────────────────────────
	half3 _SubsurfaceColor;
	half _SubsurfaceIntensity;
	half _TransmissionIntensity;
	half _SubsurfaceNormalBlend;

	// ── FoliageWind 风场参数 ─────────────────────────────────────────────
	half2 _WindDirWS;
	half _WindPower;
	half _WindTimeSpeed;
	half _WindNoiseUVScale;
	half _TrunkFrequency;
	half _TrunkAmplitude;
	half _TrunkMaskThreshold;
	half _BranchMultiplier;
	half _LeafAmplitude;
	half _LeafFrequency;

	// ── 草地风场参数 ─────────────────────────────────────────────────────
	half _GrassOscAmplitude;
	half _GrassBiasAmplitude;

	// ── 根部 AO ─────────────────────────────────────────────────────────
	half _PivotAOStrength;

	// ── 法线 ─────────────────────────────────────────────────────────────
	half _NormalUpDirWeight;

	// ── 3D Noise ─────────────────────────────────────────────────────────
	half _NoiseScale;
	half _NoiseJitter;
	half _NoiseSize;
	half3 _NoiseColor;

	// ── 其他 ─────────────────────────────────────────────────────────────
	half3 _PivotPositionOffset;
CBUFFER_END

///////////////////////////////////
/////   Texture Declarations  /////
///////////////////////////////////

TEXTURE2D(_BaseMap);              SAMPLER(sampler_BaseMap);
TEXTURE2D(_NormalMap);            SAMPLER(sampler_NormalMap);
TEXTURE2D(_GlobalNoise);          SAMPLER(sampler_GlobalNoise);
TEXTURE2D(_MaskMap);              SAMPLER(sampler_MaskMap);
TEXTURE2D(_CameraDepthTexture);   SAMPLER(sampler_CameraDepthTexture);

float3 _LightDirection;
float3 _LightPosition;

///////////////////////////////////
/////   Vertex Structures     /////
///////////////////////////////////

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
	UNITY_VERTEX_INPUT_INSTANCE_ID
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
	UNITY_VERTEX_INPUT_INSTANCE_ID
};

#define _Specular (0.04,0.04,0.04)
#define _Metallic 0

///////////////////////////////////
/////   Shadow/Depth Structs  /////
///////////////////////////////////

struct PlantsAttributes
{
	float4 positionOS : POSITION;
	float3 normalOS : NORMAL;
	float2 texcoord : TEXCOORD0;
	half4 vertexCol : COLOR;
	float4 uv3 : TEXCOORD2;
	UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PlantsVaryings
{
	float2 uv : TEXCOORD0;
	float4 positionCS : SV_POSITION;
	float3 positionWS : TEXCOORD1;
	UNITY_VERTEX_INPUT_INSTANCE_ID
};

#endif // PLANTS_LIB_INPUT_INCLUDED
