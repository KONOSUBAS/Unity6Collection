using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;

namespace ProbeGI.Editor
{
    /// <summary>
    /// Editor-only baker: renders 6-face cubemaps from each probe,
    /// performs interior stencil detection, reprojects to octahedral via compute,
    /// detects embedded probes via G-Buffer backface normals,
    /// and serializes the result as **two BC7-compressed Texture2D atlases**:
    ///
    ///   AtlasA (sRGB): R/G/B = Albedo, A = TransInterior
    ///   AtlasB (Linear): R/G = OctNormal, B = Distance, A = SkyVisibility
    ///
    /// 不再生成 .bytes 文件。运行时直接绑定 atlas，硬件解压采样。
    /// </summary>
    public static class ProbeGIBaker
    {
        const int CubeFaceResolution = 64;
        const float DefaultMaxProbeDistance = 50f;
        const float NearPlane = 0.1f;
        const float FarPlane = 200f;
        const float EmbeddedBackfaceThreshold = 0.65f;

        // URP 在同步循环中不会释放 Render Graph 资源池，每隔 N 个 probe
        // 主动 flush GPU 并触发 GC，避免 VRAM/RAM 累积导致渐慢与崩溃。
        const int CleanupIntervalProbes = 16;

        [MenuItem("ProbeGI/Bake Probe Data")]
        static void BakeFromMenu()
        {
            var system = ProbeGISystem.Instance;
            if (system == null)
            {
                Debug.LogError("ProbeGIBaker: No ProbeGISystem found in scene.");
                return;
            }

            var bakingSet = GetBakingSetFromSystem(system);
            if (bakingSet == null)
            {
                Debug.LogError("ProbeGIBaker: No ProbeGIBakingSet assigned to ProbeGISystem.");
                return;
            }

            if (bakingSet.Probes.Count == 0)
            {
                Debug.LogError("ProbeGIBaker: BakingSet contains no probes.");
                return;
            }

            Bake(bakingSet);
        }

        static ProbeGIBakingSet GetBakingSetFromSystem(ProbeGISystem system)
        {
            var field = typeof(ProbeGISystem).GetField("m_BakingSet",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return field?.GetValue(system) as ProbeGIBakingSet;
        }

        public static void Bake(ProbeGIBakingSet bakingSet, float maxProbeDistance = DefaultMaxProbeDistance)
        {
            var probes = bakingSet.Probes;
            int probeCount = probes.Count;

            Debug.Log($"ProbeGIBaker: Baking {probeCount} probes...");

            // --- Load shaders ---
            var captureShader = Shader.Find("Hidden/ProbeGI/CaptureGBuffer");
            var stencilShader = Shader.Find("Hidden/ProbeGI/InteriorStencil");
            var bakeUtilsShader = Shader.Find("Hidden/ProbeGI/BakeUtils");
            var cubeToOctCS = AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/Shader/ProbeGI/ProbeGICubeToOct.compute");

            if (captureShader == null || cubeToOctCS == null)
            {
                Debug.LogError("ProbeGIBaker: Missing required shaders.");
                return;
            }

            var stencilMat = stencilShader != null ? new Material(stencilShader) : null;
            var bakeUtilsMat = bakeUtilsShader != null ? new Material(bakeUtilsShader) : null;

            // --- Find interior volumes ---
            var interiorVolumes = Object.FindObjectsByType<ProbeGIInteriorVolume>(FindObjectsSortMode.None);
            bool hasInteriorVolumes = stencilMat != null && bakeUtilsMat != null && interiorVolumes.Length > 0;

            if (interiorVolumes.Length > 0 && !hasInteriorVolumes)
                Debug.LogWarning("ProbeGIBaker: Interior volumes found but stencil/utils shaders missing.");

            if (hasInteriorVolumes)
                Debug.Log($"ProbeGIBaker: Found {interiorVolumes.Length} interior volume(s).");

            // --- Cubemap face GPU resources ---
            var albedoArray = CreateFaceArray(GraphicsFormat.R8G8B8A8_SRGB, "BakeAlbedoArray");
            var normalArray = CreateFaceArray(GraphicsFormat.R8G8B8A8_UNorm, "BakeNormalArray");
            var depthArray = CreateFaceArray(GraphicsFormat.R32_SFloat, "BakeDepthArray");
            var interiorArray = CreateFaceArray(GraphicsFormat.R8_UNorm, "BakeInteriorArray");

            var albedoFaceRT = RenderTexture.GetTemporary(CubeFaceResolution, CubeFaceResolution,
                24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var normalFaceRT = RenderTexture.GetTemporary(CubeFaceResolution, CubeFaceResolution,
                24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var depthColorRT = RenderTexture.GetTemporary(CubeFaceResolution, CubeFaceResolution,
                24, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
            var interiorFaceRT = RenderTexture.GetTemporary(CubeFaceResolution, CubeFaceResolution,
                0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);

            // --- Atlas RT resources（compute 直接写入这两张持久化产物）---
            ComputeAtlasLayout(probeCount, out int atlasWidth, out int atlasHeight, out int tilesPerRow);

            var atlasART = new RenderTexture(atlasWidth, atlasHeight, 0, GraphicsFormat.R8G8B8A8_SRGB)
            {
                name = "ProbeGI_AtlasA_BakeRT",
                enableRandomWrite = true,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            atlasART.Create();

            var atlasBRT = new RenderTexture(atlasWidth, atlasHeight, 0, GraphicsFormat.R8G8B8A8_UNorm)
            {
                name = "ProbeGI_AtlasB_BakeRT",
                enableRandomWrite = true,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            atlasBRT.Create();

            // 清零 atlas（未被任何探针写入的 padding 像素保持为 0）
            ClearRenderTexture(atlasART, Color.clear);
            ClearRenderTexture(atlasBRT, Color.clear);

            // Readback texture for embedded detection
            var normalReadback = new Texture2D(CubeFaceResolution, CubeFaceResolution,
                TextureFormat.RGBA32, false, true);

            GameObject camGO = new GameObject("ProbeGI_BakeCamera");
            Camera cam = camGO.AddComponent<Camera>();
            SetupBakeCamera(cam);

            var embeddedIndices = new HashSet<int>();

            try
            {
                EditorUtility.DisplayProgressBar("ProbeGI Bake", "Rendering probes...", 0);

                for (int p = 0; p < probeCount; p++)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("ProbeGI Bake",
                        $"Probe {p + 1}/{probeCount}", (float)p / probeCount))
                    {
                        Debug.LogWarning("ProbeGIBaker: Cancelled.");
                        return;
                    }

                    cam.transform.position = probes[p].position;

                    float backfaceRatio = RenderProbeAllFaces(cam, captureShader,
                        stencilMat, bakeUtilsMat,
                        interiorVolumes, hasInteriorVolumes,
                        albedoFaceRT, normalFaceRT, depthColorRT, interiorFaceRT,
                        albedoArray, normalArray, depthArray, interiorArray,
                        normalReadback);

                    if (backfaceRatio > EmbeddedBackfaceThreshold)
                        embeddedIndices.Add(p);

                    DispatchCubeToOct(cubeToOctCS, p, tilesPerRow,
                        albedoArray, normalArray, depthArray, interiorArray,
                        atlasART, atlasBRT, maxProbeDistance, hasInteriorVolumes);

                    if ((p + 1) % CleanupIntervalProbes == 0 && p + 1 < probeCount)
                    {
                        GL.Flush();
                        Resources.UnloadUnusedAssets();
                        System.GC.Collect();
                    }
                }

                Debug.Log($"ProbeGIBaker: {embeddedIndices.Count}/{probeCount} probes detected as embedded.");

                // --- Update validMask for embedded probes ---
                var updatedProbes = new List<ProbeGIDesc>(probeCount);
                for (int i = 0; i < probeCount; i++)
                {
                    var desc = probes[i];
                    if (embeddedIndices.Contains(i))
                        desc.validMask = 0;
                    updatedProbes.Add(desc);
                }

                EditorUtility.DisplayProgressBar("ProbeGI Bake", "Building neighbor data...", 0.92f);
                var neighborInfos = BuildNeighborInfo(updatedProbes, embeddedIndices);

                // --- Save atlases as BC7 PNG assets ---
                EditorUtility.DisplayProgressBar("ProbeGI Bake", "Saving atlas A (sRGB BC7)...", 0.95f);
                string assetDir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(bakingSet));
                if (string.IsNullOrEmpty(assetDir)) assetDir = "Assets/Scripts/ProbeGI";

                string atlasAPath = Path.Combine(assetDir, bakingSet.name + "_AtlasA.png").Replace('\\', '/');
                string atlasBPath = Path.Combine(assetDir, bakingSet.name + "_AtlasB.png").Replace('\\', '/');

                SaveAtlasPNG(atlasART, atlasAPath, isSRGB: true);

                EditorUtility.DisplayProgressBar("ProbeGI Bake", "Saving atlas B (Linear BC7)...", 0.97f);
                SaveAtlasPNG(atlasBRT, atlasBPath, isSRGB: false);

                AssetDatabase.Refresh();

                EditorUtility.DisplayProgressBar("ProbeGI Bake", "Configuring importers...", 0.98f);
                ConfigureAtlasImporter(atlasAPath, isSRGB: true);
                ConfigureAtlasImporter(atlasBPath, isSRGB: false);

                AssetDatabase.ImportAsset(atlasAPath, ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(atlasBPath, ImportAssetOptions.ForceUpdate);

                var atlasAAsset = AssetDatabase.LoadAssetAtPath<Texture2D>(atlasAPath);
                var atlasBAsset = AssetDatabase.LoadAssetAtPath<Texture2D>(atlasBPath);

                bakingSet.SetBakeResults(bakingSet.SceneBounds,
                    new List<ProbeGICellDesc>(bakingSet.Cells),
                    new List<ProbeGIBrickDesc>(bakingSet.Bricks),
                    updatedProbes,
                    atlasAAsset, atlasBAsset,
                    atlasWidth, atlasHeight, tilesPerRow);

                bakingSet.SetPlacementResults(bakingSet.SceneBounds,
                    new List<ProbeGICellDesc>(bakingSet.Cells),
                    new List<ProbeGIBrickDesc>(bakingSet.Bricks),
                    updatedProbes,
                    neighborInfos);

                AssetDatabase.SaveAssets();
                Debug.Log($"ProbeGIBaker: Done. {probeCount} probes ({embeddedIndices.Count} embedded) " +
                          $"→ {atlasAPath}, {atlasBPath} ({atlasWidth}x{atlasHeight} BC7)");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Object.DestroyImmediate(camGO);
                Object.DestroyImmediate(normalReadback);

                atlasART.Release();
                Object.DestroyImmediate(atlasART);
                atlasBRT.Release();
                Object.DestroyImmediate(atlasBRT);

                RenderTexture.ReleaseTemporary(albedoFaceRT);
                RenderTexture.ReleaseTemporary(normalFaceRT);
                RenderTexture.ReleaseTemporary(depthColorRT);
                RenderTexture.ReleaseTemporary(interiorFaceRT);
                Object.DestroyImmediate(albedoArray);
                Object.DestroyImmediate(normalArray);
                Object.DestroyImmediate(depthArray);
                Object.DestroyImmediate(interiorArray);
                if (stencilMat != null) Object.DestroyImmediate(stencilMat);
                if (bakeUtilsMat != null) Object.DestroyImmediate(bakeUtilsMat);
            }
        }

        // =====================================================================
        // Atlas layout / save / importer
        // =====================================================================

        static void ComputeAtlasLayout(int probeCount, out int atlasWidth, out int atlasHeight, out int tilesPerRow)
        {
            int octRes = ProbeGIConstants.OctahedralResolution;
            int maxTilesPerRow = 4096 / octRes;

            tilesPerRow = Mathf.CeilToInt(Mathf.Sqrt(probeCount));
            tilesPerRow = Mathf.Clamp(tilesPerRow, 1, maxTilesPerRow);
            int rowCount = Mathf.CeilToInt((float)probeCount / tilesPerRow);

            atlasWidth = tilesPerRow * octRes;
            atlasHeight = rowCount * octRes;
        }

        static void ClearRenderTexture(RenderTexture rt, Color clearColor)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, clearColor);
            RenderTexture.active = prev;
        }

        /// <summary>
        /// Reads the RT into a Texture2D and writes a PNG. The PNG is the source
        /// of truth on disk; subsequent BC7 compression is applied by Unity's
        /// TextureImporter (see ConfigureAtlasImporter).
        /// </summary>
        static void SaveAtlasPNG(RenderTexture rt, string path, bool isSRGB)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;

            // For sRGB RT we read sRGB-encoded values back into a sRGB Texture2D
            // (RGBA32 stores 8 bit/channel, sRGB flag tracked by importer for the PNG).
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, !isSRGB);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            tex.Apply(false, false);

            RenderTexture.active = prev;

            byte[] pngBytes = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, pngBytes);
        }

        /// <summary>
        /// Configures the TextureImporter for a baked atlas:
        /// Point filter, no mipmaps, clamp wrap, sRGB flag, BC7 compression on
        /// Standalone/iOS/Android overrides + default platform.
        /// </summary>
        static void ConfigureAtlasImporter(string assetPath, bool isSRGB)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError($"ProbeGIBaker: Failed to get TextureImporter for {assetPath}");
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = isSRGB;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;

            // 注意：Default 平台不允许指定具体硬件格式 (BC7 是 Windows/桌面专用)，
            // 只能用通用 CompressedHQ；BC7 必须挂在具体平台 override 上。
            var defaultSettings = importer.GetDefaultPlatformTextureSettings();
            defaultSettings.overridden = false;
            defaultSettings.textureCompression = TextureImporterCompression.CompressedHQ;
            defaultSettings.compressionQuality = (int)TextureCompressionQuality.Best;
            importer.SetPlatformTextureSettings(defaultSettings);

            // 桌面平台强指定 BC7
            ApplyBC7Override(importer, "Standalone");
            // 如果项目还需要其他 BC 平台（WebGL / iOS Apple Silicon），也在这里加：
            // ApplyBC7Override(importer, "WebGL");

            importer.SaveAndReimport();
        }

        static void ApplyBC7Override(TextureImporter importer, string platformName)
        {
            var settings = importer.GetPlatformTextureSettings(platformName);
            settings.overridden = true;
            settings.format = TextureImporterFormat.BC7;
            settings.textureCompression = TextureImporterCompression.CompressedHQ;
            settings.compressionQuality = (int)TextureCompressionQuality.Best;
            importer.SetPlatformTextureSettings(settings);
        }

        // =====================================================================
        // Camera setup
        // =====================================================================

        static void SetupBakeCamera(Camera cam)
        {
            cam.enabled = false;
            cam.fieldOfView = 90f;
            cam.aspect = 1f;
            cam.nearClipPlane = NearPlane;
            cam.farClipPlane = FarPlane;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.clear;
            cam.renderingPath = RenderingPath.Forward;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            cam.allowDynamicResolution = false;
            cam.useOcclusionCulling = false;

            var urpData = cam.GetUniversalAdditionalCameraData();
            if (urpData != null)
            {
                urpData.renderPostProcessing = false;
                urpData.antialiasing = AntialiasingMode.None;
                urpData.requiresColorOption = CameraOverrideOption.Off;
                urpData.requiresDepthOption = CameraOverrideOption.Off;
                urpData.renderShadows = false;
                urpData.stopNaN = false;
                urpData.dithering = false;
                urpData.allowXRRendering = false;
            }
        }

        static readonly Quaternion[] s_FaceRotations =
        {
            Quaternion.LookRotation(Vector3.right,   Vector3.up),      // +X
            Quaternion.LookRotation(Vector3.left,    Vector3.up),      // -X
            Quaternion.LookRotation(Vector3.up,      Vector3.back),    // +Y
            Quaternion.LookRotation(Vector3.down,    Vector3.forward), // -Y
            Quaternion.LookRotation(Vector3.forward, Vector3.up),      // +Z
            Quaternion.LookRotation(Vector3.back,    Vector3.up),      // -Z
        };

        // =====================================================================
        // Per-probe: render 6 faces + embedded detection via G-Buffer normals
        // =====================================================================

        static float RenderProbeAllFaces(Camera cam, Shader captureShader,
            Material stencilMat, Material bakeUtilsMat,
            ProbeGIInteriorVolume[] interiorVolumes, bool hasInteriorVolumes,
            RenderTexture albedoFaceRT, RenderTexture normalFaceRT,
            RenderTexture depthColorRT, RenderTexture interiorFaceRT,
            RenderTexture albedoArray, RenderTexture normalArray,
            RenderTexture depthArray, RenderTexture interiorArray,
            Texture2D normalReadback)
        {
            int totalBackface = 0;
            int totalRendered = 0;

            for (int face = 0; face < 6; face++)
            {
                cam.transform.rotation = s_FaceRotations[face];

                cam.targetTexture = albedoFaceRT;
                cam.RenderWithShader(captureShader, "RenderType");

                Shader.EnableKeyword("_PROBE_CAPTURE_NORMAL");
                cam.targetTexture = normalFaceRT;
                cam.RenderWithShader(captureShader, "RenderType");
                Shader.DisableKeyword("_PROBE_CAPTURE_NORMAL");

                AccumulateBackfaceCount(normalFaceRT, normalReadback,
                    s_FaceRotations[face], ref totalBackface, ref totalRendered);

                Shader.EnableKeyword("_PROBE_CAPTURE_DEPTH");
                cam.targetTexture = depthColorRT;
                cam.RenderWithShader(captureShader, "RenderType");
                Shader.DisableKeyword("_PROBE_CAPTURE_DEPTH");

                Graphics.CopyTexture(depthColorRT, 0, 0, depthArray, face, 0);

                if (hasInteriorVolumes)
                {
                    var cmd = new CommandBuffer { name = "ProbeGI Interior Stencil" };

                    cmd.SetRenderTarget(albedoFaceRT.colorBuffer, albedoFaceRT.depthBuffer);
                    cmd.ClearRenderTarget(RTClearFlags.Stencil, Color.clear, 1f, 0);
                    cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix);

                    foreach (var vol in interiorVolumes)
                    {
                        var mesh = vol.VolumeMesh;
                        if (mesh == null) continue;
                        var mtx = vol.VolumeTransform;

                        for (int sub = 0; sub < mesh.subMeshCount; sub++)
                        {
                            cmd.DrawMesh(mesh, mtx, stencilMat, sub, 0);
                            cmd.DrawMesh(mesh, mtx, stencilMat, sub, 1);
                        }
                    }

                    cmd.SetRenderTarget(interiorFaceRT.colorBuffer, albedoFaceRT.depthBuffer);
                    cmd.ClearRenderTarget(RTClearFlags.Color, Color.clear, 1f, 0);
                    cmd.DrawProcedural(Matrix4x4.identity, bakeUtilsMat, 1,
                        MeshTopology.Triangles, 3);

                    Graphics.ExecuteCommandBuffer(cmd);
                    cmd.Release();
                }
                else
                {
                    var cmd = new CommandBuffer { name = "ProbeGI Clear Interior" };
                    cmd.SetRenderTarget(interiorFaceRT);
                    cmd.ClearRenderTarget(true, true, Color.clear);
                    Graphics.ExecuteCommandBuffer(cmd);
                    cmd.Release();
                }

                Graphics.CopyTexture(albedoFaceRT, 0, 0, albedoArray, face, 0);
                Graphics.CopyTexture(normalFaceRT, 0, 0, normalArray, face, 0);
                Graphics.CopyTexture(interiorFaceRT, 0, 0, interiorArray, face, 0);
            }

            return totalRendered > 0 ? (float)totalBackface / totalRendered : 0f;
        }

        // =====================================================================
        // Embedded detection: G-Buffer backface normal analysis
        // =====================================================================

        static void AccumulateBackfaceCount(RenderTexture normalFaceRT,
            Texture2D readback, Quaternion faceRotation,
            ref int totalBackface, ref int totalRendered)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = normalFaceRT;
            readback.ReadPixels(new Rect(0, 0, CubeFaceResolution, CubeFaceResolution), 0, 0);
            readback.Apply();
            RenderTexture.active = prev;

            var rawPixels = readback.GetRawTextureData<Color32>();
            int res = CubeFaceResolution;

            for (int py = 0; py < res; py++)
            for (int px = 0; px < res; px++)
            {
                Color32 c = rawPixels[py * res + px];

                if (c.r == 0 && c.g == 0 && c.b == 0 && c.a == 0)
                    continue;

                totalRendered++;

                float octX = c.r / 255f * 2f - 1f;
                float octY = c.g / 255f * 2f - 1f;
                Vector3 normalWS = UnpackOctNormal(octX, octY);

                float u = (px + 0.5f) / res;
                float v = (py + 0.5f) / res;
                Vector3 camDir = new Vector3(2f * u - 1f, -(2f * v - 1f), 1f).normalized;
                Vector3 worldDir = faceRotation * camDir;

                if (Vector3.Dot(worldDir, normalWS) > 0f)
                    totalBackface++;
            }
        }

        static Vector3 UnpackOctNormal(float x, float y)
        {
            float z = 1f - Mathf.Abs(x) - Mathf.Abs(y);
            if (z < 0f)
            {
                float tx = x;
                x = (1f - Mathf.Abs(y)) * Mathf.Sign(tx);
                y = (1f - Mathf.Abs(tx)) * Mathf.Sign(y);
            }
            return new Vector3(x, y, z).normalized;
        }

        // =====================================================================
        // Neighbor info for embedded probes (runtime blending)
        // =====================================================================

        static List<ProbeGINeighborInfo> BuildNeighborInfo(
            List<ProbeGIDesc> probes, HashSet<int> embeddedIndices)
        {
            var result = new List<ProbeGINeighborInfo>();
            if (embeddedIndices.Count == 0)
                return result;

            var posIndex = new Dictionary<long, int>();
            for (int i = 0; i < probes.Count; i++)
                posIndex[QuantizePosition(probes[i].position)] = i;

            Vector3[] directions =
            {
                Vector3.right, Vector3.left,
                Vector3.up, Vector3.down,
                Vector3.forward, Vector3.back
            };

            float[] stepSizes = { 2f, 4f, 8f, 16f };

            foreach (int embIdx in embeddedIndices)
            {
                var info = ProbeGINeighborInfo.Invalid(embIdx);
                Vector3 pos = probes[embIdx].position;

                for (int d = 0; d < 6; d++)
                {
                    int neighborIdx = -1;
                    foreach (float step in stepSizes)
                    {
                        long key = QuantizePosition(pos + directions[d] * step);
                        if (posIndex.TryGetValue(key, out int idx) && !embeddedIndices.Contains(idx))
                        {
                            neighborIdx = idx;
                            break;
                        }
                    }

                    switch (d)
                    {
                        case 0: info.n0 = neighborIdx; break;
                        case 1: info.n1 = neighborIdx; break;
                        case 2: info.n2 = neighborIdx; break;
                        case 3: info.n3 = neighborIdx; break;
                        case 4: info.n4 = neighborIdx; break;
                        case 5: info.n5 = neighborIdx; break;
                    }
                }

                result.Add(info);
            }

            return result;
        }

        static long QuantizePosition(Vector3 p)
        {
            const float scale = 100f;
            long x = (long)Mathf.RoundToInt(p.x * scale);
            long y = (long)Mathf.RoundToInt(p.y * scale);
            long z = (long)Mathf.RoundToInt(p.z * scale);
            return ((x & 0x1FFFFF) << 42) | ((y & 0x1FFFFF) << 21) | (z & 0x1FFFFF);
        }

        // =====================================================================
        // GPU resources
        // =====================================================================

        static RenderTexture CreateFaceArray(GraphicsFormat format, string name)
        {
            var desc = new RenderTextureDescriptor(CubeFaceResolution, CubeFaceResolution)
            {
                graphicsFormat = format,
                dimension = TextureDimension.Tex2DArray,
                volumeDepth = 6,
                msaaSamples = 1,
                depthBufferBits = 0,
                enableRandomWrite = false
            };
            var rt = new RenderTexture(desc) { name = name, filterMode = FilterMode.Point };
            rt.Create();
            return rt;
        }

        // =====================================================================
        // Compute dispatch — 直接写两张 atlas RT
        // =====================================================================

        static void DispatchCubeToOct(ComputeShader cs, int probeIndex, int tilesPerRow,
            RenderTexture albedoArray, RenderTexture normalArray,
            RenderTexture depthArray, RenderTexture interiorArray,
            RenderTexture atlasART, RenderTexture atlasBRT,
            float maxProbeDistance, bool hasInteriorVolumes)
        {
            int kernel = cs.FindKernel("CSCubeToOct");

            cs.SetTexture(kernel, "_CubeFacesAlbedo", albedoArray);
            cs.SetTexture(kernel, "_CubeFacesNormal", normalArray);
            cs.SetTexture(kernel, "_CubeFacesDepth", depthArray);
            cs.SetTexture(kernel, "_CubeFacesInterior", interiorArray);
            cs.SetTexture(kernel, "_OctAtlasA", atlasART);
            cs.SetTexture(kernel, "_OctAtlasB", atlasBRT);

            cs.SetInt("_CubeFaceResolution", CubeFaceResolution);
            cs.SetFloat("_MaxProbeDistance", maxProbeDistance);
            cs.SetFloat("_NearPlane", NearPlane);
            cs.SetFloat("_FarPlane", FarPlane);
            cs.SetInt("_ProbeIndexOffset", probeIndex);
            cs.SetInt("_AtlasTilesPerRow", tilesPerRow);
            cs.SetInt("_HasInteriorVolumes", hasInteriorVolumes ? 1 : 0);

            cs.Dispatch(kernel, 1, 1, 1);
        }
    }
}
