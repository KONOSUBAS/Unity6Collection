#ifndef RAIN_SPLASH_EFFECT_COMMON_INCLUDED
#define RAIN_SPLASH_EFFECT_COMMON_INCLUDED

// SplashData layout — must match your generation compute shader.
// Stride: 48 bytes (12 floats), 16-byte aligned rows.
struct SplashData
{
    float3 positionWS;    // 12B
    float  startTime;     //  4B  — _Time.y at spawn      (row 0: 16B)
    float3 normalWS;      // 12B
    float  lifeTime;      //  4B  — duration in seconds    (row 1: 16B)
    float  size;          //  4B
    float  rotation;      //  4B  — radians around normal
    float  intensity;     //  4B
    float  _padding;      //  4B                           (row 2: 16B)
};

float SplashGetLifeNorm(SplashData s, float currentTime)
{
    return saturate((currentTime - s.startTime) / max(s.lifeTime, 1e-5));
}

void SplashBuildRotatedBasis(float3 normalWS, float rotationRad,
                             out float3 tangentWS, out float3 bitangentWS)
{
    float3 n = normalize(normalWS);
    float3 refAxis = abs(n.y) < 0.95 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
    float3 t = normalize(cross(refAxis, n));
    float3 b = normalize(cross(n, t));

    float cosR = cos(rotationRad);
    float sinR = sin(rotationRad);
    tangentWS   = t * cosR + b * sinR;
    bitangentWS = b * cosR - t * sinR;
}

#endif
