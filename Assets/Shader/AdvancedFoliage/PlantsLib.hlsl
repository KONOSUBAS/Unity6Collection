#ifndef PLANTS_LIB_INCLUDED
#define PLANTS_LIB_INCLUDED

#include "PlantsLibInput.hlsl"
#include "../FoliageWind.hlsl"
#include "PlantsLibCommon.hlsl"

#define _GlobalTime _Time.y

///////////////////////////////////
/////  3D Noise (GBFR Style) //////
///////////////////////////////////

inline float3 func(float3 input)
{
    float3 temp = (input * 34 + 1) * input;
    return temp - floor(temp * 0.00346) * 289;
}

inline float3 Func_noise(float3 input, float3 yoffset, float3 zoffset, float3 constX)
{
    float3 a = input * 0.142857;
    float3 x = frac(a) - 0.428571;
    x = x * _NoiseJitter + constX;
    float3 y = floor(a) * 0.142857 - floor(floor(a) * 0.142857) - 0.428571;
    y = y * _NoiseJitter + yoffset;
    float3 z = floor(input * 0.020408) * 0.16667 - 0.416667;
    z = z * _NoiseJitter + zoffset;
    return x * x + y * y + z * z;
}

half3 SampleNoise(float3 position)
{
    float3 stepbase = floor(position / _NoiseScale);
    float3 n0 = stepbase - floor(stepbase * 0.00346) * 289;
    float3 n1 = frac(position / _NoiseScale);

    float3 constX = n1.x + float3(0.5, -0.5, -1.5);
    float3 constY = n1.y + float3(0.5, -0.5, -1.5);
    float3 constZ = n1.z + float3(0.5, -0.5, -1.5);

    float3 r0 = n0.x + float3(-1.0, 0.0, 1.0);
    r0 = n0.y + func(r0);

    float3 temp0 = func(r0 - 1);
    float3 temp1 = func(r0);
    float3 temp2 = func(r0 + 1);

    float3 parm0 = n0.z + temp0;
    float3 a0 = func(parm0 - 1);
    float3 a1 = func(parm0);
    float3 a2 = func(parm0 + 1);

    float3 parm1 = n0.z + temp1;
    float3 b0 = func(parm1 - 1);
    float3 b1 = func(parm1);
    float3 b2 = func(parm1 + 1);

    float3 parm2 = n0.z + temp2;
    float3 c0 = func(parm2 - 1);
    float3 c1 = func(parm2);
    float3 c2 = func(parm2 + 1);

    float3 a = min(min(Func_noise(a0, constY.x, constZ.x, constX),
                       Func_noise(a1, constY.x, constZ.y, constX)),
                       Func_noise(a2, constY.x, constZ.z, constX));
    float3 b = min(min(Func_noise(b0, constY.y, constZ.x, constX),
                       Func_noise(b1, constY.y, constZ.y, constX)),
                       Func_noise(b2, constY.y, constZ.z, constX));
    float3 c = min(min(Func_noise(c0, constY.z, constZ.x, constX),
                       Func_noise(c1, constY.z, constZ.y, constX)),
                       Func_noise(c2, constY.z, constZ.z, constX));
    float3 minXYZ = min(min(a, b), c);
    float minimum = min(min(minXYZ.x, minXYZ.y), minXYZ.z);
    float noise = saturate(exp2(log(minimum) * 0.25));
    noise = smoothstep(noise, 1.0, _NoiseSize);
    half3 noiseCol = noise * _NoiseColor + 1.0;
    return noiseCol;
}

///////////////////////////////////
/////   Utility Functions    //////
///////////////////////////////////

inline float Dither8x8Bayer( int x, int y )
{
	const float dither[ 64 ] = {
		1, 49, 13, 61,  4, 52, 16, 64,
	   33, 17, 45, 29, 36, 20, 48, 32,
		9, 57,  5, 53, 12, 60,  8, 56,
	   41, 25, 37, 21, 44, 28, 40, 24,
		3, 51, 15, 63,  2, 50, 14, 62,
	   35, 19, 47, 31, 34, 18, 46, 30,
	   11, 59,  7, 55, 10, 58,  6, 54,
	   43, 27, 39, 23, 42, 26, 38, 22};
	int r = y * 8 + x;
	return dither[r] / 64;
}

float4 TransformHClipToViewPortPos(float4 positionCS)
{
	float4 o = positionCS * 0.5f;
	o.xy = float2(o.x, o.y * _ProjectionParams.x) + o.w;
	o.zw = positionCS.zw;
	return o / o.w;
}

float4 GetShadowCoord(float3 positionWS, float4 positionCS)
{
	#if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
	return ComputeScreenPos(positionCS);
	#else
	return TransformWorldToShadowCoord(positionWS);
	#endif
}

///////////////////////////////////
/////   Wind / Motion        //////
///////////////////////////////////

float3 ComputeRotationXZ(float3 vertexPos, float3 rotateAngle)
{
    float3 pos = vertexPos;
    float xAngle = rotateAngle.z;
    float3 xAxis = float3(pos.x,0,0);
    float3 otherXAxis = float3(0,pos.y, pos.z);
    float3 sideXAxis = cross(float3(1,0,0), otherXAxis);
    pos = xAxis + otherXAxis * cos(xAngle) + sideXAxis * sin(xAngle);

    float zAngle = rotateAngle.x;
    float3 zAxis = float3(0,0,pos.z);
    float3 otherZAxis = float3(pos.x,pos.y, 0);
    float3 sideZAxis = cross(float3(0,0,1), otherZAxis);
    pos = zAxis + otherZAxis * cos(zAngle) + sideZAxis * sin(zAngle);
    return pos;
}

half3 ComputeRotationNormalXZ(half3 dir, float3 rotateAngle)
{
	float xAngle = rotateAngle.z;
	float3x3 rotationMatrixX = float3x3(
		1, 0, 0,
		0, cos(xAngle), sin(xAngle),
		0,-sin(xAngle),  cos(xAngle)
	);
	dir = mul(rotationMatrixX, dir);

	float zAngle = rotateAngle.x;
	float3x3 rotationMatrixZ = float3x3(
	cos(zAngle), sin(zAngle), 0,
	-sin(zAngle), cos(zAngle), 0,
	0, 0, 1);
	dir = mul(rotationMatrixZ, dir);

	return dir;
}

half4 NoiseSample(float3 positionWS)
{
	half time = (_GlobalTime * _MotionSpeed);
    float2 uv1 = positionWS.xz * _MotionNoiseTilling * 0.08 - frac(time*0.03) * _WindDirWS.xy;
    float2 uv2 = positionWS.xz * _MotionNoiseTilling * 0.08 - frac((time +0.5) * 0.03) * _WindDirWS.xy;
    float4 noise = _GlobalNoise.SampleLevel(sampler_GlobalNoise, uv1, 0);
    float4 noiseDetail = _GlobalNoise.SampleLevel(sampler_GlobalNoise, uv2, 0);
    float noiseBlendFactor = abs(frac(time * 0.03) - 0.5) * 2;
    return lerp(noise, noiseDetail, noiseBlendFactor);
}

half CalculateTintHighLight(float3 positionWS, half noise, half occlusion)
{
    half _FadeEnd = 100;
    half _FadeStart = 30;
    half cameraDistance = length(_WorldSpaceCameraPos - positionWS);
    float motionFade = (cameraDistance - _FadeEnd) / (_FadeStart - _FadeEnd);
    return noise * motionFade * _WindPower * occlusion;
}

float3 CalculateOffsetPos(float3 pivotPositionWS, float3 relativePos, half2 noiseDir01, half occlusion, inout half3 normalWS, inout half3 tangentWS)
{
    float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
    float3 windDirWS = normalize(float3(_WindDirWS.x, 0, _WindDirWS.y));

	float2 interactUV = GetEnvironmentInteractionUv0(pivotPositionWS);
	float4 interactAddition = SAMPLE_TEXTURE2D_LOD(_EnvironmentInteractionTexture0, sampler_LinearClamp, interactUV, 0);
	float2 interactionDirWS = interactAddition.xy;

    half3 noiseDirWS = half3(noiseDir01.x*2-1, 0, noiseDir01.y*2-1);
    float2 windDir = lerp(noiseDirWS.xz, windDirWS.xz, _WindPower*0.6) * scale.xz;
    float mask = occlusion;
    float2 bending = windDir * mask * _BendAmplitude * _WindPower * _WindPower;

	float3 angle = float3(bending.x, 0, bending.y);
	float2 interaction = interactionDirWS * mask * _InteractionAmplitude * scale.xz;
	relativePos += float3(interaction.x, 0, interaction.y);

	float3 offsetPos = ComputeRotationXZ(relativePos, angle);
	normalWS = ComputeRotationNormalXZ(normalWS, angle);
	tangentWS = ComputeRotationNormalXZ(tangentWS, angle);
    return offsetPos;
}

float3 ApplyFoliageTreeWind(float3 positionWS, float3 pivotWS,
                            float3 leafPivotOS, float4 vertexCol)
{
    FoliageWindInput windIn;

    windIn.vcBranch       = vertexCol.b;
    windIn.vcLeaf         = vertexCol.g;
    windIn.vcTrunk        = vertexCol.a;

    windIn.vertexWorld    = positionWS;
    windIn.pivotWorld     = pivotWS;
    windIn.leafPivotWorld = any(leafPivotOS != 0.0)
                          ? TransformObjectToWorld(leafPivotOS)
                          : positionWS;

    windIn.windDir        = normalize(float3(_WindDirWS.x, 0.0, _WindDirWS.y));
    windIn.windStrength   = _WindPower;
    windIn.windTimeOffset = _Time.y * _WindTimeSpeed;
    windIn.windTimeSpeed  = _WindTimeSpeed;
    windIn.windNoiseUVScale = _WindNoiseUVScale;
    windIn.windNoiseTex     = _GlobalNoise;
    windIn.windNoiseSampler = sampler_GlobalNoise;

    windIn.trunkFrequency     = _TrunkFrequency;
    windIn.trunkAmplitude     = _TrunkAmplitude;
    windIn.trunkMaskThreshold = _TrunkMaskThreshold;
    windIn.branchMultiplier   = _BranchMultiplier;
    windIn.leafAmplitude      = _LeafAmplitude;
    windIn.leafFrequency      = _LeafFrequency;

    windIn.isGroundPlant    = false;
    windIn.uvPivotBlend     = 1.0;
    windIn.leafPivotBlend   = 0.0;
    windIn.branchFreqFactor = 0.0;
    windIn.uvPhaseOffset    = 0.0;

    return positionWS + FW_Compute(windIn);
}

///////////////////////////////////
/////   Material Setup       //////
///////////////////////////////////

half4 CalculateRMO(half4 specGloss, half roughness, half metallic, half occlusion)
{
	specGloss.r *= metallic * 2;
	specGloss.g *= roughness * 2;
	specGloss.b = lerp(1, specGloss.b, occlusion);
	specGloss = saturate(specGloss);
	specGloss.g = 1 - roughness;
	return specGloss;
}

half3 SetBaseColor(half3 texColor, half ao, half tintHighlight)
{
	half3 mainColor = _Color;
	#ifdef USE_COLORBUFFER
	mainColor = _ColorBuffer[IN.instanceID];
	#endif
	texColor = lerp(texColor, mainColor, _ColorBlend);
	half3 srcCol = Overlay(texColor, _OcclusionColor);
	half3 motionTintHighLight = lerp(1.0, _TintHighlightColor, tintHighlight);
	half3 baseColor = lerp(srcCol, texColor, ao) * motionTintHighLight;
	return baseColor;
}

///////////////////////////////////
/////   InputData Init       //////
///////////////////////////////////

void InitializeInputData(inout InputData inputData, VertexOutput IN, float3 positionWS, float3 viewDir, float3 normalWS)
{
	inputData.positionWS = positionWS;
	inputData.positionCS = IN.positionCS;
	inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
	inputData.viewDirectionWS = half3(viewDir);
	inputData.normalWS = normalWS;
#ifdef NORMAL_TEX
	inputData.tangentToWorld = half3x3(IN.tangentWS.xyz, IN.bitangentWS.xyz, half3(normalWS));
#endif
#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
	inputData.shadowCoord = IN.shadowCoord;
#elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
	inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
#else
	inputData.shadowCoord = float4(0, 0, 0, 0);
#endif
#ifdef FOG_ON
	inputData.fogCoord = IN.fogFactorAndVertexLight.x;
#else
	inputData.fogCoord = 0;
#endif
	inputData.vertexLighting = IN.fogFactorAndVertexLight.yzw;

#if defined(LIGHTMAP_ON) && defined(DYNAMICLIGHTMAP_ON)
	inputData.bakedGI = SAMPLE_GI(IN.lightmapUVOrVertexSH.xy, IN.dynamicLightmapUV.xy, IN.lightmapUVOrVertexSH.xyz, inputData.normalWS);
#elif defined(LIGHTMAP_ON)
	inputData.bakedGI = SAMPLE_GI(IN.lightmapUVOrVertexSH.xy, IN.lightmapUVOrVertexSH.xyz, inputData.normalWS);
#elif defined(DYNAMICLIGHTMAP_ON)
	inputData.bakedGI = SAMPLE_GI(IN.lightmapUVOrVertexSH.xy, IN.dynamicLightmapUV.xy, IN.lightmapUVOrVertexSH.xyz, inputData.normalWS);
#else
	inputData.bakedGI = SAMPLE_GI(IN.lightmapUVOrVertexSH.xy, IN.lightmapUVOrVertexSH.xyz, inputData.normalWS);
#endif

	inputData.shadowMask = SAMPLE_SHADOWMASK(IN.lightmapUVOrVertexSH.xy);

#if defined(DEBUG_DISPLAY)
#if defined(DYNAMICLIGHTMAP_ON)
	inputData.dynamicLightmapUV = IN.dynamicLightmapUV.xy;
#endif
#if defined(LIGHTMAP_ON)
	inputData.staticLightmapUV = IN.lightmapUVOrVertexSH.xy;
#else
	inputData.vertexSH = IN.lightmapUVOrVertexSH.xyz;
#endif
#endif
}

///////////////////////////////////
/////   BRDF Functions       //////
///////////////////////////////////

half3 GrassBRDF(InputData inputData, Light mainLight, half3 baseColor, half ao, half4 specGloss)
{
	float smoothness = specGloss.g;
	float perceptualRoughness = PerceptualSmoothnessToPerceptualRoughness(smoothness);
	float roughness = max(PerceptualRoughnessToRoughness(perceptualRoughness), 0.08);
	float roughness2 = roughness * roughness;

	half shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;

	float3 L = mainLight.direction;
	float3 V = inputData.viewDirectionWS;
	float3 N = inputData.normalWS;
	float3 H = normalize(V + L);
	float3 R = reflect(-V, N);

	float NoL_raw = dot(N, L);
	float NoL = saturate(dot(N, L));
	float NoV = saturate(dot(N, V));
	float NoH = saturate(dot(N, H));
	float LoH = saturate(dot(L, H));
	float VoH = saturate(dot(V, H));

	NoL = saturate((NoL + 0.25 + 0.25 * NoV) / (1.0 + 0.25 + 0.25 * NoV));

	ao *= specGloss.b;

	half3 albedo = baseColor;
	half3 diffuse = albedo;
	const float3 F0 = 0.08;

	half3 ColoredAO = AOMultiBounce(diffuse, lerp(0.8, 1.0, ao));
	half3 radiance = mainLight.color * NoL * shadow * ColoredAO;

	float alpha = perceptualRoughness * perceptualRoughness;
	float alpha2 = alpha * alpha;
	float D = D_GGXtest(NoH, alpha2);
	float V_vis = V_SmithGGXCorrelated(NoV, NoL, alpha);
	float3 F = F0 + (1.0 - F0) * pow(1.0 - VoH, 5.0);
	float3 specular = saturate(D * V_vis) * F * angleFix(dot(N, V), dot(V, L));

	half3 directBRDF = (diffuse + specular * smoothness) * radiance;

	half3 ambientCol = inputData.bakedGI;
	half3 indirectDiff = ambientCol * diffuse;

	half3 irradiance = GlossyEnvironmentReflection(R, inputData.positionWS, perceptualRoughness, 1.0, inputData.normalizedScreenSpaceUV);
	float2 envBRDF = EnvBRDFApprox(roughness, NoV);
	float F90 = 0.5 + 2.0 * roughness * LoH * LoH;
	half3 specularEnergy = F0 * envBRDF.x + F90 * envBRDF.y;
	float specularExponent = exp2(-16.0 * roughness - 1.0);
	half specularAO = saturate(pow(NoV + ao, specularExponent) - 1.0 + ao);
	float horizon = saturate(1.0 + dot(R, N));
	horizon *= horizon;
	half reflectionValidity = saturate(dot(R, N) * 0.8 + 0.2);
	half3 indirectSpec = irradiance * specularEnergy * specularAO * horizon * reflectionValidity;

	half3 tintedSubsurface = _SubsurfaceColor * albedo;
	half fSubsurfaceRough = 0.7 - smoothness * 0.5;
	half fSubsurface = D_GGX_Plants(saturate(-dot(L, V)), fSubsurfaceRough);
	float3 directSubsurface = tintedSubsurface.rgb * mainLight.color.rgb * fSubsurface * shadow * specGloss.b;
	float3 indirectSubsurface = tintedSubsurface.rgb * ambientCol * _SubsurfaceIntensity;
	half3 transmission = directSubsurface + indirectSubsurface;

	half3 finalBRDF = directBRDF + indirectDiff + indirectSpec + transmission;

	#ifdef _ADDITIONAL_LIGHTS
		uint lightCount = GetAdditionalLightsCount();
		for (uint i = 0; i < lightCount; ++i)
		{
			Light light = GetAdditionalLight(i, inputData.positionWS);
			half addShadow = light.shadowAttenuation * light.distanceAttenuation;
			float3 addL = light.direction;
			float3 addH = normalize(V + addL);
			float addNoL_raw = dot(N, addL);
			float addNoL = saturate((addNoL_raw + 0.25 + 0.25 * NoV) / (1.0 + 0.25 + 0.25 * NoV));
			float addLoH = saturate(dot(addL, addH));
			float addNoH = saturate(dot(N, addH));

			half3 addRadiance = light.color * addNoL * addShadow;
			float addD = addNoH * addNoH * (roughness2 - 1.0) + 1.00001;
			float addLoH2 = addLoH * addLoH;
			float addSpecularTerm = roughness2 / ((addD * addD) * max(0.1, addLoH2) * (roughness2 * 4.0 + 2.0));
			half3 addSpecular = addSpecularTerm * F0 * NoV;
			finalBRDF += (diffuse + addSpecular) * addRadiance;
		}
	#endif
	return finalBRDF;
}

half3 BranchBRDF(InputData inputData, Light mainLight, half3 baseColor, half ao, half4 specGloss)
{
	float smoothness = specGloss.g;
	float perceptualRoughness = PerceptualSmoothnessToPerceptualRoughness(smoothness);
	float roughness = max(PerceptualRoughnessToRoughness(perceptualRoughness), 0.08);
	float roughness2 = roughness * roughness;

	half shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;

	float3 L = mainLight.direction;
	float3 V = inputData.viewDirectionWS;
	float3 N = inputData.normalWS;
	float3 H = normalize(V + L);
	float3 R = reflect(-V, N);

	float NoL = saturate(dot(N, L));
	float NoV = saturate(dot(N, V));
	float NoH = saturate(dot(N, H));
	float LoH = saturate(dot(L, H));
	float VoH = saturate(dot(V, H));

	ao *= specGloss.b;

	half3 diffuse = baseColor;
	const float3 F0 = 0.08;

	half3 radiance = mainLight.color * NoL * shadow;

	float alpha = perceptualRoughness * perceptualRoughness;
	float alpha2 = alpha * alpha;
	float D = D_GGXtest(NoH, alpha2);
	float Vis = V_SmithGGXCorrelated(NoV, NoL, alpha);
	float3 F = F0 + (1.0 - F0) * pow(1.0 - VoH, 5.0);
	float3 specular = min(D * Vis, 5.0) * F;

	half3 directBRDF = (diffuse + specular * smoothness) * radiance;

	half3 indirectDiff = inputData.bakedGI * diffuse;

	half3 irradiance = GlossyEnvironmentReflection(R, inputData.positionWS, perceptualRoughness, 1.0, inputData.normalizedScreenSpaceUV);
	float2 envBRDF = EnvBRDFApprox(roughness, NoV);
	float F90 = 0.5 + 2.0 * roughness * LoH * LoH;
	half3 specularEnergy = F0 * envBRDF.x + F90 * envBRDF.y;
	float specularExponent = exp2(-16.0 * roughness - 1.0);
	half specularAO = saturate(pow(NoV + ao, specularExponent) - 1.0 + ao);
	float horizon = saturate(1.0 + dot(R, N));
	horizon *= horizon;
	half3 indirectSpec = irradiance * specularEnergy * specularAO * horizon;

	half3 finalBRDF = directBRDF + indirectDiff + indirectSpec;

	#ifdef _ADDITIONAL_LIGHTS
		uint lightCount = GetAdditionalLightsCount();
		for (uint i = 0; i < lightCount; ++i)
		{
			Light light = GetAdditionalLight(i, inputData.positionWS);
			half addShadow = light.shadowAttenuation * light.distanceAttenuation;
			float3 addL = light.direction;
			float3 addH = normalize(V + addL);
			float addNoL = saturate(dot(N, addL));
			float addLoH = saturate(dot(addL, addH));
			float addNoH = saturate(dot(N, addH));

			half3 addRadiance = light.color * addNoL * addShadow;
			float addD = addNoH * addNoH * (roughness2 - 1.0) + 1.00001;
			float addLoH2 = addLoH * addLoH;
			float addSpecularTerm = roughness2 / ((addD * addD) * max(0.1, addLoH2) * (roughness2 * 4.0 + 2.0));
			half3 addSpecular = addSpecularTerm * F0 * NoV;
			finalBRDF += (diffuse + addSpecular) * addRadiance;
		}
	#endif

	return finalBRDF;
}

half3 PlantsBRDF(InputData inputData, Light mainLight, half3 baseColor, half ao, half4 specGloss)
{
	float smoothness = specGloss.g;
	float perceptualRoughness = PerceptualSmoothnessToPerceptualRoughness(smoothness);
	float roughness = max(PerceptualRoughnessToRoughness(perceptualRoughness), 0.08);
	float roughness2 = roughness * roughness;

	half shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;

	float3 L = mainLight.direction;
	float3 V = inputData.viewDirectionWS;
	float3 N = inputData.normalWS;
	float3 H = normalize(V + L);
	float3 R = reflect(-V, N);

	float NoL_raw = dot(N, L);
	float NoL = saturate(dot(N, L));
	float NoV = saturate(dot(N, V));
	float NoH = saturate(dot(N, H));
	float LoH = saturate(dot(L, H));
	float VoH = saturate(dot(V, H));

	NoL = saturate((NoL + 0.25 + 0.25 * NoV) / (1.0 + 0.25 + 0.25 * NoV));

	ao *= specGloss.b;

	half3 albedo = baseColor;
	half3 diffuse = albedo;
	const float3 F0 = 0.08;

	half3 ColoredAO = AOMultiBounce(diffuse, ao);
	half3 radiance = mainLight.color * NoL * shadow * ColoredAO;

	float alpha = perceptualRoughness * perceptualRoughness;
	float alpha2 = alpha * alpha;
	float D = D_GGXtest(NoH, alpha2);
	float V_vis = V_SmithGGXCorrelated(NoV, NoL, alpha);
	float3 F = F0 + (1.0 - F0) * pow(1.0 - VoH, 5.0);
	float3 specular = min(D * V_vis, 5.0) * F * angleFix(dot(N, V), dot(V, L));

	half3 directBRDF = (diffuse + specular * smoothness) * radiance;

	half3 ambientCol = inputData.bakedGI;
	half3 indirectDiff = ambientCol * diffuse;

	half3 irradiance = GlossyEnvironmentReflection(R, inputData.positionWS, perceptualRoughness, 1.0, inputData.normalizedScreenSpaceUV);
	float2 envBRDF = EnvBRDFApprox(roughness, NoV);
	float F90 = 0.5 + 2.0 * roughness * LoH * LoH;
	half3 specularEnergy = F0 * envBRDF.x + F90 * envBRDF.y;
	float specularExponent = exp2(-16.0 * roughness - 1.0);
	half specularAO = saturate(pow(NoV + ao, specularExponent) - 1.0 + ao);
	float horizon = saturate(1.0 + dot(R, N));
	horizon *= horizon;
	half reflectionValidity = saturate(dot(R, N) * 0.8 + 0.2);
	half3 indirectSpec = irradiance * specularEnergy * specularAO * horizon * reflectionValidity;

	half3 tintedSubsurface = _SubsurfaceColor * albedo;
	float WrapNoL = saturate((-NoL_raw + 0.5) / 2.25);
	half fSubsurface = D_GGX_Plants(saturate(-dot(L, V)), 0.6);
	half3 directSubsurface = tintedSubsurface * mainLight.color * (fSubsurface * shadow * WrapNoL) * ao * _TransmissionIntensity;
	half3 backLit = SampleSH(-inputData.normalWS);
	half3 indirectSubsurface = backLit * tintedSubsurface * _SubsurfaceIntensity;
	half3 transmission = directSubsurface + indirectSubsurface;

	half3 finalBRDF = directBRDF + indirectDiff + indirectSpec + transmission;

	#ifdef _ADDITIONAL_LIGHTS
		uint lightCount = GetAdditionalLightsCount();
		for (uint i = 0; i < lightCount; ++i)
		{
			Light light = GetAdditionalLight(i, inputData.positionWS);
			half addShadow = light.shadowAttenuation * light.distanceAttenuation;
			float3 addL = light.direction;
			float3 addH = normalize(V + addL);
			float addNoL_raw = dot(N, addL);
			float addNoL = saturate((addNoL_raw + 0.25 + 0.25 * NoV) / (1.0 + 0.25 + 0.25 * NoV));
			float addLoH = saturate(dot(addL, addH));
			float addNoH = saturate(dot(N, addH));

			half3 addRadiance = light.color * addNoL * addShadow;
			float addD = addNoH * addNoH * (roughness2 - 1.0) + 1.00001;
			float addLoH2 = addLoH * addLoH;
			float addSpecularTerm = roughness2 / ((addD * addD) * max(0.1, addLoH2) * (roughness2 * 4.0 + 2.0));
			half3 addSpecular = addSpecularTerm * F0 * NoV;
			finalBRDF += (diffuse + addSpecular) * addRadiance;
		}
	#endif

	return finalBRDF;
}

///////////////////////////////////
/////   Alpha Test           //////
///////////////////////////////////

// 通过屏幕空间偏导数计算三角面的真实几何法线（不受烘焙球形法线影响），
// 再根据 cardNoV（面法线 vs 视线夹角）用 dither 渐隐侧视插片。
half ApplyCardNormalFade(half alpha, float3 positionWS, float3 viewDirWS, float4 positionCS)
{
	half3 cardNormalWS = normalize(cross(ddx(positionWS), ddy(positionWS)));
	half cardNoV = abs(dot(cardNormalWS, viewDirWS));
	float2 screenPixPos = GetNormalizedScreenSpaceUV(positionCS).xy * _ScreenParams.xy;
	float dither = Dither8x8Bayer(fmod(screenPixPos.x, 8), fmod(screenPixPos.y, 8));
	return lerp(alpha, alpha * lerp(1.0, dither, _ClipFadeIntensity), pow(1.0 - cardNoV, 4));
}

void AlphaCutOff(half alpha, float4 ClipPos)
{
#ifdef ALPHA_DITHER
	float2 screenPixPos = GetNormalizedScreenSpaceUV(ClipPos).xy * _ScreenParams.xy;
	float dither = Dither8x8Bayer( fmod(screenPixPos.x, 8), fmod(screenPixPos.y, 8) );
	dither = step(dither, alpha);
	alpha = lerp(alpha, dither, _Dither);
#endif
	clip(alpha - _Cutoff);
}

///////////////////////////////////
/////   Shadow / Depth Pass  //////
///////////////////////////////////

PlantsVaryings PlantsShadowPassVertex(PlantsAttributes input)
{
	PlantsVaryings output;
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input, output);
	output.uv = input.texcoord;

	half3 positionOS = input.positionOS.xyz;
	float3 positionWS = TransformObjectToWorld(positionOS);
	float3 normalWS = TransformObjectToWorldNormal(input.normalOS.xyz);

	half ao = input.vertexCol.a;
    ao = RangeRemap(_PivotAOStrength, 1, ao);

	#ifdef GRASS_SHADOW
		half4 noise = NoiseSample(positionWS);
		float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), 0, length(UNITY_MATRIX_M._m02_m12_m22));
		float3 perPivotPos = float3(1-input.uv3.x*2, 0, input.uv3.y*2-1);
		float3 pivotPosOS = _PivotPositionOffset + perPivotPos*scale;
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS);
		half3 relativePos = positionWS - pivotPosWS;
		half3 tangentDummy = normalWS;
		positionWS = CalculateOffsetPos(pivotPosWS, relativePos, noise.xy, ao, normalWS, tangentDummy);
		positionWS += pivotPosWS;
	#elif defined(PLANTS_SHADOW)
		float3 pivotPosWS = TransformObjectToWorld(float3(0, 0, 0));
		float3 leafPivotOS = input.uv3.xyz;
		positionWS = ApplyFoliageTreeWind(positionWS, pivotPosWS, leafPivotOS, input.vertexCol);
	#endif

	output.positionWS = positionWS;

	#if _CASTING_PUNCTUAL_LIGHT_SHADOW
		float3 lightDirectionWS = normalize(_LightPosition - positionWS);
	#else
		float3 lightDirectionWS = _LightDirection;
	#endif

	float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
	#if UNITY_REVERSED_Z
	positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#else
	positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#endif
	output.positionCS = positionCS;
	return output;
}

half4 PlantsShadowPassFragment(PlantsVaryings input) : SV_TARGET
{
	UNITY_SETUP_INSTANCE_ID(input);
	#if defined(_ALPHATEST_ON)
		float Alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy).a;
	    AlphaCutOff(Alpha, input.positionCS);
	#endif
	#if defined(LOD_FADE_CROSSFADE)
		LODFadeCrossFade(input.positionCS);
	#endif
	return 0;
}

PlantsVaryings PlantsDepthNormalPassVertex(PlantsAttributes input)
{
	PlantsVaryings output;
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input, output);
	output.uv = input.texcoord;

	half3 positionOS = input.positionOS.xyz;
	float3 positionWS = TransformObjectToWorld(positionOS);
	float3 normalWS = TransformObjectToWorldNormal(input.normalOS.xyz);

	half ao = input.vertexCol.a;
    ao = RangeRemap(_PivotAOStrength, 1, ao);

	#ifdef GRASS_SHADOW
		half4 noise = NoiseSample(positionWS);
		float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), 0, length(UNITY_MATRIX_M._m02_m12_m22));
		float3 perPivotPos = float3(1-input.uv3.x*2, 0, input.uv3.y*2-1);
		float3 pivotPosOS = _PivotPositionOffset + perPivotPos*scale;
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS);
		half3 relativePos = positionWS - pivotPosWS;
		half3 tangentDummy = normalWS;
		positionWS = CalculateOffsetPos(pivotPosWS, relativePos, noise.xy, ao, normalWS, tangentDummy);
		positionWS += pivotPosWS;
	#elif defined(PLANTS_SHADOW)
		float3 pivotPosWS = TransformObjectToWorld(float3(0, 0, 0));
		float3 leafPivotOS = input.uv3.xyz;
		positionWS = ApplyFoliageTreeWind(positionWS, pivotPosWS, leafPivotOS, input.vertexCol);
	#endif

	output.positionWS = positionWS;
	float4 positionCS = TransformWorldToHClip(positionWS);
	#if UNITY_REVERSED_Z
	positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#else
	positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#endif
	output.positionCS = positionCS;
	return output;
}

half4 PlantsDepthNormalPassFragment(PlantsVaryings input) : SV_TARGET
{
	UNITY_SETUP_INSTANCE_ID(input);
	#if defined(_ALPHATEST_ON)
	    float Alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy).a;
	    AlphaCutOff(Alpha, input.positionCS);
	#endif
	#if defined(LOD_FADE_CROSSFADE)
	    LODFadeCrossFade(input.positionCS);
	#endif
	return 0;
}

PlantsVaryings PlantsDepthOnlyPassVertex(PlantsAttributes input)
{
	PlantsVaryings output;
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input, output);
	output.uv = input.texcoord;

	half3 positionOS = input.positionOS.xyz;
	float3 positionWS = TransformObjectToWorld(positionOS);
	float3 normalWS = TransformObjectToWorldNormal(input.normalOS.xyz);

	half ao = input.vertexCol.a;
    ao = RangeRemap(_PivotAOStrength, 1, ao);

	#ifdef GRASS_SHADOW
		half4 noise = NoiseSample(positionWS);
		float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), 0, length(UNITY_MATRIX_M._m02_m12_m22));
		float3 perPivotPos = float3(1-input.uv3.x*2, 0, input.uv3.y*2-1);
		float3 pivotPosOS = _PivotPositionOffset + perPivotPos*scale;
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS);
		half3 relativePos = positionWS - pivotPosWS;
		half3 tangentDummy = normalWS;
		positionWS = CalculateOffsetPos(pivotPosWS, relativePos, noise.xy, ao, normalWS, tangentDummy);
		positionWS += pivotPosWS;
	#elif defined(PLANTS_SHADOW)
		float3 pivotPosWS = TransformObjectToWorld(float3(0, 0, 0));
		float3 leafPivotOS = input.uv3.xyz;
		positionWS = ApplyFoliageTreeWind(positionWS, pivotPosWS, leafPivotOS, input.vertexCol);
	#endif

	output.positionWS = positionWS;
	float4 positionCS = TransformWorldToHClip(positionWS);
	#if UNITY_REVERSED_Z
	positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#else
	positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#endif
	output.positionCS = positionCS;
	return output;
}

half4 PlantsDepthOnlyPassFragment(PlantsVaryings input) : SV_TARGET
{
	UNITY_SETUP_INSTANCE_ID(input);
	#if defined(_ALPHATEST_ON)
	    float Alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy).a;
	    AlphaCutOff(Alpha, input.positionCS);
	#endif
	#if defined(LOD_FADE_CROSSFADE)
	    LODFadeCrossFade(input.positionCS);
	#endif
	return input.positionCS.z;
}

uint PlantsAoMaskPassFragment(PlantsVaryings input) : SV_TARGET
{
	UNITY_SETUP_INSTANCE_ID(input);
	float cameraDepth = LOAD_TEXTURE2D_X(_CameraDepthTexture, input.positionCS.xy).r;
	clip(cameraDepth - input.positionCS.z);
	clip(input.positionCS.z - cameraDepth);
	return 1;
}

#endif // PLANTS_LIB_INCLUDED
