#ifndef PLANTS_LIB_INCLUDED
#define PLANTS_LIB_INCLUDED

#include "WindLib.hlsl"
#include "PlantsLibInput.hlsl"
#include "PlantsLibCommon.hlsl"

///////////////////////////////////
/////  GBFR Noise Functions  //////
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

#ifdef UNITY_DOTS_INSTANCING_ENABLED
UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
	UNITY_DOTS_INSTANCED_PROP(float4, _Empty)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
#endif
//GLOBAL TIME
#define _GlobalTime _Time.y

// Set up Per ObjectMatrix
void SetupMatrix(uint ID)
{
	#ifndef DOTS_INSTANCING_ON

	UNITY_MATRIX_M._m00_m10_m20 = _PivotMatrixBuffer[ID]._m00_m10_m20;
	UNITY_MATRIX_M._m01_m11_m21 = _PivotMatrixBuffer[ID]._m01_m11_m21;
	UNITY_MATRIX_M._m02_m12_m22 = _PivotMatrixBuffer[ID]._m02_m12_m22;
	UNITY_MATRIX_M._m03_m13_m23 = _PivotMatrixBuffer[ID]._m03_m13_m23;

	// UNITY_MATRIX_M = _PivotPosMatrixBuffer[ID].pivotMatrix;

	//Far Object Scale And Clip
	#ifdef FAR_CULL_ON_PROCEDURAL_INSTANCING
		#define transformPosition mul(UNITY_MATRIX_M, float4(0,0,0,1)).xyz
		#define distanceToCamera length(transformPosition - _WorldSpaceCameraPos.xyz)
		float cull = 1.0 - saturate((distanceToCamera - _CullFarStart) / _CullFarDistance);
		UNITY_MATRIX_M = mul(UNITY_MATRIX_M, float4x4(cull, 0, 0, 0, 0, cull, 0, 0, 0, 0, cull, 0, 0, 0, 0, 1));
	#endif
	#endif
}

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
	return dither[r] / 64; // same # of instructions as pre-dividing due to compiler magic
}

float4 TransformHClipToViewPortPos(float4 positionCS)
{
	float4 o = positionCS * 0.5f;
	o.xy = float2(o.x, o.y * _ProjectionParams.x) + o.w;
	o.zw = positionCS.zw;
	return o / o.w;
}

// Mesh Deform Angle
float3 ComputeRotationXZ(float3 vertexPos , float3 rotateAngle)
{
    // Rotate with AxisX
    float3 pos = vertexPos;
    float xAngle = rotateAngle.z;
    float3 xAxis = float3(pos.x,0,0);
    float3 otherXAxis = float3(0,pos.y, pos.z);
    float3 sideXAxis = cross(float3(1,0,0) , otherXAxis);
    pos = xAxis + otherXAxis * cos(xAngle) + sideXAxis * sin(xAngle);
    //Rotate with AxisZ
    float zAngle = rotateAngle.x;
    float3 zAxis = float3(0,0,pos.z);
    float3 otherZAxis = float3(pos.x,pos.y, 0);
    float3 sideZAxis = cross(float3(0,0,1) , otherZAxis);
    pos = zAxis + otherZAxis * cos(zAngle) + sideZAxis * sin(zAngle);
    return pos;
}

// Mesh Deform Angle
half3 ComputeRotationNormalXZ(half3 dir, float3 rotateAngle)
{
	// Rotate with AxisX
	float xAngle = rotateAngle.z;

	float3x3 rotationMatrixX = float3x3(
		1, 0, 0,
		0, cos(xAngle), sin(xAngle),
		0,-sin(xAngle),  cos(xAngle)
	);
	dir = mul(rotationMatrixX, dir);

	//Rotate with AxisZ
	float zAngle = rotateAngle.x;
	float3x3 rotationMatrixZ = float3x3(
	cos(zAngle), sin(zAngle), 0,
	-sin(zAngle), cos(zAngle), 0,
	0, 0, 1);
	dir = mul(rotationMatrixZ, dir);

	return dir;
}

// id(per plant has pivot Noise) .....not use
half4 NoiseSample(float3 positionWS /*, uint id */ )
{
	half time = ( _GlobalTime* _MotionSpeed ) ;
    float2 uv1 = positionWS.xz * _MotionNoiseTilling * 0.08 - frac(time*0.03) * _WindDirWS.xy;
    float2 uv2 = positionWS.xz * _MotionNoiseTilling * 0.08 - frac( (time +0.5) * 0.03 ) * _WindDirWS.xy;
    float4 noise = _GlobalNoise.SampleLevel(sampler_GlobalNoise, uv1, 0);
    float4 noiseDetail = _GlobalNoise.SampleLevel(sampler_GlobalNoise , uv2, 0);
    float noiseBlendFactor = abs(frac(time * 0.03 ) - 0.5 ) * 2;
    return lerp(noise , noiseDetail, noiseBlendFactor);
}

// id(per plant has pivot Noise) .....not use
half3 FlutterNoiseSample(float3 positionWS /*, uint id */ )
{
	half time = ( _GlobalTime* _MotionSpeed ) ;
	float2 uv = positionWS.xz * _MotionNoiseTilling * 0.4 - time*0.02;
	float3 noise = _GlobalNoise.SampleLevel(sampler_GlobalNoise , uv ,0).xyz;
	return noise *2-1;
}


// distanceToBranch(R): 离枝节末梢距离，越大越颤动
// distanceToGround(B): 离地高度，高处颤动更明显
half3 CalculateFlutterPos(float3 positionWS, half distanceToBranch, half distanceToGround, half globalNoise)
{
	#ifdef PLANTS_FLUTTER
		half3 flutterDir = FlutterNoiseSample(positionWS);
		half amplitude = pow(globalNoise, lerp(0.5, 2.0, _WindPower)) * _WindPower;
		amplitude *= distanceToBranch * lerp(0.2, 1.0, distanceToGround) * _FlutterAmplitude;
		return flutterDir * amplitude;
	#endif
	return 0;
}

//out tintHighlightNoise
half CalculateTintHighLight(float3 positionWS, half noise, half occlusion)
{
    half _FadeEnd = 100;
    half _FadeStart = 30;
    half cameraDistance = length(_WorldSpaceCameraPos - positionWS);
    float motionFade = (cameraDistance - _FadeEnd) / (_FadeStart - _FadeEnd);
    return noise * motionFade * _WindPower * occlusion;
}

// Grass Offset (tangentWS 随法线一起旋转，雪层/法线贴图与晃动几何一致)
float3 CalculateOffsetPos(float3 pivotPositionWS ,float3 relativePos, half2 noiseDir01, half occlusion, inout half3 normalWS, inout half3 tangentWS )
{
    float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22) );

    float3 windDirWS = normalize(float3(_WindDirWS.x , 0 , _WindDirWS.y));

	//TODO Interaction Deform

	float2 interactUV = GetEnvironmentInteractionUv0(pivotPositionWS);
	float4 interactAddition = SAMPLE_TEXTURE2D_LOD(_EnvironmentInteractionTexture0, sampler_LinearClamp, interactUV ,0);
	float2 interactionDirWS = interactAddition.xy;
	//Noise Turb dir
    half3 noiseDirWS = half3(noiseDir01.x*2-1 , 0 ,noiseDir01.y*2-1);

    float2 windDir = lerp(noiseDirWS.xz , windDirWS.xz , _WindPower*0.6) * scale.xz ;
    float mask = occlusion;
    float2 bending = windDir * mask * _BendAmplitude * _WindPower * _WindPower;

	float3 angle = float3(bending.x , 0 ,bending.y);
	float2 interaction = interactionDirWS * mask * _InteractionAmplitude * scale.xz ;
	relativePos += float3(interaction.x , 0 , interaction.y);
    //default is origin.
	float3 offsetPos = ComputeRotationXZ( relativePos , angle );
	normalWS = ComputeRotationNormalXZ(normalWS , angle);
	tangentWS = ComputeRotationNormalXZ(tangentWS , angle);
    return offsetPos;
}

// Tree Offset - 三层风动（类 Horizon Zero Dawn 方案）
// distanceToBranch(R): 离枝节末梢距离
// distanceToTrunk(G):  离主干距离，控制枝条二次摆动权重
// distanceToGround(B): 离地高度，控制树干整体弯曲幅度
// tangentWS 随法线一起旋转，雪层/法线贴图与晃动几何一致
float3 CalculateTreeOffsetPos(float3 pivotPositionWS, float3 relativePos, half2 noiseDir01,
	half distanceToBranch, half distanceToTrunk, half distanceToGround,
	inout half3 normalWS, inout half3 srcNormalWS, inout half3 tangentWS)
{
	float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));

	float3 windDirWS = normalize(float3(_WindDirWS.x, 0, _WindDirWS.y));

	float2 interactionDirWS = 0;

	// 噪声扰动风向
	half3 noiseDirWS = half3(noiseDir01.x * 2 - 1, 0, noiseDir01.y * 2 - 1);
	float2 windDir = lerp(noiseDirWS.xz, windDirWS.xz, _WindPower * 0.6) * scale.xz;

	// Layer 1: 树干整体弯曲（慢频/大幅）
	// distanceToGround: 0=根部不动，1=树冠弯曲最大
	float2 trunkBend = windDir * distanceToGround * _BendAmplitude * _WindPower * _WindPower;

	// Layer 2: 枝条二次摆动（中频/中幅，带相位差）
	// 用 Pivot 位置偏移相位，使不同棵树的枝条有差异感
	float branchPhase = frac(dot(pivotPositionWS.xz, float2(0.317, 0.247))) * 6.2832;
	float branchOsc = sin(_GlobalTime * _MotionSpeed * 2.1 + branchPhase) * 0.5 + 0.5;
	// distanceToTrunk * distanceToGround: 枝梢且在高处时运动最强
	float2 branchBend = windDir * (distanceToTrunk * distanceToGround) * _BendAmplitude * 0.3 * branchOsc;

	float2 totalBend = trunkBend + branchBend;
	float3 angle = float3(totalBend.x, 0, totalBend.y);

	// 环境交互（如角色推挤），用 distanceToGround 控制根部稳定
	float2 interaction = interactionDirWS * distanceToGround * _InteractionAmplitude * scale.xz;
	relativePos += float3(interaction.x, 0, interaction.y);

	float3 offsetPos = ComputeRotationXZ(relativePos, angle);
	normalWS = ComputeRotationNormalXZ(normalWS, angle);
	srcNormalWS = ComputeRotationNormalXZ(srcNormalWS, angle);
	tangentWS = ComputeRotationNormalXZ(tangentWS, angle);
	return offsetPos;
}

half4 CalculateRMO(half4 specGloss, half roughness, half metallic, half occlusion)
{
	specGloss.r *= metallic * 2; // m
	specGloss.g *= roughness * 2; // r
	specGloss.b = lerp(1, specGloss.b, occlusion); // o
	specGloss = saturate(specGloss);
	specGloss.g = 1 - roughness; // s
	return specGloss;
}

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

half3 GrassBRDF(InputData inputData ,Light mainLight ,half3 baseColor ,half ao ,half4 specGloss )
{
	// Material parameters
	float smoothness = specGloss.g;
	float perceptualRoughness = PerceptualSmoothnessToPerceptualRoughness(smoothness);
	float roughness = max(PerceptualRoughnessToRoughness(perceptualRoughness), 0.08);
	float roughness2 = roughness * roughness;

	// Lighting setup
	half shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
	half shadowAtten = lerp(1.0, shadow, _ShadowStrength);

	float3 L = mainLight.direction;
	float3 V = inputData.viewDirectionWS;
	float3 N = inputData.normalWS;
	float3 H = normalize(V + L);
	float3 R = reflect(-V, N);

	// Dot products
	float NoL_raw = dot(N, L);
	float NoL = saturate(dot(N, L));
	float NoV = saturate(dot(N, V));
	float NoH = saturate(dot(N, H));
	float LoH = saturate(dot(L, H));
	float VoH = saturate(dot(V, H));
	
	// Wrapped diffuse for foliage
	NoL = saturate((NoL + 0.25 + 0.25 * NoV) / (1.0 + 0.25 + 0.25 * NoV));

	ao *= specGloss.b;

	// Material properties
	half3 albedo = baseColor;
	half3 diffuse = albedo;
	const float3 F0 = 0.08;
	
	half leafMask = 1.0;
	#ifdef LEAF_MASK
		leafMask = specGloss.r;
	#endif

	// Direct lighting
	half3 ColoredAO = AOMultiBounce(diffuse, lerp(0.8, 1.0, ao));
	half3 radiance = mainLight.color * NoL * shadowAtten * ColoredAO;
	
	// Direct specular (Cook-Torrance)
	float alpha = perceptualRoughness * perceptualRoughness;
	float alpha2 = alpha * alpha;
	float D = D_GGXtest(NoH, alpha2);
	float V_vis = V_SmithGGXCorrelated(NoV, NoL, alpha);
	float3 F = F0 + (1.0 - F0) * pow(1.0 - VoH, 5.0);
	float3 specular = saturate(D * V_vis) * F * angleFix(dot(N ,V)  ,dot(V, L));

	half3 directBRDF = (diffuse + specular * leafMask * smoothness) * radiance;

	half3 ambientCol = inputData.bakedGI;
	half3 indirectDiff = ambientCol * diffuse;
	
	// Indirect specular
	half3 irradiance = GlossyEnvironmentReflection(R, inputData.positionWS, perceptualRoughness, 1.0 ,inputData.normalizedScreenSpaceUV);
	float2 envBRDF = EnvBRDFApprox(roughness, NoV);
	float F90 = 0.5 + 2.0 * roughness * LoH * LoH;
	half3 specularEnergy = F0 * envBRDF.x + F90 * envBRDF.y;
	
	// Specular AO
	float specularExponent = exp2(-16.0 * roughness - 1.0);
	half specularAO = saturate(pow(NoV + ao, specularExponent) - 1.0 + ao);
	
	// Horizon Occlusion
	float horizon = saturate(1.0 + dot(R, N));
	horizon = horizon * horizon;
	
	// Reflection validity
	half reflectionValidity = saturate(dot(R, N) * 0.8 + 0.2);
	
	half3 indirectSpec = irradiance * specularEnergy * specularAO * horizon * reflectionValidity;

	// Subsurface scattering
	half3 tintedSubsurface = _SubsurfaceColor * albedo;
	
	// Direct subsurface
	half fSubsurfaceRough = 0.7 - smoothness * 0.5;
	half fSubsurface = D_GGX_Plants(clamp(-dot(mainLight.direction.xyz, inputData.viewDirectionWS.xyz), 0, 1), fSubsurfaceRough) * PI;
	half subsurfaceShadowAtten = lerp(1 , shadow ,_TransShadow);
	
	float3 directSubsurface = tintedSubsurface.rgb * mainLight.color.rgb * fSubsurface * subsurfaceShadowAtten *specGloss.b;
	float3 indirectSubsurface = tintedSubsurface.rgb * ambientCol * _SubsurfaceIntensity;
	half3 transmission = (directSubsurface + indirectSubsurface)*leafMask;
	
	// Final BRDF
	half3 finalBRDF = directBRDF + indirectDiff + indirectSpec + transmission;

	#ifdef _ADDITIONAL_LIGHTS
		uint lightCount = GetAdditionalLightsCount();
		for (uint i = 0; i < lightCount; ++i)
		{
			Light light = GetAdditionalLight(i, inputData.positionWS);
			half addShadow = light.shadowAttenuation * light.distanceAttenuation;
			half addShadowAtten = lerp(0.0, addShadow, _ShadowStrength);

			float3 addL = light.direction;
			float3 addH = normalize(V + addL);

			float addNoL_raw = dot(N, addL);
			float addNoL = saturate((addNoL_raw + 0.25 + 0.25 * NoV) / (1.0 + 0.25 + 0.25 * NoV));
			float addLoH = saturate(dot(addL, addH));
			float addNoH = saturate(dot(N, addH));

			// Additional light specular
			half3 addRadiance = light.color * addNoL * addShadowAtten;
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
	// Material parameters
	float smoothness = specGloss.g;
	float perceptualRoughness = PerceptualSmoothnessToPerceptualRoughness(smoothness);
	float roughness = max(PerceptualRoughnessToRoughness(perceptualRoughness), 0.08);
	float roughness2 = roughness * roughness;

	// Lighting setup
	half shadow = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
	half shadowAtten = lerp(1.0, shadow, _ShadowStrength);

	float3 L = mainLight.direction;
	float3 V = inputData.viewDirectionWS;
	float3 N = inputData.normalWS;
	float3 H = normalize(V + L);
	float3 R = reflect(-V, N);

	// Dot products
	float NoL_raw = dot(N, L);
	float NoL = saturate(dot(N, L));
	float NoV = saturate(dot(N, V));
	float NoH = saturate(dot(N, H));
	float LoH = saturate(dot(L, H));
	float VoH = saturate(dot(V, H));
	
	// Wrapped diffuse for foliage
	NoL = saturate((NoL + 0.25 + 0.25 * NoV) / (1.0 + 0.25 + 0.25 * NoV));

	ao *= specGloss.b;

	// Material properties
	half3 albedo = baseColor;
	half3 diffuse = albedo;
	const float3 F0 = 0.08;
	
	half leafMask = 1.0;
	#ifdef LEAF_MASK
		leafMask = specGloss.r;
	#endif

	// Direct lighting
	half3 ColoredAO = AOMultiBounce(diffuse, ao);
	half3 radiance = mainLight.color * NoL * shadowAtten * ColoredAO;
	
	// Direct specular (Cook-Torrance)
	float alpha = perceptualRoughness * perceptualRoughness;
	float alpha2 = alpha * alpha;
	float D = D_GGXtest(NoH, alpha2);
	float V_vis = V_SmithGGXCorrelated(NoV, NoL, alpha);
	float3 F = F0 + (1.0 - F0) * pow(1.0 - VoH, 5.0);
	float3 specular = min(D * V_vis, 5.0) * F * angleFix(dot(N ,V)  ,dot(V, L));
	
	half3 directBRDF = (diffuse + specular * leafMask * smoothness) * radiance;

	half3 ambientCol = inputData.bakedGI;
	half3 indirectDiff = ambientCol * diffuse;
	
	// Indirect specular
	half3 irradiance = GlossyEnvironmentReflection(R, inputData.positionWS, perceptualRoughness, 1.0 ,inputData.normalizedScreenSpaceUV);
	float2 envBRDF = EnvBRDFApprox(roughness, NoV);
	float F90 = 0.5 + 2.0 * roughness * LoH * LoH;
	half3 specularEnergy = F0 * envBRDF.x + F90 * envBRDF.y;
	
	// Specular AO
	float specularExponent = exp2(-16.0 * roughness - 1.0);
	half specularAO = saturate(pow(NoV + ao, specularExponent) - 1.0 + ao);
	
	// Horizon Occlusion
	float horizon = saturate(1.0 + dot(R, N));
	horizon = horizon * horizon;
	
	// Reflection validity
	half reflectionValidity = saturate(dot(R, N) * 0.8 + 0.2);
	
	half3 indirectSpec = irradiance * specularEnergy * specularAO * horizon * reflectionValidity;

	// Subsurface scattering
	half3 tintedSubsurface = _SubsurfaceColor * albedo;
	
	// Direct subsurface
	float WrapNoL = saturate((-NoL_raw + 0.5) / 2.25);
	half fSubsurface = D_GGX_Plants(saturate(-dot(L, V)), 0.36);
	half subsurfaceShadow = lerp(1.0, shadow, _TransShadow);
	half3 directSubsurface = tintedSubsurface * mainLight.color * (fSubsurface * subsurfaceShadow * WrapNoL) * ao * _TransmissionIntensity;
	// Indirect subsurface
	half3 backLit = SampleSH(-inputData.normalWS);
	half3 indirectSubsurface = backLit * tintedSubsurface* _SubsurfaceIntensity;
	half3 transmission = (directSubsurface + indirectSubsurface) * leafMask;
	
	// Final BRDF
	half3 finalBRDF = directBRDF + indirectDiff + indirectSpec + transmission;

	#ifdef _ADDITIONAL_LIGHTS
		uint lightCount = GetAdditionalLightsCount();
		for (uint i = 0; i < lightCount; ++i)
		{
			Light light = GetAdditionalLight(i, inputData.positionWS);
			half addShadow = light.shadowAttenuation * light.distanceAttenuation;
			half addShadowAtten = lerp(0.0, addShadow, _ShadowStrength);

			float3 addL = light.direction;
			float3 addH = normalize(V + addL);

			float addNoL_raw = dot(N, addL);
			float addNoL = saturate((addNoL_raw + 0.25 + 0.25 * NoV) / (1.0 + 0.25 + 0.25 * NoV));
			float addLoH = saturate(dot(addL, addH));
			float addNoH = saturate(dot(N, addH));

			// Additional light specular
			half3 addRadiance = light.color * addNoL * addShadowAtten;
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
/////    ALPHA Test       /////////
///////////////////////////////////
void AlphaCutOff(half alpha , float4 ClipPos )
{
#ifdef ALPHA_DITHER
	float2 screenPixPos = GetNormalizedScreenSpaceUV(ClipPos).xy * _ScreenParams.xy;
	float dither = Dither8x8Bayer( fmod(screenPixPos.x, 8), fmod(screenPixPos.y, 8) );
	dither = step(dither, alpha);
	alpha = lerp(alpha ,dither ,_Dither );
#endif
	half cutoff = _Cutoff;
	clip(alpha - cutoff);
}


void AlphaNearCutOff(half alpha , float4 ClipPos , float distToCam)
{
	half cutoff = _Cutoff;

	clip(alpha - cutoff);
}

////////////////////////
/// GRASS SHADOW CASTER ///
/// ///////////////////////
PlantsVaryings PlantsShadowPassVertex(PlantsAttributes input
#ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
	, uint instanceID: SV_InstanceID
#endif
	)
{
	PlantsVaryings output;
#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input, output);
#endif
	output.uv = input.texcoord;

	half3 positionOS = input.positionOS.xyz;
#ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
	SetupMatrix(instanceID);
#endif

	float3 positionWS = TransformObjectToWorld(positionOS);
	float3 normalWS = TransformObjectToWorldNormal( input.normalOS.xyz );

	//统一a通道ao
	half ao = input.vertexCol.a;
    ao = RangeRemap(_PivotAOStrength,1,ao);

	#ifdef GRASS_SHADOW
		half4 noise = NoiseSample(positionWS);
		float3 scale = float3(
							length(UNITY_MATRIX_M._m00_m10_m20),
							0,
							length(UNITY_MATRIX_M._m02_m12_m22)
						);
		float3 perPivotPos = float3(1-input.uv3.x*2 ,0, input.uv3.y*2-1) ;
		float3 pivotPosOS = _PivotPositionOffset + perPivotPos*scale;
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS) ;
		half3 relativePos = positionWS - pivotPosWS;
		half3 tangentDummy = normalWS;
		positionWS = CalculateOffsetPos(pivotPosWS ,relativePos, noise.xy, ao , normalWS, tangentDummy);
		positionWS += pivotPosWS;
	#elif defined (PLANTS_SHADOW)
		half4 noise = NoiseSample(positionWS );
		float3 pivotPosOS = float3(0,0,0);
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS) ;
		half3 relativePos = positionWS - pivotPosWS;
		half3 srcNormalWS = normalWS;
		half3 tangentDummy = normalWS;
		half distanceToBranch = input.vertexCol.r;
		half distanceToTrunk  = input.vertexCol.g;
		half distanceToGround = input.vertexCol.b;
		// Tree Forward 使用 CalculateTreeOffsetPos，这里深度 pass 也需要一致，避免深度形体与前向形体错位（看起来像穿插）
		positionWS = CalculateTreeOffsetPos(pivotPosWS, relativePos, noise.xy, distanceToBranch, distanceToTrunk, distanceToGround, normalWS, srcNormalWS, tangentDummy);
		positionWS += CalculateFlutterPos(relativePos, distanceToBranch, distanceToGround, noise.b);
		positionWS += pivotPosWS;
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
#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	UNITY_SETUP_INSTANCE_ID(input);
#endif
	#if defined(_ALPHATEST_ON)
		float Alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy).a;
	    AlphaCutOff(Alpha,input.positionCS);
	#endif

	#if defined(LOD_FADE_CROSSFADE)
		LODFadeCrossFade(input.positionCS);
	#endif

	return 0;
}
PlantsVaryings PlantsDepthNormalPassVertex(PlantsAttributes input
#ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
	, uint instanceID: SV_InstanceID
#endif
	)
{
	PlantsVaryings output;
	#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input, output);
	#endif
	output.uv = input.texcoord;

	half3 positionOS = input.positionOS.xyz;
	#ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
	SetupMatrix(instanceID);
	#endif

	float3 positionWS = TransformObjectToWorld(positionOS);
	float3 normalWS = TransformObjectToWorldNormal( input.normalOS.xyz );

	//统一a通道ao
	half ao = input.vertexCol.a;
    ao = RangeRemap(_PivotAOStrength,1,ao);

	#ifdef GRASS_SHADOW
		half4 noise = NoiseSample(positionWS);
		float3 scale = float3(
							length(UNITY_MATRIX_M._m00_m10_m20),
							0,
							length(UNITY_MATRIX_M._m02_m12_m22)
						);
		float3 perPivotPos = float3(1-input.uv3.x*2 ,0, input.uv3.y*2-1) ;
		float3 pivotPosOS = _PivotPositionOffset + perPivotPos*scale;
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS) ;
		half3 relativePos = positionWS - pivotPosWS;
		half3 tangentDummy = normalWS;
		positionWS = CalculateOffsetPos(pivotPosWS ,relativePos, noise.xy, ao , normalWS, tangentDummy);
		positionWS += pivotPosWS;
	#elif defined (PLANTS_SHADOW)
		half4 noise = NoiseSample(positionWS );
		float3 pivotPosOS = float3(0,0,0);
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS) ;
		half3 relativePos = positionWS - pivotPosWS;
		half3 srcNormalWS2 = normalWS;
		half3 tangentDummy = normalWS;
		half distanceToBranch = input.vertexCol.r;
		half distanceToTrunk  = input.vertexCol.g;
		half distanceToGround = input.vertexCol.b;
		positionWS = CalculateTreeOffsetPos(pivotPosWS, relativePos, noise.xy, distanceToBranch, distanceToTrunk, distanceToGround, normalWS, srcNormalWS2, tangentDummy);
		positionWS += CalculateFlutterPos(relativePos, distanceToBranch, distanceToGround, noise.b);
		positionWS += pivotPosWS;
	#endif

	output.positionWS = positionWS;
	float4 positionCS = TransformWorldToHClip(positionWS);

	#if UNITY_REVERSED_Z
	positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#else
	positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#endif
	output.positionCS = positionCS;

    #if DISSOLVE_OBJECT_SLICE
        APPLY_DISSOLVE_SLICE_VERTEX(output, positionWS);
    #endif

	return output;
}

half4 PlantsDepthNormalPassFragment(PlantsVaryings input) : SV_TARGET
{
	#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	    UNITY_SETUP_INSTANCE_ID(input);
	#endif

    P10_APPLY_NEARFADE_CROSSFADE(input.positionCS);

    #if DISSOLVE_OBJECT
        APPLY_DISSOLVE_CLIP(input.uv);
    #endif

    #if DISSOLVE_OBJECT_SLICE
        APPLY_DISSOLVE_SLICE_CLIP(input.slicePos, input.uv);
    #endif

	#if defined(_ALPHATEST_ON)
	    float Alpha = SAMPLE_TEXTURE2D(_BaseMap , sampler_BaseMap , input.uv.xy).a;
	    AlphaCutOff(Alpha,input.positionCS);
	#endif

	#if defined(LOD_FADE_CROSSFADE)
	    LODFadeCrossFade(input.positionCS);
	#endif

	return 0;
}

PlantsVaryings PlantsDepthOnlyPassVertex(PlantsAttributes input
#ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
	, uint instanceID: SV_InstanceID
#endif
	)
{
	PlantsVaryings output;
	#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input, output);
	#endif
	output.uv = input.texcoord;

	half3 positionOS = input.positionOS.xyz;
	#ifdef SIM_PROCEDURAL_INSTANCING_ENABLED
	SetupMatrix(instanceID);
	#endif

	float3 positionWS = TransformObjectToWorld(positionOS);
	float3 normalWS = TransformObjectToWorldNormal( input.normalOS.xyz );

	//统一a通道ao
	half ao = input.vertexCol.a;
    ao = RangeRemap(_PivotAOStrength,1,ao);

	#ifdef GRASS_SHADOW
		half4 noise = NoiseSample(positionWS);
		float3 scale = float3(
							length(UNITY_MATRIX_M._m00_m10_m20),
							0,
							length(UNITY_MATRIX_M._m02_m12_m22)
						);
		float3 perPivotPos = float3(1-input.uv3.x*2 ,0, input.uv3.y*2-1) ;
		float3 pivotPosOS = _PivotPositionOffset + perPivotPos*scale;
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS) ;
		half3 relativePos = positionWS - pivotPosWS;
		half3 tangentDummy = normalWS;
		positionWS = CalculateOffsetPos(pivotPosWS ,relativePos, noise.xy, ao , normalWS, tangentDummy);
		positionWS += pivotPosWS;
	#elif defined (PLANTS_SHADOW)
		half4 noise = NoiseSample(positionWS );
		float3 pivotPosOS = _PivotPositionOffset;
		float3 pivotPosWS = TransformObjectToWorld(pivotPosOS) ;
		half3 relativePos = positionWS - pivotPosWS;
		half3 srcNormalWS = normalWS;
		half3 tangentDummy = normalWS;
		half distanceToBranch = input.vertexCol.r;
		half distanceToTrunk  = input.vertexCol.g;
		half distanceToGround = input.vertexCol.b;
		// Tree Forward 使用 CalculateTreeOffsetPos，这里深度 pass 也需要一致，避免深度形体与前向形体错位（看起来像穿插）
		positionWS = CalculateTreeOffsetPos(pivotPosWS, relativePos, noise.xy, distanceToBranch, distanceToTrunk, distanceToGround, normalWS, srcNormalWS, tangentDummy);
		positionWS += CalculateFlutterPos(relativePos, distanceToBranch, distanceToGround, noise.b);
		positionWS += pivotPosWS;
	#endif

	output.positionWS = positionWS;
	float4 positionCS = TransformWorldToHClip(positionWS);

	#if UNITY_REVERSED_Z
	positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#else
	positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
	#endif
	output.positionCS = positionCS;

    #if DISSOLVE_OBJECT_SLICE
        APPLY_DISSOLVE_SLICE_VERTEX(output, positionWS);
    #endif

	return output;
}

half4 PlantsDepthOnlyPassFragment(PlantsVaryings input) : SV_TARGET
{
	#ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	    UNITY_SETUP_INSTANCE_ID(input);
	#endif

    P10_APPLY_NEARFADE_CROSSFADE(input.positionCS);

    #if DISSOLVE_OBJECT
        APPLY_DISSOLVE_CLIP(input.uv);
    #endif

    #if DISSOLVE_OBJECT_SLICE
        APPLY_DISSOLVE_SLICE_CLIP(input.slicePos, input.uv);
    #endif

	#if defined(_ALPHATEST_ON)
	    float Alpha = SAMPLE_TEXTURE2D(_BaseMap , sampler_BaseMap , input.uv.xy).a;
	    AlphaCutOff(Alpha,input.positionCS);
	#endif

	#if defined(LOD_FADE_CROSSFADE)
	    LODFadeCrossFade(input.positionCS);
	#endif

	return input.positionCS.z;
}

uint PlantsAoMaskPassFragment(PlantsVaryings input) : SV_TARGET
{
    #ifndef SIM_PROCEDURAL_INSTANCING_ENABLED
	    UNITY_SETUP_INSTANCE_ID(input);
	#endif

    // 深度图已经包含了各种计算, 只需要直接按深度图写入即可
	float cameraDepth = LOAD_TEXTURE2D_X(_CameraDepthTexture, input.positionCS.xy).r;
	clip(cameraDepth - input.positionCS.z);
	clip(input.positionCS.z - cameraDepth);

	return 1;
}

float4 GetShadowCoord(float3 positionWS, float4 positionCS)
{
	#if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
	return ComputeScreenPos(positionCS);
	#else
	return TransformWorldToShadowCoord(positionWS);
	#endif
}

#endif // PLANTS_LIB_INCLUDED