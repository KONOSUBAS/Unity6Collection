using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace ProbeGI
{
    /// <summary>
    /// Runtime manager: binds the two BC7 atlas textures referenced by a
    /// ProbeGIBakingSet, allocates transient Irradiance RT and per-probe SH buffer,
    /// then dispatches Relighting → SH conversion each frame.
    ///
    /// The BC7 atlases are persistent baked assets — no byte[] copy or texture
    /// upload happens at load time; the GPU samples them directly via hardware
    /// block decompression.
    /// </summary>
    [ExecuteAlways]
    public class ProbeGISystem : MonoBehaviour
    {
        static ProbeGISystem s_Instance;
        public static ProbeGISystem Instance => s_Instance;

        [Header("Data")]
        [SerializeField] ProbeGIBakingSet m_BakingSet;

        [Header("Compute Shaders")]
        [SerializeField] ComputeShader m_OctToSHShader;
        [SerializeField] ComputeShader m_RelightingShader;

        [Header("Global Probe Placement")]
        [Tooltip("全局探针网格的世界空间间距（米）。同时是 ProbeGIOBBVolume.BaseNodeSize 的 " +
                 "推荐默认值，OBB 必须用相同 spacing 才能保证角点对齐。")]
        [SerializeField] float m_GlobalProbeSpacing = ProbeGIConstants.DefaultGlobalProbeSpacing;

        [Tooltip("启用时自动从场景所有 Static Renderer 的 AABB 并集计算覆盖范围；" +
                 "禁用时使用下方 GlobalBoundsOverride。")]
        [SerializeField] bool m_AutoComputeGlobalBounds = true;

        [Tooltip("AutoComputeGlobalBounds=false 时使用的手动覆盖 Bounds（世界空间）")]
        [SerializeField] Bounds m_GlobalBoundsOverride = new Bounds(Vector3.zero, Vector3.one * 100f);

        [Tooltip("Auto bounds 时考虑哪些 Layer 的 Renderer")]
        [SerializeField] LayerMask m_GlobalGeometryLayers = ~0;

        [Tooltip("Auto bounds 时是否仅统计 Static 物体（推荐 true，与烘焙一致）")]
        [SerializeField] bool m_GlobalStaticOnly = true;

        [Header("Pre-computed Weights")]
        [Tooltip("64 floats (8×8) solid angle weights for the GLOBAL segment. " +
                 "If null, weights will be computed at runtime as fallback.")]
        [SerializeField] TextAsset m_SolidAngleWeights8;

        [Tooltip("256 floats (16×16) solid angle weights for the OBB LOCAL segment. " +
                 "If null, weights will be computed at runtime as fallback.")]
        [SerializeField] TextAsset m_SolidAngleWeights16;

        [Header("Relighting Settings")]
        [SerializeField] float m_MaxProbeDistance = 50f;
        [SerializeField] Color m_AmbientColor = new Color(0.1f, 0.12f, 0.15f, 1f);

        // GPU resources — baked atlases (asset references, not owned)
        Texture2D m_AtlasA;
        Texture2D m_AtlasB;
        int m_AtlasWidth;
        int m_AtlasHeight;
        int m_SegmentSplit;
        int m_GlobalTilesPerRow;
        int m_LocalTilesPerRow;
        int m_LocalSegmentY;
        int m_LoadedProbeCount;
        bool m_IsLoaded;

        // GPU resources — transient relighting intermediate
        RenderTexture m_IrradianceRT;

        // GPU resources — persistent buffers
        ComputeBuffer m_ProbePositionsBuffer;
        ComputeBuffer m_SHResultBuffer;
        ComputeBuffer m_SolidAngleWeights8Buffer;   // 64 floats
        ComputeBuffer m_SolidAngleWeights16Buffer;  // 256 floats

        // Shader property IDs
        static readonly int s_AtlasAID = Shader.PropertyToID("_ProbeGIAtlasA");
        static readonly int s_AtlasBID = Shader.PropertyToID("_ProbeGIAtlasB");
        static readonly int s_AtlasSizeID = Shader.PropertyToID("_ProbeGIAtlasSize");
        static readonly int s_WorldBoundsMinID = Shader.PropertyToID("_ProbeGIWorldBoundsMin");
        static readonly int s_WorldBoundsMaxID = Shader.PropertyToID("_ProbeGIWorldBoundsMax");
        static readonly int s_SHResultID = Shader.PropertyToID("_ProbeGISHResult");
        static readonly int s_ProbeCountID = Shader.PropertyToID("_ProbeGIProbeCount");
        static readonly int s_SegmentSplitID = Shader.PropertyToID("_ProbeGISegmentSplit");
        static readonly int s_GlobalTilesPerRowID = Shader.PropertyToID("_ProbeGIGlobalTilesPerRow");
        static readonly int s_LocalTilesPerRowID = Shader.PropertyToID("_ProbeGILocalTilesPerRow");
        static readonly int s_LocalSegmentYID = Shader.PropertyToID("_ProbeGILocalSegmentY");
        static readonly int s_ProbeIndexOffsetID = Shader.PropertyToID("_ProbeGIProbeIndexOffset");
        static readonly int s_IrradianceAtlasID = Shader.PropertyToID("_ProbeGIIrradianceAtlas");
        static readonly int s_ProbePositionsID = Shader.PropertyToID("_ProbeGIProbePositions");
        static readonly int s_MaxDistanceID = Shader.PropertyToID("_ProbeGIMaxDistance");
        static readonly int s_AmbientColorID = Shader.PropertyToID("_ProbeGIAmbientColor");
        static readonly int s_SolidAngleWeightsID = Shader.PropertyToID("_ProbeGISolidAngleWeights");

        public bool IsLoaded => m_IsLoaded;
        public Texture2D AtlasA => m_AtlasA;
        public Texture2D AtlasB => m_AtlasB;
        public ComputeBuffer SHResultBuffer => m_SHResultBuffer;
        public int LoadedProbeCount => m_LoadedProbeCount;

        public float GlobalProbeSpacing => m_GlobalProbeSpacing;
        public bool AutoComputeGlobalBounds => m_AutoComputeGlobalBounds;
        public Bounds GlobalBoundsOverride => m_GlobalBoundsOverride;
        public LayerMask GlobalGeometryLayers => m_GlobalGeometryLayers;
        public bool GlobalStaticOnly => m_GlobalStaticOnly;

        void OnEnable()
        {
            if (s_Instance != null && s_Instance != this)
            {
                Debug.LogWarning("Multiple ProbeGISystem instances detected. Disabling duplicate.");
                enabled = false;
                return;
            }
            s_Instance = this;

            if (m_BakingSet != null && m_BakingSet.HasValidData)
                LoadAndUpload();

#if UNITY_EDITOR
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
#endif
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            ReleaseDebugSphereResources();
#endif
            ReleaseResources();
            if (s_Instance == this)
                s_Instance = null;
        }

        void OnValidate()
        {
            if (!isActiveAndEnabled) return;
            ReleaseResources();
            if (m_BakingSet != null && m_BakingSet.HasValidData)
                LoadAndUpload();
        }

        // =====================================================================
        // Core loading pipeline
        // =====================================================================

        public void LoadAndUpload()
        {
            if (m_BakingSet == null || !m_BakingSet.HasValidData)
            {
                Debug.LogError("ProbeGISystem: No valid BakingSet (missing atlas references?).");
                return;
            }

            ReleaseResources();

            m_AtlasA = m_BakingSet.AtlasA;
            m_AtlasB = m_BakingSet.AtlasB;
            m_LoadedProbeCount = m_BakingSet.TotalProbeCount;
            m_AtlasWidth = m_BakingSet.AtlasWidth;
            m_AtlasHeight = m_BakingSet.AtlasHeight;
            m_SegmentSplit = m_BakingSet.SegmentSplit;
            m_GlobalTilesPerRow = m_BakingSet.GlobalTilesPerRow;
            m_LocalTilesPerRow = m_BakingSet.LocalTilesPerRow;
            m_LocalSegmentY = m_BakingSet.LocalSegmentY;

            if (m_LoadedProbeCount == 0)
            {
                Debug.LogWarning("ProbeGISystem: BakingSet contains 0 probes.");
                return;
            }

            // Sanity check: 旧 BakingSet 没有 segment 元数据时尝试反推（仅全局段）
            if (m_AtlasWidth <= 0 || m_AtlasHeight <= 0)
            {
                m_AtlasWidth = m_AtlasA.width;
                m_AtlasHeight = m_AtlasA.height;
            }
            if (m_GlobalTilesPerRow <= 0) m_GlobalTilesPerRow = m_AtlasWidth / ProbeGIConstants.GlobalOctRes;
            if (m_LocalTilesPerRow <= 0)  m_LocalTilesPerRow  = m_AtlasWidth / ProbeGIConstants.LocalOctRes;
            // 若 SegmentSplit 未设置（旧资产），假定全部为 OBB 段
            if (m_SegmentSplit < 0) m_SegmentSplit = 0;

            CreateTransientIrradianceRT(m_AtlasWidth, m_AtlasHeight);
            UploadProbePositions();
            UploadSolidAngleWeights();
            AllocateSHBuffer();
            SetGlobalShaderData();

            m_IsLoaded = true;
            Debug.Log($"ProbeGISystem: Bound BC7 atlases ({m_AtlasWidth}x{m_AtlasHeight}) " +
                      $"for {m_LoadedProbeCount} probes [global:{m_SegmentSplit}@8×8 + " +
                      $"local:{m_LoadedProbeCount - m_SegmentSplit}@16×16]. " +
                      $"Format A={m_AtlasA.graphicsFormat}, B={m_AtlasB.graphicsFormat}");
        }

        /// <summary>
        /// Internal transient RT: used only as an intermediate between
        /// Relighting and SH conversion within a single frame.
        /// </summary>
        void CreateTransientIrradianceRT(int width, int height)
        {
            m_IrradianceRT = new RenderTexture(width, height, 0, GraphicsFormat.R16G16B16A16_SFloat)
            {
                name = "ProbeGI_IrradianceRT_Transient",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                enableRandomWrite = true
            };
            m_IrradianceRT.Create();
        }

        void UploadProbePositions()
        {
            var probes = m_BakingSet.Probes;
            var positions = new Vector4[probes.Count];
            for (int i = 0; i < probes.Count; i++)
            {
                var pos = probes[i].position;
                positions[i] = new Vector4(pos.x, pos.y, pos.z, 1f);
            }

            m_ProbePositionsBuffer = new ComputeBuffer(probes.Count, Marshal.SizeOf<Vector4>());
            m_ProbePositionsBuffer.SetData(positions);
        }

        /// <summary>
        /// Uploads pre-computed solid angle weights for both segments (8×8 + 16×16).
        /// If TextAssets are provided, loads from them; otherwise computes via the exact
        /// spherical triangle method (Van Oosterom-Strackee) as fallback.
        /// </summary>
        void UploadSolidAngleWeights()
        {
            m_SolidAngleWeights8Buffer  = LoadOrComputeWeights(m_SolidAngleWeights8,  ProbeGIConstants.GlobalOctRes,  "weights_8");
            m_SolidAngleWeights16Buffer = LoadOrComputeWeights(m_SolidAngleWeights16, ProbeGIConstants.LocalOctRes,   "weights_16");
        }

        static ComputeBuffer LoadOrComputeWeights(TextAsset asset, int octRes, string label)
        {
            int texels = octRes * octRes;
            float[] weights = new float[texels];

            if (asset != null)
            {
                var rawBytes = asset.bytes;
                if (rawBytes.Length == texels * sizeof(float))
                {
                    Buffer.BlockCopy(rawBytes, 0, weights, 0, rawBytes.Length);
                }
                else
                {
                    Debug.LogWarning($"ProbeGISystem: SolidAngleWeights '{label}' asset size mismatch " +
                        $"(expected {texels * sizeof(float)} bytes, got {rawBytes.Length}). Falling back.");
                    ComputeSolidAngleWeightsFallback(weights, octRes);
                }
            }
            else
            {
                ComputeSolidAngleWeightsFallback(weights, octRes);
            }

            var buffer = new ComputeBuffer(texels, sizeof(float));
            buffer.SetData(weights);
            return buffer;
        }

        /// <summary>
        /// Exact solid angle via Van Oosterom-Strackee formula:
        /// Split each texel quad into 2 spherical triangles by its 4 corner directions.
        /// </summary>
        static void ComputeSolidAngleWeightsFallback(float[] weights, int octRes)
        {
            float invRes = 1f / octRes;

            for (int y = 0; y < octRes; y++)
            for (int x = 0; x < octRes; x++)
            {
                Vector3 n00 = OctNormalFromUV((float)x * invRes, (float)y * invRes);
                Vector3 n10 = OctNormalFromUV((float)(x + 1) * invRes, (float)y * invRes);
                Vector3 n01 = OctNormalFromUV((float)x * invRes, (float)(y + 1) * invRes);
                Vector3 n11 = OctNormalFromUV((float)(x + 1) * invRes, (float)(y + 1) * invRes);

                double w = TetrahedronSolidAngle(n00, n10, n01)
                         + TetrahedronSolidAngle(n11, n01, n10);

                weights[y * octRes + x] = (float)w;
            }
        }

        static double TetrahedronSolidAngle(Vector3 a, Vector3 b, Vector3 c)
        {
            double num = Math.Abs(Vector3.Dot(a, Vector3.Cross(b, c)));
            double denom = 1.0 + Vector3.Dot(a, b) + Vector3.Dot(a, c) + Vector3.Dot(b, c);
            double g = num / denom;
            double angle = Math.Atan(g);
            if (denom < 0)
                angle += Math.PI;
            return angle * 2.0;
        }

        static Vector3 OctNormalFromUV(float u, float v)
        {
            float su = u * 2f - 1f;
            float sv = v * 2f - 1f;
            float absU = Mathf.Abs(su);
            float absV = Mathf.Abs(sv);
            float z = 1f - absU - absV;
            float x, y;
            if (z >= 0) { x = su; y = sv; }
            else { x = (1f - absV) * Mathf.Sign(su); y = (1f - absU) * Mathf.Sign(sv); }
            return new Vector3(x, y, z).normalized;
        }

        void AllocateSHBuffer()
        {
            int shStructSize = Marshal.SizeOf<ProbeGISHL1>();
            m_SHResultBuffer = new ComputeBuffer(m_LoadedProbeCount, shStructSize);
        }

        void SetGlobalShaderData()
        {
            Shader.SetGlobalTexture(s_AtlasAID, m_AtlasA);
            Shader.SetGlobalTexture(s_AtlasBID, m_AtlasB);
            Shader.SetGlobalVector(s_AtlasSizeID, new Vector4(
                m_AtlasWidth, m_AtlasHeight, 1f / m_AtlasWidth, 1f / m_AtlasHeight));

            // Segment metadata（替代旧的 _ProbeGIOctParams）
            Shader.SetGlobalInt(s_ProbeCountID, m_LoadedProbeCount);
            Shader.SetGlobalInt(s_SegmentSplitID, m_SegmentSplit);
            Shader.SetGlobalInt(s_GlobalTilesPerRowID, m_GlobalTilesPerRow);
            Shader.SetGlobalInt(s_LocalTilesPerRowID, m_LocalTilesPerRow);
            Shader.SetGlobalInt(s_LocalSegmentYID, m_LocalSegmentY);

            if (m_BakingSet != null)
            {
                var bounds = m_BakingSet.SceneBounds;
                Shader.SetGlobalVector(s_WorldBoundsMinID, bounds.min);
                Shader.SetGlobalVector(s_WorldBoundsMaxID, bounds.max);
            }
        }

        // =====================================================================
        // Combined Relighting → SH pipeline (called from ProbeGIRelightingFeature)
        // =====================================================================

        public void DispatchRelightingAndSH(CommandBuffer cmd)
        {
            if (!m_IsLoaded || m_RelightingShader == null || m_OctToSHShader == null)
                return;

            int globalCount = m_SegmentSplit;
            int localCount = m_LoadedProbeCount - m_SegmentSplit;

            // --- Pass 1: Relighting → transient irradiance RT ---
            // 全局段（8×8）
            if (globalCount > 0)
            {
                int kernel = m_RelightingShader.FindKernel("CSRelighting8");
                BindRelightingParams(cmd, kernel);
                cmd.SetComputeIntParam(m_RelightingShader, s_ProbeIndexOffsetID, 0);
                cmd.DispatchCompute(m_RelightingShader, kernel, globalCount, 1, 1);
            }
            // OBB 段（16×16）
            if (localCount > 0)
            {
                int kernel = m_RelightingShader.FindKernel("CSRelighting16");
                BindRelightingParams(cmd, kernel);
                cmd.SetComputeIntParam(m_RelightingShader, s_ProbeIndexOffsetID, m_SegmentSplit);
                cmd.DispatchCompute(m_RelightingShader, kernel, localCount, 1, 1);
            }

            // --- Pass 2: SH conversion from transient irradiance ---
            // 共用同一个 SHResultBuffer，按 probeIndex 索引写入
            if (globalCount > 0)
            {
                int kernel = m_OctToSHShader.FindKernel("CSMain8");
                BindOctToSHParams(cmd, kernel, m_SolidAngleWeights8Buffer);
                cmd.SetComputeIntParam(m_OctToSHShader, s_ProbeIndexOffsetID, 0);
                cmd.DispatchCompute(m_OctToSHShader, kernel, globalCount, 1, 1);
            }
            if (localCount > 0)
            {
                int kernel = m_OctToSHShader.FindKernel("CSMain16");
                BindOctToSHParams(cmd, kernel, m_SolidAngleWeights16Buffer);
                cmd.SetComputeIntParam(m_OctToSHShader, s_ProbeIndexOffsetID, m_SegmentSplit);
                cmd.DispatchCompute(m_OctToSHShader, kernel, localCount, 1, 1);
            }

            cmd.SetGlobalBuffer(s_SHResultID, m_SHResultBuffer);
        }

        public void DispatchRelightingAndSH(UnsafeCommandBuffer cmd)
        {
            if (!m_IsLoaded || m_RelightingShader == null || m_OctToSHShader == null)
                return;

            int globalCount = m_SegmentSplit;
            int localCount = m_LoadedProbeCount - m_SegmentSplit;

            if (globalCount > 0)
            {
                int kernel = m_RelightingShader.FindKernel("CSRelighting8");
                BindRelightingParams(cmd, kernel);
                cmd.SetComputeIntParam(m_RelightingShader, s_ProbeIndexOffsetID, 0);
                cmd.DispatchCompute(m_RelightingShader, kernel, globalCount, 1, 1);
            }
            if (localCount > 0)
            {
                int kernel = m_RelightingShader.FindKernel("CSRelighting16");
                BindRelightingParams(cmd, kernel);
                cmd.SetComputeIntParam(m_RelightingShader, s_ProbeIndexOffsetID, m_SegmentSplit);
                cmd.DispatchCompute(m_RelightingShader, kernel, localCount, 1, 1);
            }

            if (globalCount > 0)
            {
                int kernel = m_OctToSHShader.FindKernel("CSMain8");
                BindOctToSHParams(cmd, kernel, m_SolidAngleWeights8Buffer);
                cmd.SetComputeIntParam(m_OctToSHShader, s_ProbeIndexOffsetID, 0);
                cmd.DispatchCompute(m_OctToSHShader, kernel, globalCount, 1, 1);
            }
            if (localCount > 0)
            {
                int kernel = m_OctToSHShader.FindKernel("CSMain16");
                BindOctToSHParams(cmd, kernel, m_SolidAngleWeights16Buffer);
                cmd.SetComputeIntParam(m_OctToSHShader, s_ProbeIndexOffsetID, m_SegmentSplit);
                cmd.DispatchCompute(m_OctToSHShader, kernel, localCount, 1, 1);
            }

            cmd.SetGlobalBuffer(s_SHResultID, m_SHResultBuffer);
        }

        // -- Per-kernel parameter binding helpers (segment-agnostic) --

        void BindRelightingParams(CommandBuffer cmd, int kernel)
        {
            cmd.SetComputeTextureParam(m_RelightingShader, kernel, s_AtlasAID, m_AtlasA);
            cmd.SetComputeTextureParam(m_RelightingShader, kernel, s_AtlasBID, m_AtlasB);
            cmd.SetComputeTextureParam(m_RelightingShader, kernel, s_IrradianceAtlasID, m_IrradianceRT);
            cmd.SetComputeBufferParam(m_RelightingShader, kernel, s_ProbePositionsID, m_ProbePositionsBuffer);
            cmd.SetComputeIntParam(m_RelightingShader, s_ProbeCountID, m_LoadedProbeCount);
            cmd.SetComputeIntParam(m_RelightingShader, s_SegmentSplitID, m_SegmentSplit);
            cmd.SetComputeIntParam(m_RelightingShader, s_GlobalTilesPerRowID, m_GlobalTilesPerRow);
            cmd.SetComputeIntParam(m_RelightingShader, s_LocalTilesPerRowID, m_LocalTilesPerRow);
            cmd.SetComputeIntParam(m_RelightingShader, s_LocalSegmentYID, m_LocalSegmentY);
            cmd.SetComputeFloatParam(m_RelightingShader, s_MaxDistanceID, m_MaxProbeDistance);
            cmd.SetComputeVectorParam(m_RelightingShader, s_AmbientColorID, m_AmbientColor);
        }

        void BindRelightingParams(UnsafeCommandBuffer cmd, int kernel)
        {
            cmd.SetComputeTextureParam(m_RelightingShader, kernel, s_AtlasAID, m_AtlasA);
            cmd.SetComputeTextureParam(m_RelightingShader, kernel, s_AtlasBID, m_AtlasB);
            cmd.SetComputeTextureParam(m_RelightingShader, kernel, s_IrradianceAtlasID, m_IrradianceRT);
            cmd.SetComputeBufferParam(m_RelightingShader, kernel, s_ProbePositionsID, m_ProbePositionsBuffer);
            cmd.SetComputeIntParam(m_RelightingShader, s_ProbeCountID, m_LoadedProbeCount);
            cmd.SetComputeIntParam(m_RelightingShader, s_SegmentSplitID, m_SegmentSplit);
            cmd.SetComputeIntParam(m_RelightingShader, s_GlobalTilesPerRowID, m_GlobalTilesPerRow);
            cmd.SetComputeIntParam(m_RelightingShader, s_LocalTilesPerRowID, m_LocalTilesPerRow);
            cmd.SetComputeIntParam(m_RelightingShader, s_LocalSegmentYID, m_LocalSegmentY);
            cmd.SetComputeFloatParam(m_RelightingShader, s_MaxDistanceID, m_MaxProbeDistance);
            cmd.SetComputeVectorParam(m_RelightingShader, s_AmbientColorID, m_AmbientColor);
        }

        void BindOctToSHParams(CommandBuffer cmd, int kernel, ComputeBuffer weights)
        {
            cmd.SetComputeTextureParam(m_OctToSHShader, kernel, s_IrradianceAtlasID, m_IrradianceRT);
            cmd.SetComputeBufferParam(m_OctToSHShader, kernel, s_SHResultID, m_SHResultBuffer);
            cmd.SetComputeBufferParam(m_OctToSHShader, kernel, s_SolidAngleWeightsID, weights);
            cmd.SetComputeIntParam(m_OctToSHShader, s_ProbeCountID, m_LoadedProbeCount);
            cmd.SetComputeIntParam(m_OctToSHShader, s_SegmentSplitID, m_SegmentSplit);
            cmd.SetComputeIntParam(m_OctToSHShader, s_GlobalTilesPerRowID, m_GlobalTilesPerRow);
            cmd.SetComputeIntParam(m_OctToSHShader, s_LocalTilesPerRowID, m_LocalTilesPerRow);
            cmd.SetComputeIntParam(m_OctToSHShader, s_LocalSegmentYID, m_LocalSegmentY);
        }

        void BindOctToSHParams(UnsafeCommandBuffer cmd, int kernel, ComputeBuffer weights)
        {
            cmd.SetComputeTextureParam(m_OctToSHShader, kernel, s_IrradianceAtlasID, m_IrradianceRT);
            cmd.SetComputeBufferParam(m_OctToSHShader, kernel, s_SHResultID, m_SHResultBuffer);
            cmd.SetComputeBufferParam(m_OctToSHShader, kernel, s_SolidAngleWeightsID, weights);
            cmd.SetComputeIntParam(m_OctToSHShader, s_ProbeCountID, m_LoadedProbeCount);
            cmd.SetComputeIntParam(m_OctToSHShader, s_SegmentSplitID, m_SegmentSplit);
            cmd.SetComputeIntParam(m_OctToSHShader, s_GlobalTilesPerRowID, m_GlobalTilesPerRow);
            cmd.SetComputeIntParam(m_OctToSHShader, s_LocalTilesPerRowID, m_LocalTilesPerRow);
            cmd.SetComputeIntParam(m_OctToSHShader, s_LocalSegmentYID, m_LocalSegmentY);
        }

        // =====================================================================
        // Debug visualization
        // =====================================================================

#if UNITY_EDITOR
        public enum ProbeDebugMode
        {
            Albedo = 0,
            Normal = 1,
            Distance = 2,
            SkyVisibility = 3,
            InteriorMask = 4,
            Translucency = 5,
            Irradiance = 6,
        }

        [Header("Debug")]
        [SerializeField] bool m_DrawProbeGizmos = true;
        [SerializeField] float m_GizmoRadius = 0.15f;

        [Header("Debug Spheres (Selected Only)")]
        [Tooltip("在每个探针位置画一个采样了 atlas 的小球，类似 ReflectionProbe 的可视化球。仅当本组件被选中时显示。")]
        [SerializeField] bool m_DrawDebugSpheres = false;
        [SerializeField] ProbeDebugMode m_DebugMode = ProbeDebugMode.Albedo;
        [Range(0.05f, 1f)]
        [SerializeField] float m_DebugSphereRadius = 0.3f;
        [Tooltip("是否对 embedded（被剔除的）探针也画球")]
        [SerializeField] bool m_DrawEmbeddedDebugSpheres = false;

        static readonly Color s_ValidProbeColor = new Color(0.2f, 0.8f, 1.0f, 0.9f);
        static readonly Color s_EmbeddedProbeColor = new Color(1.0f, 0.2f, 0.2f, 0.7f);
        static readonly Color s_BoundsColor = new Color(1f, 1f, 0f, 0.3f);

        Material m_DebugSphereMaterial;
        Mesh m_DebugSphereMesh;
        MaterialPropertyBlock m_DebugSphereMPB;
        static readonly int s_DebugProbeIndexID = Shader.PropertyToID("_ProbeIndex");
        static readonly int s_DebugModeID = Shader.PropertyToID("_DebugMode");
        static readonly int s_IrradianceAtlasGlobalID = Shader.PropertyToID("_ProbeGIIrradianceAtlas");

        void OnDrawGizmosSelected()
        {
            if (!m_DrawProbeGizmos || m_BakingSet == null)
                return;

            var probes = m_BakingSet.Probes;
            if (probes == null || probes.Count == 0)
                return;

            Gizmos.color = s_BoundsColor;
            Gizmos.DrawWireCube(m_BakingSet.SceneBounds.center, m_BakingSet.SceneBounds.size);

            for (int i = 0; i < probes.Count; i++)
            {
                bool isValid = probes[i].validMask != 0;
                Gizmos.color = isValid ? s_ValidProbeColor : s_EmbeddedProbeColor;
                Gizmos.DrawSphere(probes[i].position, m_GizmoRadius);
            }

            var neighbors = m_BakingSet.EmbeddedProbeNeighbors;
            if (neighbors != null)
            {
                Gizmos.color = new Color(1f, 0.5f, 0f, 0.5f);
                foreach (var info in neighbors)
                {
                    if (info.probeIndex < 0 || info.probeIndex >= probes.Count)
                        continue;
                    Vector3 from = probes[info.probeIndex].position;
                    for (int f = 0; f < 6; f++)
                    {
                        int ni = info.GetNeighbor(f);
                        if (ni >= 0 && ni < probes.Count)
                            Gizmos.DrawLine(from, probes[ni].position);
                    }
                }
            }
        }

        void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            if (!m_DrawDebugSpheres) return;
            if (!m_IsLoaded || m_BakingSet == null) return;

            if (cam.cameraType != CameraType.SceneView) return;

            if (!UnityEditor.Selection.Contains(gameObject)) return;

            EnsureDebugSphereResources();
            if (m_DebugSphereMaterial == null || m_DebugSphereMesh == null) return;

            if (m_DebugMode == ProbeDebugMode.Irradiance && m_IrradianceRT != null)
                Shader.SetGlobalTexture(s_IrradianceAtlasGlobalID, m_IrradianceRT);

            m_DebugSphereMaterial.SetInt(s_DebugModeID, (int)m_DebugMode);

            var probes = m_BakingSet.Probes;
            if (probes == null) return;

            if (m_DebugSphereMPB == null)
                m_DebugSphereMPB = new MaterialPropertyBlock();

            Vector3 scale = Vector3.one * (m_DebugSphereRadius * 2f); // primitive sphere 半径=0.5
            int count = Mathf.Min(probes.Count, m_LoadedProbeCount);

            for (int i = 0; i < count; i++)
            {
                bool isValid = probes[i].validMask != 0;
                if (!isValid && !m_DrawEmbeddedDebugSpheres) continue;

                m_DebugSphereMPB.SetInt(s_DebugProbeIndexID, i);
                Graphics.DrawMesh(
                    m_DebugSphereMesh,
                    Matrix4x4.TRS(probes[i].position, Quaternion.identity, scale),
                    m_DebugSphereMaterial,
                    0,
                    cam,
                    0,
                    m_DebugSphereMPB,
                    UnityEngine.Rendering.ShadowCastingMode.Off,
                    false,
                    null,
                    LightProbeUsage.Off,
                    null);
            }
        }

        void EnsureDebugSphereResources()
        {
            if (m_DebugSphereMaterial == null)
            {
                var shader = Shader.Find("Hidden/ProbeGI/DebugSphere");
                if (shader == null)
                {
                    Debug.LogWarning("ProbeGISystem: Hidden/ProbeGI/DebugSphere shader not found. Debug spheres disabled.");
                    m_DrawDebugSpheres = false;
                    return;
                }
                m_DebugSphereMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            if (m_DebugSphereMesh == null)
            {
                var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                m_DebugSphereMesh = temp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(temp);
            }
        }

        void ReleaseDebugSphereResources()
        {
            if (m_DebugSphereMaterial != null)
            {
                DestroyImmediate(m_DebugSphereMaterial);
                m_DebugSphereMaterial = null;
            }
            m_DebugSphereMesh = null;
            m_DebugSphereMPB = null;
        }
#endif

        // =====================================================================
        // Cleanup
        // =====================================================================

        void ReleaseResources()
        {
            m_IsLoaded = false;

            // Atlases 是 asset 引用，不要 destroy
            m_AtlasA = null;
            m_AtlasB = null;

            if (m_IrradianceRT != null)
            {
                m_IrradianceRT.Release();
                DestroyImmediate(m_IrradianceRT);
                m_IrradianceRT = null;
            }
            if (m_ProbePositionsBuffer != null)
            {
                m_ProbePositionsBuffer.Release();
                m_ProbePositionsBuffer = null;
            }
            if (m_SHResultBuffer != null)
            {
                m_SHResultBuffer.Release();
                m_SHResultBuffer = null;
            }
            if (m_SolidAngleWeights8Buffer != null)
            {
                m_SolidAngleWeights8Buffer.Release();
                m_SolidAngleWeights8Buffer = null;
            }
            if (m_SolidAngleWeights16Buffer != null)
            {
                m_SolidAngleWeights16Buffer.Release();
                m_SolidAngleWeights16Buffer = null;
            }

            m_LoadedProbeCount = 0;
            m_SegmentSplit = 0;
        }

        // =====================================================================
        // Auto scene bounds for global probe placement
        // =====================================================================

        /// <summary>
        /// 计算全局探针网格的覆盖 Bounds：
        ///   - AutoComputeGlobalBounds = true: 取场景中所有匹配 Layer/Static 的 Renderer.bounds 并集
        ///   - AutoComputeGlobalBounds = false: 直接返回 GlobalBoundsOverride
        /// 不做任何额外扩展（即按用户指定，bounds 等于场景 renderer 包围盒）。
        /// </summary>
        public Bounds ComputeGlobalProbeBounds()
        {
            if (!m_AutoComputeGlobalBounds)
                return m_GlobalBoundsOverride;

            var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            bool init = false;
            Bounds result = new Bounds(Vector3.zero, Vector3.zero);

            foreach (var r in renderers)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (((1 << r.gameObject.layer) & m_GlobalGeometryLayers) == 0) continue;
                if (m_GlobalStaticOnly && !r.gameObject.isStatic) continue;
                // 排除我们自己的 helper components
                if (r.GetComponent<ProbeGIOBBVolume>() != null) continue;
                if (r.GetComponent<ProbeGIInteriorVolume>() != null) continue;

                if (!init) { result = r.bounds; init = true; }
                else        result.Encapsulate(r.bounds);
            }

            if (!init)
                Debug.LogWarning("ProbeGISystem.ComputeGlobalProbeBounds: 没找到任何匹配的 Renderer，返回退化 Bounds。");

            return result;
        }
    }
}
