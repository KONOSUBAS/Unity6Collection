using System.Collections.Generic;
using UnityEngine;

namespace ProbeGI
{
    /// <summary>
    /// Oriented Bounding Box volume for local high-density probe placement.
    /// Artists place this on regions requiring finer light probe detail (buildings, interiors, etc.).
    /// The OBB is defined by the GameObject's Transform (position, rotation, scale).
    /// The octree subdivision and probe generation are driven by Editor/ProbeGIPlacement.
    /// </summary>
    [ExecuteAlways]
    public class ProbeGIOBBVolume : MonoBehaviour
    {
        [Header("Octree Parameters")]
        [Tooltip("Size of the base octree node before any subdivision (meters). " +
                 "MUST equal ProbeGISystem.GlobalProbeSpacing — otherwise OBB BaseNode 角点不会和 " +
                 "global grid 重合，会出现重影/孔洞。")]
        [SerializeField] float m_BaseNodeSize = ProbeGIConstants.DefaultGlobalProbeSpacing;

        [Tooltip("Minimum leaf node size after adaptive subdivision (meters).")]
        [SerializeField] float m_MinNodeSize = 2f;

        [Tooltip("Conservative inflation distance applied to geometry bounds " +
                 "to encourage subdivision near surfaces (meters).")]
        [SerializeField] float m_GeometryInflation = 1.0f;

        [Header("Filtering")]
        [Tooltip("Layer mask for geometry detection during subdivision.")]
        [SerializeField] LayerMask m_GeometryLayers = ~0;

        [Tooltip("If true, only static geometry is considered for subdivision.")]
        [SerializeField] bool m_StaticOnly = true;

        // --- Public accessors ---

        /// <summary>OBB center in world space.</summary>
        public Vector3 Center => transform.position;

        /// <summary>OBB rotation in world space.</summary>
        public Quaternion Rotation => transform.rotation;

        /// <summary>OBB half-extents in local space (derived from lossyScale * 0.5).</summary>
        public Vector3 HalfExtents => Vector3.Scale(transform.lossyScale, Vector3.one * 0.5f);

        public float BaseNodeSize => m_BaseNodeSize;
        public float MinNodeSize => m_MinNodeSize;
        public float GeometryInflation => m_GeometryInflation;
        public LayerMask GeometryLayers => m_GeometryLayers;
        public bool StaticOnly => m_StaticOnly;

        /// <summary>
        /// World-to-local matrix for this OBB. Octree operations happen in local space
        /// where the OBB becomes an axis-aligned box centered at origin with half-extents = HalfExtents.
        /// </summary>
        public Matrix4x4 WorldToOBB => transform.worldToLocalMatrix;

        /// <summary>Local-to-world matrix.</summary>
        public Matrix4x4 OBBToWorld => transform.localToWorldMatrix;

        /// <summary>Number of subdivision levels: log2(baseNodeSize / minNodeSize).</summary>
        public int MaxSubdivisionLevels
        {
            get
            {
                if (m_MinNodeSize <= 0 || m_BaseNodeSize <= m_MinNodeSize)
                    return 0;
                return Mathf.RoundToInt(Mathf.Log(m_BaseNodeSize / m_MinNodeSize, 2f));
            }
        }

        void Reset()
        {
            // 新建组件时如果场景里有 ProbeGISystem，自动跟随它的 spacing 保证全局对齐
            var sys = ProbeGISystem.Instance;
            if (sys != null)
                m_BaseNodeSize = sys.GlobalProbeSpacing;
        }

        void OnValidate()
        {
            m_BaseNodeSize = Mathf.Max(m_BaseNodeSize, 1f);
            m_MinNodeSize = Mathf.Clamp(m_MinNodeSize, 0.25f, m_BaseNodeSize);
            m_GeometryInflation = Mathf.Max(m_GeometryInflation, 0f);

            float ratio = m_BaseNodeSize / m_MinNodeSize;
            if (!Mathf.IsPowerOfTwo(Mathf.RoundToInt(ratio)))
            {
                int pow = Mathf.ClosestPowerOfTwo(Mathf.RoundToInt(ratio));
                m_MinNodeSize = m_BaseNodeSize / pow;
            }

            // BaseNode 必须等于 global spacing，否则 BaseNode 角点不会落在 global grid 上
            // → 全局段 / OBB 段在边界处会出现两套不重合的探针
            var sys = ProbeGISystem.Instance;
            if (sys != null && !Mathf.Approximately(m_BaseNodeSize, sys.GlobalProbeSpacing))
            {
                Debug.LogWarning(
                    $"[ProbeGIOBBVolume] BaseNodeSize ({m_BaseNodeSize}m) != " +
                    $"ProbeGISystem.GlobalProbeSpacing ({sys.GlobalProbeSpacing}m). " +
                    $"OBB BaseNode 角点将不会与全局 grid 对齐，可能导致探针重影/孔洞。",
                    this);
            }
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 0.4f, 0.15f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(Vector3.zero, Vector3.one);

            Gizmos.color = new Color(0.2f, 0.8f, 0.4f, 0.6f);
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.25f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(Vector3.zero, Vector3.one);

            Gizmos.color = new Color(0.3f, 1f, 0.5f, 1f);
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one);

            // Draw base node grid preview
            DrawBaseNodeGrid();

            // Draw cached octree and probes if available
            Gizmos.matrix = Matrix4x4.identity;
            if (m_CachedResult.rootNodes != null)
            {
                ProbeGIOctreeBuilder.DrawOctreeGizmos(m_CachedResult.rootNodes);
                ProbeGIOctreeBuilder.DrawProbeGizmos(
                    m_CachedResult.probePositionsWorld,
                    m_CachedResult.probeLevels);
            }
        }

        void DrawBaseNodeGrid()
        {
            Vector3 halfExt = Vector3.one * 0.5f;

            Vector3 worldSize = transform.lossyScale;
            int nx = Mathf.Max(1, Mathf.CeilToInt(worldSize.x / m_BaseNodeSize));
            int ny = Mathf.Max(1, Mathf.CeilToInt(worldSize.y / m_BaseNodeSize));
            int nz = Mathf.Max(1, Mathf.CeilToInt(worldSize.z / m_BaseNodeSize));

            Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.3f);

            Vector3 cellSize = new Vector3(1f / nx, 1f / ny, 1f / nz);
            Vector3 origin = -halfExt;

            for (int x = 0; x <= nx; x++)
            for (int y = 0; y <= ny; y++)
            for (int z = 0; z <= nz; z++)
            {
                Vector3 p = origin + new Vector3(x * cellSize.x, y * cellSize.y, z * cellSize.z);

                if (x < nx) Gizmos.DrawLine(p, p + new Vector3(cellSize.x, 0, 0));
                if (y < ny) Gizmos.DrawLine(p, p + new Vector3(0, cellSize.y, 0));
                if (z < nz) Gizmos.DrawLine(p, p + new Vector3(0, 0, cellSize.z));
            }
        }

        // --- Preview cache ---

        ProbeGIOctreeBuilder.PlacementResult m_CachedResult;

        /// <summary>
        /// Generates and caches a preview of the octree and probe placement for this volume.
        /// Called from the custom editor or menu.
        /// </summary>
        public void GeneratePreview()
        {
            var geoBounds = ProbeGIOctreeBuilder.CollectGeometryBounds(m_GeometryLayers, m_StaticOnly);

            int maxLevels = MaxSubdivisionLevels;
            Debug.Log($"ProbeGIOBBVolume: Geometry bounds={geoBounds.Length}, " +
                      $"MaxSubdivLevels={maxLevels} (Base={m_BaseNodeSize}m → Min={m_MinNodeSize}m), " +
                      $"StaticOnly={m_StaticOnly}");

            if (geoBounds.Length == 0)
            {
                Debug.LogWarning("ProbeGIOBBVolume: No geometry found! " +
                    "If your scene objects are not marked Static, uncheck 'Static Only' in the Inspector.");
            }

            m_CachedResult = ProbeGIOctreeBuilder.Generate(this, geoBounds);
            Debug.Log($"ProbeGIOBBVolume Preview: {m_CachedResult.probePositionsWorld.Count} probes, " +
                      $"{CountLeaves(m_CachedResult.rootNodes)} leaf nodes, " +
                      $"{m_CachedResult.rootNodes.Count} root nodes.");
        }

        public void ClearPreview()
        {
            m_CachedResult = default;
        }

        static int CountLeaves(List<OctreeNode> roots)
        {
            int count = 0;
            if (roots == null) return 0;
            foreach (var r in roots)
                CountLeavesRecursive(r, ref count);
            return count;
        }

        static void CountLeavesRecursive(OctreeNode node, ref int count)
        {
            if (node.IsLeaf) { count++; return; }
            foreach (var c in node.children)
                CountLeavesRecursive(c, ref count);
        }
#endif
    }
}
