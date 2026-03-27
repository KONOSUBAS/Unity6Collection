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
	half _MotionNoiseTilling;
	half _MotionSpeed;
	half2 _WindDirWS;
	half _BendAmplitude;
	half _PivotAOStrength;
	half _InteractionAmplitude;
	half _NormalUpDirWeight;
	half _FlutterAmplitude;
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
