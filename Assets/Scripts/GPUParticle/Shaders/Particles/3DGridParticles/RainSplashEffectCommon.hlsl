#ifndef RAIN_SPLASH_EFFECT_COMMON_INCLUDED
#define RAIN_SPLASH_EFFECT_COMMON_INCLUDED

// SplashData layout — must match your generation compute shader.
// Stride: 96 bytes (24 floats), 16-byte aligned rows.
struct SplashData
{
    float3 positionWS;    // 12B
    float  startTime;     //  4B  — _Time.y at spawn      (row 0: 16B)
    float3 normalWS;      // 12B
    float  lifeTime;      //  4B  — duration in seconds    (row 1: 16B)
    float3 startsize;     // 12B
    float  intensity;     //  4B                           (row 2: 16B)
    float3 endsize;       // 12B
    float  _pad0;         //  4B                           (row 3: 16B)
    float3 startangle;    // 12B  — euler angles (radians) at birth
    float  _pad1;         //  4B                           (row 4: 16B)
    float3 endangle;      // 12B  — euler angles (radians) at death
    float  _pad2;         //  4B                           (row 5: 16B)
};

float SplashGetLifeNorm(SplashData s, float currentTime)
{
    return saturate((currentTime - s.startTime) / max(s.lifeTime, 1e-5));
}

// Rotate pos around world axes: Rx then Ry then Rz (XYZ intrinsic, radians)
float3 SplashRotate(float3 eulerRad, float3 pos)
{
    float cx = cos(eulerRad.x), sx = sin(eulerRad.x);
    float cy = cos(eulerRad.y), sy = sin(eulerRad.y);
    float cz = cos(eulerRad.z), sz = sin(eulerRad.z);

    // Combined matrix: Rz * Ry * Rx
    float3x3 R = float3x3(
         cy*cz,  sx*sy*cz - cx*sz,  cx*sy*cz + sx*sz,
         cy*sz,  sx*sy*sz + cx*cz,  cx*sy*sz - sx*cz,
           -sy,           sx*cy,             cx*cy
    );
    return mul(R, pos);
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
