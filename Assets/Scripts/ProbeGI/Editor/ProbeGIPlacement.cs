using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace ProbeGI.Editor
{
    /// <summary>
    /// Editor pipeline: 全局 base grid + OBB 加密 → segment-aware probe placement → BakingSet.
    ///
    /// Pipeline (3 phases):
    ///   Phase 1. 按 GISystem.GlobalProbeSpacing 在 GISystem.ComputeGlobalProbeBounds() 内
    ///            生成全局 base grid 角点 → 全部归入 GLOBAL 段 (level=0, oct=8×8)
    ///   Phase 2. 对每个 ProbeGIOBBVolume 执行原有 octree 细分；新增的、不在 global grid 上
    ///            的角点归入 LOCAL 段 (level≥1, oct=16×16)
    ///   Phase 3. 探针按 [global..., local...] 顺序输出，记录 segmentSplit 给 GPU 寻址用
    ///
    /// 方案 B 约定（用户确认）：OBB BaseNode 的 8 个角点本身就在 global grid 上，
    /// 它们继续保留为 GLOBAL 段（与 OBB 之外的全局探针无缝过渡），
    /// 只有 OBB 内部 level&gt;0 的细分角点才进入 LOCAL 段。
    ///
    /// Cell/Brick 组织在两段内分别进行，避免跨段 brick。
    ///
    /// Embedded probe detection 仍然由 ProbeGIBaker 在烘焙时通过 G-Buffer backface 分析完成。
    /// </summary>
    public static class ProbeGIPlacement
    {
        // 用于 "坐标是否落在 global spacing 网格上" 的容差（米）
        const float GlobalGridSnapEpsilon = 0.01f;

        [MenuItem("ProbeGI/Generate Probe Placement")]
        static void GenerateFromMenu()
        {
            var system = ProbeGISystem.Instance;
            if (system == null)
            {
                Debug.LogError("ProbeGIPlacement: No ProbeGISystem found in scene.");
                return;
            }

            var bakingSet = GetBakingSet(system);
            if (bakingSet == null)
            {
                Debug.LogError("ProbeGIPlacement: No ProbeGIBakingSet assigned to ProbeGISystem.");
                return;
            }

            var volumes = Object.FindObjectsByType<ProbeGIOBBVolume>(FindObjectsSortMode.None);
            // 不再要求 OBB 必须存在 — 没有 OBB 也能跑（纯全局探针场景）
            GeneratePlacement(system, bakingSet, volumes);
        }

        static ProbeGIBakingSet GetBakingSet(ProbeGISystem system)
        {
            var field = typeof(ProbeGISystem).GetField("m_BakingSet",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return field?.GetValue(system) as ProbeGIBakingSet;
        }

        /// <summary>
        /// Main entry point: generates probe placement from global grid + OBB volumes
        /// and writes to BakingSet. All probes start as valid (validMask=1).
        /// Embedded detection happens later during ProbeGIBaker.Bake.
        /// </summary>
        public static void GeneratePlacement(
            ProbeGISystem system,
            ProbeGIBakingSet bakingSet,
            ProbeGIOBBVolume[] volumes)
        {
            EditorUtility.DisplayProgressBar("ProbeGI Placement", "Computing global bounds...", 0f);

            float spacing = system.GlobalProbeSpacing;
            if (spacing <= 0)
            {
                Debug.LogError("ProbeGIPlacement: GISystem.GlobalProbeSpacing must be > 0.");
                EditorUtility.ClearProgressBar();
                return;
            }

            // ---------------------------------------------------------------
            // Phase 1: Global base grid
            // ---------------------------------------------------------------
            Bounds globalBounds = system.ComputeGlobalProbeBounds();
            EditorUtility.DisplayProgressBar("ProbeGI Placement", "Building global base grid...", 0.05f);

            var globalProbeKeys = new HashSet<long>();
            var globalProbePositions = new List<Vector3>();
            BuildGlobalBaseGrid(globalBounds, spacing, globalProbeKeys, globalProbePositions);

            Debug.Log($"ProbeGIPlacement: Phase 1 — Global grid bounds={globalBounds.size} " +
                      $"(spacing={spacing}m) → {globalProbePositions.Count} global probes (8×8).");

            // ---------------------------------------------------------------
            // Phase 2: OBB-driven adaptive subdivision
            // ---------------------------------------------------------------
            var localProbeKeys = new HashSet<long>();
            var localProbePositions = new List<Vector3>();
            var localProbeLevels = new List<int>();

            if (volumes != null && volumes.Length > 0)
            {
                EditorUtility.DisplayProgressBar("ProbeGI Placement",
                    "Collecting geometry for OBB subdivision...", 0.1f);

                LayerMask combinedMask = 0;
                bool anyNonStatic = false;
                foreach (var v in volumes)
                {
                    combinedMask |= v.GeometryLayers;
                    if (!v.StaticOnly) anyNonStatic = true;
                }
                var geoBounds = ProbeGIOctreeBuilder.CollectGeometryBounds(
                    combinedMask, !anyNonStatic);

                Debug.Log($"ProbeGIPlacement: Phase 2 — {geoBounds.Length} geometry bounds collected, " +
                          $"{volumes.Length} OBB volume(s), staticOnly={!anyNonStatic}.");

                for (int v = 0; v < volumes.Length; v++)
                {
                    EditorUtility.DisplayProgressBar("ProbeGI Placement",
                        $"OBB {v + 1}/{volumes.Length}...",
                        0.15f + (float)v / volumes.Length * 0.7f);

                    // 容差：BaseNodeSize 必须等于 spacing 才能保证 BaseNode 角点对齐
                    if (!Mathf.Approximately(volumes[v].BaseNodeSize, spacing))
                    {
                        Debug.LogWarning(
                            $"[ProbeGIPlacement] OBB '{volumes[v].name}' BaseNodeSize " +
                            $"({volumes[v].BaseNodeSize}) != GISystem.GlobalProbeSpacing ({spacing})。" +
                            $"BaseNode 角点不会落在 global grid 上 — 这些角点会被错误地划入 LOCAL 段，" +
                            $"导致与全局段重叠。强烈建议二者相等。");
                    }

                    var volumeAABB = ComputeVolumeWorldAABB(volumes[v]);
                    volumeAABB.Expand(volumes[v].GeometryInflation * 2f);
                    var filteredBounds = FilterBoundsToRegion(geoBounds, volumeAABB);

                    var result = ProbeGIOctreeBuilder.Generate(volumes[v], filteredBounds);

                    int newGlobal = 0, newLocal = 0;
                    for (int i = 0; i < result.probePositionsWorld.Count; i++)
                    {
                        Vector3 pos = result.probePositionsWorld[i];
                        int level = result.probeLevels[i];

                        if (IsOnGlobalGrid(pos, spacing))
                        {
                            // 落在 global grid 上 → 归入全局段（与 Phase 1 自然对齐）
                            long key = QuantizePosition(pos);
                            if (globalProbeKeys.Add(key))
                            {
                                globalProbePositions.Add(pos);
                                newGlobal++;
                            }
                        }
                        else
                        {
                            // OBB 细分点（不在 global grid 上）→ 归入 OBB 段
                            long key = QuantizePosition(pos);
                            if (localProbeKeys.Add(key))
                            {
                                localProbePositions.Add(pos);
                                localProbeLevels.Add(Mathf.Max(level, 1));
                                newLocal++;
                            }
                        }
                    }

                    Debug.Log($"ProbeGIPlacement: Volume[{v}] '{volumes[v].name}' — " +
                              $"filteredGeo={filteredBounds.Length}, roots={result.rootNodes.Count}, " +
                              $"newGlobal+={newGlobal}, newLocal+={newLocal}, " +
                              $"maxSubdivLevels={volumes[v].MaxSubdivisionLevels}");
                }
            }

            int globalCount = globalProbePositions.Count;
            int localCount = localProbePositions.Count;
            Debug.Log($"ProbeGIPlacement: Total {globalCount + localCount} probes " +
                      $"= {globalCount} global (8×8) + {localCount} local (16×16).");

            // ---------------------------------------------------------------
            // Phase 3: Build descriptors with strict segment ordering
            //          [0..globalCount) = global, [globalCount..total) = local
            // ---------------------------------------------------------------
            EditorUtility.DisplayProgressBar("ProbeGI Placement",
                "Organizing cells and bricks...", 0.9f);

            OrganizeSegmentedCellsAndBricks(
                globalProbePositions, localProbePositions, localProbeLevels,
                globalBounds,
                out var allProbes, out var cells, out var bricks,
                out var sceneBounds, out int segmentSplit);

            // Write to BakingSet (no neighbor info yet — filled during bake)
            EditorUtility.DisplayProgressBar("ProbeGI Placement", "Saving...", 0.97f);

            bakingSet.SetPlacementResults(sceneBounds, cells, bricks, allProbes,
                new List<ProbeGINeighborInfo>(), segmentSplit);
            AssetDatabase.SaveAssets();

            EditorUtility.ClearProgressBar();
            Debug.Log($"ProbeGIPlacement: Done. {allProbes.Count} probes " +
                      $"(split={segmentSplit}), {cells.Count} cells, {bricks.Count} bricks. " +
                      $"Run 'ProbeGI/Bake Probe Data' to bake atlases.");
        }

        // =====================================================================
        // Phase 1: Global base grid
        // =====================================================================

        /// <summary>
        /// 在 bounds 内按 spacing 网格生成所有角点。
        /// 角点位置 = SnapDown(min, spacing) + (i, j, k) * spacing，i/j/k 取到 SnapUp(max).
        /// </summary>
        static void BuildGlobalBaseGrid(Bounds bounds, float spacing,
            HashSet<long> outKeys, List<Vector3> outPositions)
        {
            Vector3 gridMin = SnapDown(bounds.min, spacing);
            Vector3 gridMax = SnapUp(bounds.max, spacing);

            int nx = Mathf.Max(1, Mathf.RoundToInt((gridMax.x - gridMin.x) / spacing));
            int ny = Mathf.Max(1, Mathf.RoundToInt((gridMax.y - gridMin.y) / spacing));
            int nz = Mathf.Max(1, Mathf.RoundToInt((gridMax.z - gridMin.z) / spacing));

            // 角点是 (nx+1) × (ny+1) × (nz+1) 个
            for (int x = 0; x <= nx; x++)
            for (int y = 0; y <= ny; y++)
            for (int z = 0; z <= nz; z++)
            {
                Vector3 p = gridMin + new Vector3(x * spacing, y * spacing, z * spacing);
                long key = QuantizePosition(p);
                if (outKeys.Add(key))
                    outPositions.Add(p);
            }
        }

        /// <summary>
        /// 判定一个世界坐标是否落在 global spacing 网格上。
        /// 与 SnapDown/SnapUp 使用同一个 origin（世界 0，0，0），保证 OBB 角点能匹配。
        /// </summary>
        static bool IsOnGlobalGrid(Vector3 pos, float spacing)
        {
            float invS = 1f / spacing;
            float qx = Mathf.Round(pos.x * invS) * spacing;
            float qy = Mathf.Round(pos.y * invS) * spacing;
            float qz = Mathf.Round(pos.z * invS) * spacing;
            return Mathf.Abs(pos.x - qx) < GlobalGridSnapEpsilon
                && Mathf.Abs(pos.y - qy) < GlobalGridSnapEpsilon
                && Mathf.Abs(pos.z - qz) < GlobalGridSnapEpsilon;
        }

        // =====================================================================
        // Phase 3: Cell / Brick organization with segment awareness
        // =====================================================================

        static void OrganizeSegmentedCellsAndBricks(
            List<Vector3> globalPositions,
            List<Vector3> localPositions,
            List<int> localLevels,
            Bounds preliminaryBounds,
            out List<ProbeGIDesc> allProbes,
            out List<ProbeGICellDesc> cells,
            out List<ProbeGIBrickDesc> bricks,
            out Bounds sceneBounds,
            out int segmentSplit)
        {
            allProbes = new List<ProbeGIDesc>();
            cells = new List<ProbeGICellDesc>();
            bricks = new List<ProbeGIBrickDesc>();

            // 计算最终 sceneBounds（全局段一定包含所有探针，再纳入 local 段保险）
            if (globalPositions.Count == 0 && localPositions.Count == 0)
            {
                sceneBounds = new Bounds(Vector3.zero, Vector3.one);
                segmentSplit = 0;
                return;
            }

            sceneBounds = globalPositions.Count > 0
                ? new Bounds(globalPositions[0], Vector3.zero)
                : new Bounds(localPositions[0], Vector3.zero);
            foreach (var p in globalPositions) sceneBounds.Encapsulate(p);
            foreach (var p in localPositions)  sceneBounds.Encapsulate(p);
            sceneBounds.Expand(0.001f); // 防止退化体积

            // ---- Global segment ----
            int globalBrickSize = 16;     // 全局段 brick 用 spacing 量级
            BuildSegmentBricks(globalPositions, level: 0, validIndexOffset: allProbes.Count,
                brickWorldSize: globalBrickSize, allProbes, bricks);

            segmentSplit = allProbes.Count;

            // ---- Local segment ----
            int localBrickSize = 8;       // OBB 段 brick 更细粒度
            BuildSegmentBricks(localPositions, levels: localLevels,
                validIndexOffset: allProbes.Count,
                brickWorldSize: localBrickSize, allProbes, bricks);

            cells.Add(new ProbeGICellDesc
            {
                bounds = sceneBounds,
                cellIndex = 0,
                brickStartIndex = 0,
                brickCount = bricks.Count,
                totalProbeCount = allProbes.Count
            });
        }

        // 全局段：所有 probe level=0
        static void BuildSegmentBricks(List<Vector3> positions, int level, int validIndexOffset,
            int brickWorldSize, List<ProbeGIDesc> allProbes, List<ProbeGIBrickDesc> bricks)
        {
            if (positions.Count == 0) return;

            var brickMap = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < positions.Count; i++)
            {
                var p = positions[i];
                Vector3Int coord = new Vector3Int(
                    Mathf.FloorToInt(p.x / brickWorldSize),
                    Mathf.FloorToInt(p.y / brickWorldSize),
                    Mathf.FloorToInt(p.z / brickWorldSize));
                if (!brickMap.TryGetValue(coord, out var list))
                {
                    list = new List<int>();
                    brickMap[coord] = list;
                }
                list.Add(i);
            }

            foreach (var kvp in brickMap)
            {
                int brickProbeStart = allProbes.Count;
                foreach (int srcIdx in kvp.Value)
                {
                    allProbes.Add(new ProbeGIDesc
                    {
                        position = positions[srcIdx],
                        subdivisionLevel = level,
                        octAtlasOffset = allProbes.Count,
                        validMask = 1
                    });
                }
                bricks.Add(new ProbeGIBrickDesc
                {
                    position = kvp.Key,
                    subdivisionLevel = level,
                    probeStartIndex = brickProbeStart,
                    probeCount = kvp.Value.Count
                });
            }
        }

        // OBB 段：每个 probe 有自己的 level
        static void BuildSegmentBricks(List<Vector3> positions, List<int> levels, int validIndexOffset,
            int brickWorldSize, List<ProbeGIDesc> allProbes, List<ProbeGIBrickDesc> bricks)
        {
            if (positions.Count == 0) return;

            var brickMap = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < positions.Count; i++)
            {
                var p = positions[i];
                Vector3Int coord = new Vector3Int(
                    Mathf.FloorToInt(p.x / brickWorldSize),
                    Mathf.FloorToInt(p.y / brickWorldSize),
                    Mathf.FloorToInt(p.z / brickWorldSize));
                if (!brickMap.TryGetValue(coord, out var list))
                {
                    list = new List<int>();
                    brickMap[coord] = list;
                }
                list.Add(i);
            }

            foreach (var kvp in brickMap)
            {
                int brickProbeStart = allProbes.Count;
                int maxLevel = 1;
                foreach (int srcIdx in kvp.Value)
                {
                    int lvl = levels[srcIdx];
                    if (lvl > maxLevel) maxLevel = lvl;
                    allProbes.Add(new ProbeGIDesc
                    {
                        position = positions[srcIdx],
                        subdivisionLevel = lvl,
                        octAtlasOffset = allProbes.Count,
                        validMask = 1
                    });
                }
                bricks.Add(new ProbeGIBrickDesc
                {
                    position = kvp.Key,
                    subdivisionLevel = maxLevel,
                    probeStartIndex = brickProbeStart,
                    probeCount = kvp.Value.Count
                });
            }
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        static Bounds ComputeVolumeWorldAABB(ProbeGIOBBVolume volume)
        {
            Matrix4x4 ltw = volume.OBBToWorld;
            Vector3 half = Vector3.one * 0.5f;
            var bounds = new Bounds(ltw.MultiplyPoint3x4(Vector3.zero), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                float sx = ((i & 1) == 0) ? -half.x : half.x;
                float sy = ((i & 2) == 0) ? -half.y : half.y;
                float sz = ((i & 4) == 0) ? -half.z : half.z;
                bounds.Encapsulate(ltw.MultiplyPoint3x4(new Vector3(sx, sy, sz)));
            }
            return bounds;
        }

        static Bounds[] FilterBoundsToRegion(Bounds[] all, Bounds region)
        {
            var result = new List<Bounds>();
            foreach (var b in all)
            {
                if (region.Intersects(b))
                    result.Add(b);
            }
            return result.ToArray();
        }

        static Vector3 SnapDown(Vector3 v, float grid) => new Vector3(
            Mathf.Floor(v.x / grid) * grid,
            Mathf.Floor(v.y / grid) * grid,
            Mathf.Floor(v.z / grid) * grid);

        static Vector3 SnapUp(Vector3 v, float grid) => new Vector3(
            Mathf.Ceil(v.x / grid) * grid,
            Mathf.Ceil(v.y / grid) * grid,
            Mathf.Ceil(v.z / grid) * grid);

        static long QuantizePosition(Vector3 p)
        {
            const float scale = 100f; // 0.01m resolution
            long x = (long)Mathf.RoundToInt(p.x * scale);
            long y = (long)Mathf.RoundToInt(p.y * scale);
            long z = (long)Mathf.RoundToInt(p.z * scale);
            return ((x & 0x1FFFFF) << 42) | ((y & 0x1FFFFF) << 21) | (z & 0x1FFFFF);
        }
    }
}
