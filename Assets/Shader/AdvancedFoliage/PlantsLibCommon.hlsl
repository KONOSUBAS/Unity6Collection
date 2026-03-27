#ifndef PLANTS_LIB_COMMON_INCLUDED
#define PLANTS_LIB_COMMON_INCLUDED

///////////////////////////////////
/////  Shared PBR Functions  //////
///////////////////////////////////

// GGX Distribution
float D_GGXtest(float NdotH, float a2)
{
	float s = (NdotH * a2 - NdotH) * NdotH + 1.0;
	return SafeDiv(a2, s * s);
}

// Smith Joint Height-Correlated Visibility Term
float V_SmithGGXCorrelated(float NdotV, float NdotL, float alpha2)
{
	float GGXV = NdotL * sqrt(NdotV * NdotV * (1.0 - alpha2) + alpha2);
	float GGXL = NdotV * sqrt(NdotL * NdotL * (1.0 - alpha2) + alpha2);
	return 0.5 / (saturate(GGXV + GGXL) + 1e-5);
}

// UE4 Environment BRDF Approximation [Lazarov 2013, "Getting More Physical in Call of Duty: Black Ops II"]
float2 EnvBRDFApprox(float roughness, float NoV)
{
	const float4 c0 = float4(-1.0, -0.0275, -0.572, 0.022);
	const float4 c1 = float4(1.0, 0.0425, 1.040, -0.040);
	float4 r = roughness * c0 + c1;
	float fresnelApprox = exp2(-9.28 * NoV);
	float coreTerm = min(r.x * r.x, fresnelApprox) * r.x + r.y;
	float2 ScaleBias = float2(-1.04, 1.04) * coreTerm + r.zw;
	return ScaleBias;
}

// GGX Distribution for Subsurface Scattering (fixed roughness)
half D_GGX_Plants(half NoH, half roughness)
{
	half a2 = roughness * roughness;
	half d = NoH * NoH * (a2 - 1.0) + 1.0;
	return a2 / (PI * d * d + 1e-5);
}

// Multi-bounce Ambient Occlusion [Frostbite: Moving to PBR]
half3 AOMultiBounce(half3 albedo, half ao)
{
	half3 a = 2.0404 * albedo - 0.3324;
	half3 b = -4.7951 * albedo + 0.6417;
	half3 c = 2.7552 * albedo + 0.6903;
	return max(ao, ((ao * a + b) * ao + c) * ao);
}

// Angle fix for grazing angles
float angleFix(float NoV, float VoL)
{
	float fixFactor = saturate(NoV + 0.2) * saturate(saturate(VoL) + 0.5);
	float weight = saturate(VoL + 1.0);
	return lerp(fixFactor, 1.0, weight);
}

// Overlay blend mode
half3 Overlay(half3 base, half3 blend)
{
	return lerp(
		2.0 * base * blend,
		1.0 - 2.0 * (1.0 - base) * (1.0 - blend),
		step(0.5, base)
	);
}

#endif // PLANTS_LIB_COMMON_INCLUDED
