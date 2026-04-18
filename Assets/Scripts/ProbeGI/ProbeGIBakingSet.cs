using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace ProbeGI
{
    /// <summary>
    /// ScriptableObject that stores baked Probe GI metadata and references the two
    /// BC7-compressed Texture2D atlases produced by ProbeGIBaker.
    ///
    /// Layout per probe = 16x16 octahedral tile, packed across two atlases:
    ///   AtlasA (sRGB RGBA8 → BC7): Albedo.rgb + TransInterior.a
    ///   AtlasB (Linear RGBA8 → BC7): NormalX, NormalY, Distance, SkyVisibility
    ///
    /// 不再使用 .bytes 序列化 — atlas 本身就是持久化产物，运行时由 GPU 硬件解压采样。
    /// </summary>
    [CreateAssetMenu(fileName = "ProbeGIBakingSet", menuName = "Rendering/Probe GI Baking Set")]
    public class ProbeGIBakingSet : ScriptableObject
    {
        [Header("Global")]
        [SerializeField] Bounds m_SceneBounds;
        [SerializeField] int m_GlobalOctRes = ProbeGIConstants.GlobalOctRes;
        [SerializeField] int m_LocalOctRes = ProbeGIConstants.LocalOctRes;
        [SerializeField] int m_MaxSubdivisionLevel = 3;
        [SerializeField] float m_MinBrickSize = 1.0f;

        [Header("Cell & Brick Descriptors")]
        [SerializeField] List<ProbeGICellDesc> m_Cells = new();
        [SerializeField] List<ProbeGIBrickDesc> m_Bricks = new();
        [SerializeField] List<ProbeGIDesc> m_Probes = new();

        [Header("Embedded Probe Culling")]
        [SerializeField] List<ProbeGINeighborInfo> m_EmbeddedProbeNeighbors = new();

        [Header("Baked Atlas Assets (BC7)")]
        [Tooltip("AtlasA: sRGB RGBA8 → BC7. R/G/B = Albedo, A = TransInterior")]
        [SerializeField] Texture2D m_AtlasA;
        [Tooltip("AtlasB: Linear RGBA8 → BC7. R/G = OctNormal, B = Distance, A = SkyVis")]
        [SerializeField] Texture2D m_AtlasB;

        [Header("Atlas Layout (segmented: top=8x8 global, bottom=16x16 local)")]
        [SerializeField] int m_AtlasWidth;
        [SerializeField] int m_AtlasHeight;
        [Tooltip("探针索引分段点：[0, SegmentSplit) 全局 8×8 段，[SegmentSplit, total) OBB 16×16 段")]
        [SerializeField] int m_SegmentSplit;
        [Tooltip("全局段一行多少个 8×8 tile (= AtlasWidth / 8)")]
        [SerializeField] int m_GlobalTilesPerRow;
        [Tooltip("OBB 段一行多少个 16×16 tile (= AtlasWidth / 16)")]
        [SerializeField] int m_LocalTilesPerRow;
        [Tooltip("OBB 段在 atlas 中的起始 Y 像素（必须是 16 对齐）")]
        [SerializeField] int m_LocalSegmentY;

        // --- Public accessors ---

        public Bounds SceneBounds => m_SceneBounds;
        public int GlobalOctRes => m_GlobalOctRes;
        public int LocalOctRes => m_LocalOctRes;
        public int MaxSubdivisionLevel => m_MaxSubdivisionLevel;
        public float MinBrickSize => m_MinBrickSize;
        public IReadOnlyList<ProbeGICellDesc> Cells => m_Cells;
        public IReadOnlyList<ProbeGIBrickDesc> Bricks => m_Bricks;
        public IReadOnlyList<ProbeGIDesc> Probes => m_Probes;
        public int TotalProbeCount => m_Probes.Count;
        public IReadOnlyList<ProbeGINeighborInfo> EmbeddedProbeNeighbors => m_EmbeddedProbeNeighbors;

        public Texture2D AtlasA => m_AtlasA;
        public Texture2D AtlasB => m_AtlasB;
        public int AtlasWidth => m_AtlasWidth;
        public int AtlasHeight => m_AtlasHeight;
        public int SegmentSplit => m_SegmentSplit;
        public int GlobalTilesPerRow => m_GlobalTilesPerRow;
        public int LocalTilesPerRow => m_LocalTilesPerRow;
        public int LocalSegmentY => m_LocalSegmentY;

        public int GlobalProbeCount => m_SegmentSplit;
        public int LocalProbeCount => m_Probes.Count - m_SegmentSplit;

        public bool HasValidData => m_AtlasA != null && m_AtlasB != null && m_Probes.Count > 0;

        // --- Editor baking API ---

#if UNITY_EDITOR
        /// <summary>
        /// Sets bake results: probe metadata + the two BC7 atlas texture assets.
        /// </summary>
        public void SetBakeResults(
            Bounds sceneBounds,
            List<ProbeGICellDesc> cells,
            List<ProbeGIBrickDesc> bricks,
            List<ProbeGIDesc> probes,
            Texture2D atlasA,
            Texture2D atlasB,
            int atlasWidth,
            int atlasHeight,
            int segmentSplit,
            int globalTilesPerRow,
            int localTilesPerRow,
            int localSegmentY)
        {
            m_SceneBounds = sceneBounds;
            m_Cells = cells ?? new List<ProbeGICellDesc>();
            m_Bricks = bricks ?? new List<ProbeGIBrickDesc>();
            m_Probes = probes ?? new List<ProbeGIDesc>();
            m_AtlasA = atlasA;
            m_AtlasB = atlasB;
            m_AtlasWidth = atlasWidth;
            m_AtlasHeight = atlasHeight;
            m_SegmentSplit = segmentSplit;
            m_GlobalTilesPerRow = globalTilesPerRow;
            m_LocalTilesPerRow = localTilesPerRow;
            m_LocalSegmentY = localSegmentY;

            EditorUtility.SetDirty(this);
        }

        /// <summary>
        /// Sets placement results from ProbeGIPlacement (cells, bricks, probes, neighbors,
        /// segment split). Does NOT touch atlas references — call SetBakeResults after baking.
        /// segmentSplit is the count of global (8×8) probes; OBB (16×16) probes follow.
        /// </summary>
        public void SetPlacementResults(
            Bounds sceneBounds,
            List<ProbeGICellDesc> cells,
            List<ProbeGIBrickDesc> bricks,
            List<ProbeGIDesc> probes,
            List<ProbeGINeighborInfo> embeddedNeighbors,
            int segmentSplit)
        {
            m_SceneBounds = sceneBounds;
            m_Cells = cells ?? new List<ProbeGICellDesc>();
            m_Bricks = bricks ?? new List<ProbeGIBrickDesc>();
            m_Probes = probes ?? new List<ProbeGIDesc>();
            m_EmbeddedProbeNeighbors = embeddedNeighbors ?? new List<ProbeGINeighborInfo>();
            m_SegmentSplit = segmentSplit;

            EditorUtility.SetDirty(this);
        }
#endif
    }
}
