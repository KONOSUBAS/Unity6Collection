#ifndef RAIN_SPLASH_PROBE_INDIRECT_COMMON_INCLUDED
#define RAIN_SPLASH_PROBE_INDIRECT_COMMON_INCLUDED

struct RainSplashProbePoint
{
    float3 positionWS;
    float upDot;
    float3 normalWS;
    float rainDepthDeltaWS;
};

StructuredBuffer<RainSplashProbePoint> gRainSplashProbePoints;
float4 _RainSplashEffectScale;
float _RainSplashEffectNormalOffset;

RainSplashProbePoint RainSplashGetProbePoint(uint instanceID)
{
    return gRainSplashProbePoints[instanceID];
}

void RainSplashBuildSurfaceBasis(float3 normalWS, out float3 tangentWS, out float3 bitangentWS)
{
    float3 n = normalize(normalWS);
    float3 refAxis = abs(n.y) < 0.95 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
    tangentWS = normalize(cross(refAxis, n));
    bitangentWS = normalize(cross(n, tangentWS));
}

float3 RainSplashTransformVertexToWS(RainSplashProbePoint probePoint, float3 positionOS)
{
    float3 tangentWS, bitangentWS;
    RainSplashBuildSurfaceBasis(probePoint.normalWS, tangentWS, bitangentWS);

    float3 scaledOS = positionOS * _RainSplashEffectScale.xyz;
    return probePoint.positionWS +
           probePoint.normalWS * _RainSplashEffectNormalOffset +
           tangentWS * scaledOS.x +
           probePoint.normalWS * scaledOS.y +
           bitangentWS * scaledOS.z;
}

float3 RainSplashTransformDirectionToWS(RainSplashProbePoint probePoint, float3 directionOS)
{
    float3 tangentWS, bitangentWS;
    RainSplashBuildSurfaceBasis(probePoint.normalWS, tangentWS, bitangentWS);

    return normalize(
        tangentWS * directionOS.x +
        probePoint.normalWS * directionOS.y +
        bitangentWS * directionOS.z);
}

#endif
