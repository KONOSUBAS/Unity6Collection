using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ProbeGI
{
    public static class ProbeGIConstants
    {
        // ---------------------------------------------------------------------
        // 双分辨率约定（Global 段 + OBB Local 段共存于同一张 atlas）
        // ---------------------------------------------------------------------
        // Global 段：覆盖整个场景的 base grid，spacing = GISystem.GlobalProbeSpacing。
        //            位于 OBB 之外，或 OBB BaseNode 的 8 个角点（与 grid 自然对齐）。
        //            每个探针使用 8×8 octahedral 采样 → 64 texels/probe。
        // Local 段：仅在 OBB volume 内部、subdivisionLevel > 0 的细分角点。
        //            每个探针使用 16×16 octahedral 采样 → 256 texels/probe。
        // ---------------------------------------------------------------------
        public const int GlobalOctRes = 8;
        public const int LocalOctRes = 16;
        public const int GlobalTexelsPerProbe = GlobalOctRes * GlobalOctRes;   // 64
        public const int LocalTexelsPerProbe = LocalOctRes * LocalOctRes;      // 256

        /// <summary>
        /// 全局探针网格的世界空间间距（米）。同时作为 ProbeGIOBBVolume.BaseNodeSize 的
        /// 默认值，保证 OBB BaseNode 角点天然落在 global grid 上（→ 自动去重 / 无缝过渡）。
        /// </summary>
        public const float DefaultGlobalProbeSpacing = 16f;

        // ---------------------------------------------------------------------
        // Atlas 数据布局（两张 BC7 纹理，无 .bytes 中间产物）：
        //   AtlasA (sRGB RGBA8 → BC7): R/G/B = Albedo, A = TransInterior
        //   AtlasB (Linear RGBA8 → BC7): R/G = OctNormal, B = Distance, A = SkyVisibility
        //
        // TransInterior 在 alpha 单字节内做互斥编码 (BC7 对单通道无 bitpack):
        //   Exterior [0, 0.5]: Translucency (0 = 全透明, 0.5 = 不透明)
        //   Interior [0.5, 1]: InteriorMask  (0.5 = 边界, 1 = 完全室内)
        //   代价: 室内不能同时表现 translucency
        //
        // Atlas 内部为分段布局（编织在同一张 RT）：
        //   段 1 (Y=[0, LocalSegmentY)):    N_global 个 8×8  tile, tilesPerRow=W/8
        //   段 2 (Y=[LocalSegmentY, end)):  N_local  个 16×16 tile, tilesPerRow=W/16
        //   公共宽度 W 必须是 16 的倍数（最小公倍数对齐）。
        //
        // 探针索引也按段分布:
        //   [0, SegmentSplit)            → 全局段
        //   [SegmentSplit, totalCount)   → OBB 段
        // ---------------------------------------------------------------------

        public const int BrickProbeCountPerDim = 4;
        public const int BrickProbeCountTotal = BrickProbeCountPerDim * BrickProbeCountPerDim * BrickProbeCountPerDim; // 64

        public const int MaxSubdivisionLevels = 5;
    }

    /// <summary>
    /// Per-probe metadata stored on CPU.
    /// octAtlasOffset is the linear index of this probe's 16x16 tile within the atlas.
    /// </summary>
    [Serializable]
    [StructLayout(LayoutKind.Sequential)]
    public struct ProbeGIDesc
    {
        public Vector3 position;
        public int subdivisionLevel;
        public int octAtlasOffset;
        public uint validMask;
    }

    /// <summary>
    /// Brick: a 4x4x4 cluster of probes at a given subdivision level.
    /// </summary>
    [Serializable]
    [StructLayout(LayoutKind.Sequential)]
    public struct ProbeGIBrickDesc
    {
        public Vector3Int position;
        public int subdivisionLevel;
        public int probeStartIndex;
        public int probeCount;
    }

    /// <summary>
    /// Cell: a spatial region containing multiple bricks.
    /// Used as the streaming/loading granularity.
    /// </summary>
    [Serializable]
    [StructLayout(LayoutKind.Sequential)]
    public struct ProbeGICellDesc
    {
        public Bounds bounds;
        public int cellIndex;
        public int brickStartIndex;
        public int brickCount;
        public int totalProbeCount;
    }

    /// <summary>
    /// SH L1 coefficients for a single probe (4 coefficients x 3 color channels = 12 floats).
    /// Layout matches the GPU StructuredBuffer.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProbeGISHL1
    {
        public Vector4 shAr; // L0.r, L1{-1,0,1}.r
        public Vector4 shAg; // L0.g, L1{-1,0,1}.g
        public Vector4 shAb; // L0.b, L1{-1,0,1}.b
    }

    /// <summary>
    /// Records neighbor indices for an embedded (culled) probe.
    /// At runtime, the culled probe's SH is estimated by blending its valid neighbors.
    /// </summary>
    [Serializable]
    [StructLayout(LayoutKind.Sequential)]
    public struct ProbeGINeighborInfo
    {
        public int probeIndex;
        /// <summary>
        /// Up to 6 face-adjacent neighbor indices (-1 if none).
        /// Order: +X, -X, +Y, -Y, +Z, -Z.
        /// </summary>
        public int n0, n1, n2, n3, n4, n5;

        public int GetNeighbor(int face) => face switch
        {
            0 => n0, 1 => n1, 2 => n2,
            3 => n3, 4 => n4, 5 => n5,
            _ => -1
        };

        public int ValidNeighborCount
        {
            get
            {
                int count = 0;
                if (n0 >= 0) count++;
                if (n1 >= 0) count++;
                if (n2 >= 0) count++;
                if (n3 >= 0) count++;
                if (n4 >= 0) count++;
                if (n5 >= 0) count++;
                return count;
            }
        }

        public static ProbeGINeighborInfo Invalid(int probeIdx) => new ProbeGINeighborInfo
        {
            probeIndex = probeIdx,
            n0 = -1, n1 = -1, n2 = -1,
            n3 = -1, n4 = -1, n5 = -1
        };
    }
}
