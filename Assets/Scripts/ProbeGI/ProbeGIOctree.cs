using System.Collections.Generic;
using UnityEngine;

namespace ProbeGI
{
    /// <summary>
    /// Octree node for adaptive probe placement.
    /// All coordinates are in world space. Nodes are axis-aligned cubes.
    /// </summary>
    public class OctreeNode
    {
        public Vector3 center;
        public float halfSize;
        public int level;
        public OctreeNode[] children;

        public bool IsLeaf => children == null;
        public float Size => halfSize * 2f;
        public Bounds Bounds => new Bounds(center, Vector3.one * Size);

        /// <summary>
        /// Writes the 8 corner positions into the provided array.
        /// Order: (---)(+--)(--+)(+-+)(-+-)(++-)(--+)(+++)
        /// </summary>
        public void GetCorners(Vector3[] corners)
        {
            float h = halfSize;
            corners[0] = center + new Vector3(-h, -h, -h);
            corners[1] = center + new Vector3(+h, -h, -h);
            corners[2] = center + new Vector3(-h, -h, +h);
            corners[3] = center + new Vector3(+h, -h, +h);
            corners[4] = center + new Vector3(-h, +h, -h);
            corners[5] = center + new Vector3(+h, +h, -h);
            corners[6] = center + new Vector3(-h, +h, +h);
            corners[7] = center + new Vector3(+h, +h, +h);
        }

        public void Subdivide()
        {
            children = new OctreeNode[8];
            float childHalf = halfSize * 0.5f;
            int childLevel = level + 1;

            for (int i = 0; i < 8; i++)
            {
                float ox = ((i & 1) == 0) ? -childHalf : +childHalf;
                float oy = ((i & 2) == 0) ? -childHalf : +childHalf;
                float oz = ((i & 4) == 0) ? -childHalf : +childHalf;

                children[i] = new OctreeNode
                {
                    center = center + new Vector3(ox, oy, oz),
                    halfSize = childHalf,
                    level = childLevel
                };
            }
        }
    }

    /// <summary>
    /// Builds an adaptive octree for probe placement within OBB volumes.
    /// Pipeline: OBB → base grid → geometry-driven subdivision → 2:1 balance → probe extraction.
    /// </summary>
    public static class ProbeGIOctreeBuilder
    {
        public struct PlacementResult
        {
            public List<OctreeNode> rootNodes;
            public List<Vector3> probePositionsWorld;
            /// <summary>Subdivision level per probe (higher = finer).</summary>
            public List<int> probeLevels;
        }

        /// <summary>
        /// Full pipeline for a single OBB volume.
        /// </summary>
        public static PlacementResult Generate(ProbeGIOBBVolume volume, Bounds[] worldGeometryBounds)
        {
            var roots = CreateBaseGrid(volume);

            int maxLevels = volume.MaxSubdivisionLevels;
            float inflation = volume.GeometryInflation;

            foreach (var root in roots)
                SubdivideRecursive(root, maxLevels, inflation, worldGeometryBounds);

            EnforceBalanceConstraint(roots, maxLevels);

            ExtractProbePositions(roots, out var positions, out var levels);

            return new PlacementResult
            {
                rootNodes = roots,
                probePositionsWorld = positions,
                probeLevels = levels
            };
        }

        // =====================================================================
        // Step 2: Base grid — snap OBB world AABB to a baseNodeSize grid
        // =====================================================================

        static List<OctreeNode> CreateBaseGrid(ProbeGIOBBVolume volume)
        {
            Bounds worldAABB = ComputeWorldAABB(volume);
            float baseSize = volume.BaseNodeSize;
            float half = baseSize * 0.5f;

            // Snap bounds to grid
            Vector3 gridMin = SnapDown(worldAABB.min, baseSize);
            Vector3 gridMax = SnapUp(worldAABB.max, baseSize);

            int nx = Mathf.Max(1, Mathf.RoundToInt((gridMax.x - gridMin.x) / baseSize));
            int ny = Mathf.Max(1, Mathf.RoundToInt((gridMax.y - gridMin.y) / baseSize));
            int nz = Mathf.Max(1, Mathf.RoundToInt((gridMax.z - gridMin.z) / baseSize));

            var roots = new List<OctreeNode>(nx * ny * nz);

            for (int x = 0; x < nx; x++)
            for (int y = 0; y < ny; y++)
            for (int z = 0; z < nz; z++)
            {
                Vector3 center = gridMin + new Vector3(
                    x * baseSize + half,
                    y * baseSize + half,
                    z * baseSize + half);

                roots.Add(new OctreeNode
                {
                    center = center,
                    halfSize = half,
                    level = 0
                });
            }

            return roots;
        }

        static Bounds ComputeWorldAABB(ProbeGIOBBVolume volume)
        {
            // Compute the world-space AABB that encloses the OBB
            Matrix4x4 ltw = volume.OBBToWorld;
            Vector3 localHalf = Vector3.one * 0.5f;

            // 8 corners of the local unit cube
            var bounds = new Bounds(ltw.MultiplyPoint3x4(Vector3.zero), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                float sx = ((i & 1) == 0) ? -localHalf.x : localHalf.x;
                float sy = ((i & 2) == 0) ? -localHalf.y : localHalf.y;
                float sz = ((i & 4) == 0) ? -localHalf.z : localHalf.z;
                bounds.Encapsulate(ltw.MultiplyPoint3x4(new Vector3(sx, sy, sz)));
            }

            return bounds;
        }

        static Vector3 SnapDown(Vector3 v, float grid)
        {
            return new Vector3(
                Mathf.Floor(v.x / grid) * grid,
                Mathf.Floor(v.y / grid) * grid,
                Mathf.Floor(v.z / grid) * grid);
        }

        static Vector3 SnapUp(Vector3 v, float grid)
        {
            return new Vector3(
                Mathf.Ceil(v.x / grid) * grid,
                Mathf.Ceil(v.y / grid) * grid,
                Mathf.Ceil(v.z / grid) * grid);
        }

        // =====================================================================
        // Step 3: Adaptive subdivision driven by geometry
        // =====================================================================

        static void SubdivideRecursive(OctreeNode node, int maxLevels,
            float inflation, Bounds[] geoBounds)
        {
            if (node.level >= maxLevels)
                return;

            Bounds inflated = node.Bounds;
            inflated.Expand(inflation * 2f);

            bool hasGeometry = false;
            for (int i = 0; i < geoBounds.Length; i++)
            {
                if (inflated.Intersects(geoBounds[i]))
                {
                    hasGeometry = true;
                    break;
                }
            }

            if (!hasGeometry)
                return;

            node.Subdivide();
            foreach (var child in node.children)
                SubdivideRecursive(child, maxLevels, inflation, geoBounds);
        }

        // =====================================================================
        // Step 6: 2:1 Balance constraint — adjacent leaves differ by ≤1 level
        // =====================================================================

        /// <summary>
        /// Iteratively subdivides oversized neighbors until the 2:1 constraint is satisfied.
        /// </summary>
        static void EnforceBalanceConstraint(List<OctreeNode> roots, int maxLevels)
        {
            bool changed = true;
            int safetyCounter = 0;

            while (changed && safetyCounter++ < 50)
            {
                changed = false;

                var leaves = new List<OctreeNode>();
                foreach (var root in roots)
                    CollectLeaves(root, leaves);

                foreach (var leaf in leaves)
                {
                    if (leaf.level <= 0 || leaf.level >= maxLevels)
                        continue;

                    // Sample 6 face-adjacent directions
                    float step = leaf.Size;
                    Vector3[] probes =
                    {
                        leaf.center + new Vector3(+step, 0, 0),
                        leaf.center + new Vector3(-step, 0, 0),
                        leaf.center + new Vector3(0, +step, 0),
                        leaf.center + new Vector3(0, -step, 0),
                        leaf.center + new Vector3(0, 0, +step),
                        leaf.center + new Vector3(0, 0, -step),
                    };

                    foreach (var p in probes)
                    {
                        foreach (var root in roots)
                        {
                            var neighbor = FindLeafContaining(root, p);
                            if (neighbor != null && neighbor != leaf &&
                                neighbor.IsLeaf && neighbor.level < leaf.level - 1 &&
                                neighbor.level < maxLevels)
                            {
                                neighbor.Subdivide();
                                changed = true;
                            }
                        }
                    }
                }
            }
        }

        public static void CollectLeaves(OctreeNode node, List<OctreeNode> leaves)
        {
            if (node.IsLeaf)
            {
                leaves.Add(node);
                return;
            }
            foreach (var child in node.children)
                CollectLeaves(child, leaves);
        }

        static OctreeNode FindLeafContaining(OctreeNode node, Vector3 point)
        {
            float h = node.halfSize;
            Vector3 d = point - node.center;
            if (Mathf.Abs(d.x) > h + 0.001f ||
                Mathf.Abs(d.y) > h + 0.001f ||
                Mathf.Abs(d.z) > h + 0.001f)
                return null;

            if (node.IsLeaf)
                return node;

            foreach (var child in node.children)
            {
                var found = FindLeafContaining(child, point);
                if (found != null)
                    return found;
            }
            return null;
        }

        // =====================================================================
        // Step 4: Extract unique probe positions from leaf corners
        // =====================================================================

        static void ExtractProbePositions(List<OctreeNode> roots,
            out List<Vector3> positions, out List<int> levels)
        {
            // Spatial hash for de-duplication; finest level wins at shared corners
            var map = new Dictionary<long, int>(); // key → index in positions list
            positions = new List<Vector3>();
            levels = new List<int>();

            var corners = new Vector3[8];

            foreach (var root in roots)
                CollectLeafCorners(root, corners, map, positions, levels);
        }

        static void CollectLeafCorners(OctreeNode node, Vector3[] corners,
            Dictionary<long, int> map, List<Vector3> positions, List<int> levels)
        {
            if (!node.IsLeaf)
            {
                foreach (var child in node.children)
                    CollectLeafCorners(child, corners, map, positions, levels);
                return;
            }

            node.GetCorners(corners);
            for (int i = 0; i < 8; i++)
            {
                long key = QuantizePosition(corners[i]);
                if (map.TryGetValue(key, out int idx))
                {
                    if (node.level > levels[idx])
                        levels[idx] = node.level;
                }
                else
                {
                    map[key] = positions.Count;
                    positions.Add(corners[i]);
                    levels.Add(node.level);
                }
            }
        }

        static long QuantizePosition(Vector3 p)
        {
            const float scale = 100f; // 0.01m resolution
            long x = (long)Mathf.RoundToInt(p.x * scale);
            long y = (long)Mathf.RoundToInt(p.y * scale);
            long z = (long)Mathf.RoundToInt(p.z * scale);
            return ((x & 0x1FFFFF) << 42) | ((y & 0x1FFFFF) << 21) | (z & 0x1FFFFF);
        }

        // =====================================================================
        // Geometry bounds collection
        // =====================================================================

        /// <summary>
        /// Collects world-space AABB of all scene renderers matching the filter.
        /// </summary>
        public static Bounds[] CollectGeometryBounds(LayerMask layerMask, bool staticOnly)
        {
            var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var result = new List<Bounds>();

            foreach (var r in renderers)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                if (((1 << r.gameObject.layer) & layerMask) == 0)
                    continue;
                if (staticOnly && !r.gameObject.isStatic)
                    continue;
                if (r.GetComponent<ProbeGIOBBVolume>() != null)
                    continue;
                if (r.GetComponent<ProbeGIInteriorVolume>() != null)
                    continue;

                result.Add(r.bounds);
            }

            return result.ToArray();
        }

        // =====================================================================
        // Debug drawing
        // =====================================================================

#if UNITY_EDITOR
        static readonly Color[] s_DefaultLevelColors =
        {
            new Color(0.2f, 0.4f, 1.0f), // level 0 — coarsest
            new Color(0.2f, 0.8f, 0.4f),
            new Color(1.0f, 0.8f, 0.1f),
            new Color(1.0f, 0.4f, 0.1f),
            new Color(1.0f, 0.1f, 0.3f), // level 4 — finest
        };

        public static void DrawOctreeGizmos(List<OctreeNode> roots)
        {
            if (roots == null) return;
            foreach (var root in roots)
                DrawNodeGizmos(root);
        }

        static void DrawNodeGizmos(OctreeNode node)
        {
            if (node.IsLeaf)
            {
                int ci = Mathf.Clamp(node.level, 0, s_DefaultLevelColors.Length - 1);
                Color c = s_DefaultLevelColors[ci];
                c.a = 0.25f + 0.15f * node.level;
                Gizmos.color = c;
                Gizmos.DrawWireCube(node.center, Vector3.one * node.Size);
                return;
            }

            foreach (var child in node.children)
                DrawNodeGizmos(child);
        }

        public static void DrawProbeGizmos(List<Vector3> positions, List<int> levels, float radius = 0.12f)
        {
            if (positions == null) return;
            for (int i = 0; i < positions.Count; i++)
            {
                int ci = (levels != null && i < levels.Count)
                    ? Mathf.Clamp(levels[i], 0, s_DefaultLevelColors.Length - 1)
                    : 0;
                Gizmos.color = s_DefaultLevelColors[ci];
                Gizmos.DrawSphere(positions[i], radius);
            }
        }
#endif
    }
}
