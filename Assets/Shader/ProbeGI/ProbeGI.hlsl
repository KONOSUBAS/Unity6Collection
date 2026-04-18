#ifndef PROBE_GI_INCLUDED
#define PROBE_GI_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

// ---------------------------------------------------------------------------
// Two BC7-compressed Atlas textures (持久化烘焙资产，运行时硬件解压)
//
// _ProbeGIAtlasA (RGBA8 sRGB → linear after sample):
//   .rgb = Albedo (linear after sRGB decode)
//   .a   = TransInterior (互斥编码 / 单字节)
//
// _ProbeGIAtlasB (RGBA8 Linear):
//   .r = NormalX (oct-encoded, [0,1] → [-1,1])
//   .g = NormalY
//   .b = Distance (normalized [0,1], multiply by _MaxProbeDistance to recover)
//   .a = SkyVisibility [0,1]
//
// TransInterior 互斥编码（BC7 压缩约束 — alpha 单通道无法 bitpacking）:
//   Exterior 区间 [0, 0.5]:  Translucency  (0 = 完全透明, 0.5 = 不透明)
//   Interior 区间 [0.5, 1.0]: InteriorMask  (0.5 = 刚进入室内, 1.0 = 完全室内)
//   解码:
//     translucency = saturate(1 - ti * 2)    → [0, 0.5] 映射到 [1, 0]
//     interiorMask = saturate(ti * 2 - 1)    → [0.5, 1] 映射到 [0, 1]
//   代价: 室内无法表现透明物体（绝大多数透明面是室外植被，可接受的妥协）
// ---------------------------------------------------------------------------
Texture2D<float4> _ProbeGIAtlasA;
Texture2D<float4> _ProbeGIAtlasB;

// ---------------------------------------------------------------------------
// Segmented atlas constants (set globally by ProbeGISystem.cs)
// ---------------------------------------------------------------------------
// 探针索引按段分布:
//   [0, _ProbeGISegmentSplit)              → GLOBAL 段, 8×8 tile, tilesPerRow=_ProbeGIGlobalTilesPerRow,
//                                            atlas Y 范围 [0, _ProbeGILocalSegmentY)
//   [_ProbeGISegmentSplit, _ProbeGIProbeCount) → LOCAL 段, 16×16 tile, tilesPerRow=_ProbeGILocalTilesPerRow,
//                                            atlas Y 范围 [_ProbeGILocalSegmentY, atlasHeight)
//
// _ProbeGIAtlasSize:           (atlasWidth, atlasHeight, 1/atlasWidth, 1/atlasHeight)
// _ProbeGIWorldBoundsMin/Max:  world-space AABB
// _ProbeGIProbeCount:          总探针数
// _ProbeGISegmentSplit:        全局段数量（也是 OBB 段在 probe-index 上的起点）
// _ProbeGIGlobalTilesPerRow:   全局段一行多少 8×8 tile (= atlasWidth / 8)
// _ProbeGILocalTilesPerRow:    OBB  段一行多少 16×16 tile (= atlasWidth / 16)
// _ProbeGILocalSegmentY:       OBB  段在 atlas 中的起始 Y 像素
// ---------------------------------------------------------------------------
float4 _ProbeGIAtlasSize;
float4 _ProbeGIWorldBoundsMin;
float4 _ProbeGIWorldBoundsMax;

int _ProbeGIProbeCount;
int _ProbeGISegmentSplit;
int _ProbeGIGlobalTilesPerRow;
int _ProbeGILocalTilesPerRow;
int _ProbeGILocalSegmentY;

// 双分辨率常量（编译时常量，避免运行时分支依赖 cbuffer）
#define PROBE_GI_GLOBAL_OCT_RES   8
#define PROBE_GI_LOCAL_OCT_RES    16
#define PROBE_GI_PROBE_COUNT      _ProbeGIProbeCount

// ---------------------------------------------------------------------------
// SH result buffer (written by ProbeGIOctToSH.compute)
// ---------------------------------------------------------------------------
struct ProbeGISHL1
{
    float4 shAr; // L0.r, L1{-1,0,1}.r
    float4 shAg; // L0.g, L1{-1,0,1}.g
    float4 shAb; // L0.b, L1{-1,0,1}.b
};

#if defined(PROBE_GI_USE_SH_BUFFER)
StructuredBuffer<ProbeGISHL1> _ProbeGISHResult;
#endif

// ---------------------------------------------------------------------------
// Coordinate helpers — segment-aware
// ---------------------------------------------------------------------------

// 给定全局 probeIndex，返回它在 atlas 内的 tile 原点像素坐标 + 该 tile 的 octRes。
// Global 段：probeIndex < split → 8×8 tile, 顶部段
// Local  段：probeIndex >= split → 16×16 tile, 底部段（Y 起点 = _ProbeGILocalSegmentY）
void GetProbeAtlasInfo(int probeIndex, out int2 origin, out int octRes)
{
    if (probeIndex < _ProbeGISegmentSplit)
    {
        // GLOBAL 段
        int tilesPerRow = _ProbeGIGlobalTilesPerRow;
        int tileX = probeIndex % tilesPerRow;
        int tileY = probeIndex / tilesPerRow;
        origin = int2(tileX, tileY) * PROBE_GI_GLOBAL_OCT_RES;
        octRes = PROBE_GI_GLOBAL_OCT_RES;
    }
    else
    {
        // LOCAL 段
        int localIdx = probeIndex - _ProbeGISegmentSplit;
        int tilesPerRow = _ProbeGILocalTilesPerRow;
        int tileX = localIdx % tilesPerRow;
        int tileY = localIdx / tilesPerRow;
        origin = int2(
            tileX * PROBE_GI_LOCAL_OCT_RES,
            _ProbeGILocalSegmentY + tileY * PROBE_GI_LOCAL_OCT_RES);
        octRes = PROBE_GI_LOCAL_OCT_RES;
    }
}

// 仅取 octRes（不需要原点时的快捷方式）
int GetProbeOctRes(int probeIndex)
{
    return (probeIndex < _ProbeGISegmentSplit) ? PROBE_GI_GLOBAL_OCT_RES : PROBE_GI_LOCAL_OCT_RES;
}

// 旧 API 兼容包装（仅取 origin）— 注意：不能再假设 octRes
int2 ProbeIndexToAtlasTileOrigin(int probeIndex)
{
    int2 origin;
    int octRes;
    GetProbeAtlasInfo(probeIndex, origin, octRes);
    return origin;
}

// Direction → octahedral UV [0,1]^2
float2 DirectionToOctUV(float3 dir)
{
    float2 encoded = PackNormalOctQuadEncode(normalize(dir));
    return encoded * 0.5 + 0.5;
}

// Octahedral UV [0,1]^2 → direction
float3 OctUVToDirection(float2 octUV)
{
    float2 encoded = octUV * 2.0 - 1.0;
    return UnpackNormalOctQuadEncode(encoded);
}

// ---------------------------------------------------------------------------
// Texel data structure and unpacking
// ---------------------------------------------------------------------------

struct ProbeGITexelData
{
    half3 albedo;
    half  translucency;
    half  interiorMask;
    half3 normal;
    half  distanceToSurface;
    half  skyVisibility;
};

// 从两张 atlas 的 normalized float4 还原 texel 数据（无位运算）
ProbeGITexelData UnpackProbeGITexelFromAtlas(float4 atlasA, float4 atlasB)
{
    ProbeGITexelData data;

    // AtlasA 由 sRGB 视图采样 → .rgb 已是 linear
    data.albedo = half3(atlasA.rgb);

    // TransInterior 互斥解码
    half ti = half(atlasA.a);
    data.translucency = saturate(1.0h - ti * 2.0h);
    data.interiorMask = saturate(ti * 2.0h - 1.0h);

    // AtlasB 是 Linear，原样使用
    float2 octEncoded = atlasB.rg * 2.0 - 1.0;
    data.normal = half3(UnpackNormalOctQuadEncode(octEncoded));
    data.distanceToSurface = half(atlasB.b);
    data.skyVisibility = half(atlasB.a);

    return data;
}

// ---------------------------------------------------------------------------
// Atlas access
// ---------------------------------------------------------------------------

ProbeGITexelData LoadProbeGITexel(int probeIndex, int2 localCoord)
{
    int2 origin;
    int octRes;
    GetProbeAtlasInfo(probeIndex, origin, octRes);
    int3 coord = int3(origin + localCoord, 0);
    float4 a = _ProbeGIAtlasA.Load(coord);
    float4 b = _ProbeGIAtlasB.Load(coord);
    return UnpackProbeGITexelFromAtlas(a, b);
}

ProbeGITexelData LoadProbeGITexelByDirection(int probeIndex, float3 direction)
{
    int2 origin;
    int octRes;
    GetProbeAtlasInfo(probeIndex, origin, octRes);
    float2 octUV = DirectionToOctUV(direction);
    int2 localCoord = int2(octUV * octRes);
    localCoord = clamp(localCoord, 0, octRes - 1);
    int3 coord = int3(origin + localCoord, 0);
    float4 a = _ProbeGIAtlasA.Load(coord);
    float4 b = _ProbeGIAtlasB.Load(coord);
    return UnpackProbeGITexelFromAtlas(a, b);
}

// 仅取 SkyVisibility（shadow fallback 等场景的轻量路径）
half SampleProbeGISkyVisibility(int probeIndex, int2 localCoord)
{
    int2 origin;
    int octRes;
    GetProbeAtlasInfo(probeIndex, origin, octRes);
    return half(_ProbeGIAtlasB.Load(int3(origin + localCoord, 0)).a);
}

// ---------------------------------------------------------------------------
// Solid angle weight for octahedral texel integration
// ---------------------------------------------------------------------------
float OctahedralTexelSolidAngle(float2 octUV)
{
    float3 dir = OctUVToDirection(octUV);
    float l1 = abs(dir.x) + abs(dir.y) + abs(dir.z);
    return 1.0 / (l1 * l1 * l1);
}

// ---------------------------------------------------------------------------
// Direction → Cubemap face index + 2D UV
// Face order: 0=+X, 1=-X, 2=+Y, 3=-Y, 4=+Z, 5=-Z
// ---------------------------------------------------------------------------
void DirectionToCubeFaceUV(float3 dir, out int faceIndex, out float2 uv)
{
    float3 absDir = abs(dir);
    float maxComp = Max3(absDir.x, absDir.y, absDir.z);

    float ma, sc, tc;
    if (maxComp == absDir.x)
    {
        faceIndex = dir.x > 0 ? 0 : 1;
        ma = absDir.x;
        sc = dir.x > 0 ? -dir.z : dir.z;
        tc = -dir.y;
    }
    else if (maxComp == absDir.y)
    {
        faceIndex = dir.y > 0 ? 2 : 3;
        ma = absDir.y;
        sc = dir.x;
        tc = dir.y > 0 ? dir.z : -dir.z;
    }
    else
    {
        faceIndex = dir.z > 0 ? 4 : 5;
        ma = absDir.z;
        sc = dir.z > 0 ? dir.x : -dir.x;
        tc = -dir.y;
    }

    uv = float2(sc, tc) / (2.0 * ma) + 0.5;
}

#endif // PROBE_GI_INCLUDED
