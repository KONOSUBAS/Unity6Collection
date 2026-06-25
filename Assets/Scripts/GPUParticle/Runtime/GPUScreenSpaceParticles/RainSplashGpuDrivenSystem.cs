using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GPUScreenSpaceParticles
{
    [ExecuteAlways]
    [DefaultExecutionOrder(120)]
    public class RainSplashGpuDrivenSystem : MonoBehaviour
    {
        private static readonly HashSet<RainSplashGpuDrivenSystem> s_Instances = new HashSet<RainSplashGpuDrivenSystem>();
        internal static IReadOnlyCollection<RainSplashGpuDrivenSystem> ActiveInstances => s_Instances;

        private const int SplashDataStride = 96; // See RainSplashEffectCommon.hlsl

        [Header("Blind Probe Compute")]
        public ComputeShader rainSplashCompute;
        public bool verboseDiagnostics = true;

        [Header("Blind Probing")]
        [Min(1)] public int probeStride = 50;
        [Range(-1f, 1f)] public float minUpDot = 0.6f;
        [Min(0.01f)] public float maxProbeDistance = 35f;
        [Min(0f)] public float rainDirDepthTolerance = 0.05f;
        [Range(0f, 1f)] public float distanceDensityCompensation = 0.85f;
        [Min(0.1f)] public float distanceDensityRefDist = 25f;

        [Header("Debug Probe Visualization")]
        public bool enableDebugProbeVisualization = true;
        public Shader debugProbeShader;
        public Color debugProbeColor = new Color(1f, 0.2f, 0.9f, 0.9f);
        public Vector3 debugProbeScale = new Vector3(0.12f, 0.02f, 0.12f);
        [Min(0f)] public float debugProbeNormalOffset = 0.01f;

        [Header("Splash Effect (GPU Driven)")]
        public Mesh splashMesh;
        public Material splashMaterial;
        [Min(16)] public int maxSplashCount = 1024;
        [Min(0.1f)] public float splashLifeTime = 0.5f;
        [Range(0f, 1f)] public float splashIntensity = 1.0f;
        public bool enableSplashRendering = true;

        [Header("Size")]
        public bool enableSizeAnim = false;
        public Vector3 splashBaseSize = new Vector3(0.15f, 0.15f, 0.15f);
        [Min(8)] public int lutResolution = 64;
        public AnimationCurve sizeCurveX = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
        public AnimationCurve sizeCurveY = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
        public AnimationCurve sizeCurveZ = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

        [Header("Angle")]
        public bool enableAngleAnim = false;
        public Vector3 splashStartAngle = Vector3.zero;
        public Vector3 splashEndAngle   = Vector3.zero;
        public Vector3 splashAngleRandomRange = Vector3.zero;

        private ComputeBuffer _probePointCounter;
        private ComputeBuffer _drawArgs;
        private int _kernelBlindProbe;
        private int _kernelBuildDrawArgs;
        private MaterialPropertyBlock _effectPropertyBlock;
        private Material _debugProbeMaterial;
        private Mesh _debugProbeMesh;

        // Splash rendering
        private ComputeBuffer _splashBuffer;
        private ComputeBuffer _splashWriteHead;
        private ComputeBuffer _splashDrawArgs;
        private MaterialPropertyBlock _splashPropertyBlock;
        private Mesh _splashQuadMesh;
        private Texture2D _animLUT;

        private int _lastFrameExecuted = -1;
        private int _lastCameraId = -1;
        private float _lastDiagLogTime = -999f;

        private static readonly int RainDirDepthTexId = Shader.PropertyToID("_RainDirDepthTex");
        private static readonly int RainDirViewMatrixId = Shader.PropertyToID("_RainDirViewMatrix");
        private static readonly int RainDirVPId = Shader.PropertyToID("_RainDirVP");
        private static readonly int RainDirDepthParamsId = Shader.PropertyToID("_RainDirDepthParams");
        private static readonly int ProbePointCounterId = Shader.PropertyToID("_RainSplashProbePointCounter");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SplashBufferId = Shader.PropertyToID("_SplashBuffer");
        private static readonly int CurrentTimeId = Shader.PropertyToID("_CurrentTime");

        /// <summary>
        /// The SplashData buffer. Your generation compute writes entries here.
        /// Stride = 96 bytes, layout see RainSplashEffectCommon.hlsl.
        /// </summary>
        public ComputeBuffer SplashBuffer => _splashBuffer;
        public int MaxSplashCount => maxSplashCount;

        private void OnEnable()
        {
            s_Instances.Add(this);
            EnsureResources();
            BakeAnimLUT();
        }

        private void OnDisable()
        {
            s_Instances.Remove(this);
            ReleaseResources();
        }

        private void OnDestroy()
        {
            s_Instances.Remove(this);
            ReleaseResources();
        }

        private void EnsureResources()
        {
            if (rainSplashCompute == null || !SystemInfo.supportsComputeShaders)
                return;

            if (_probePointCounter == null)
            {
                _probePointCounter = new ComputeBuffer(1, sizeof(uint), ComputeBufferType.Structured);
                _probePointCounter.SetData(new uint[] { 0u });
            }

            if (_drawArgs == null)
            {
                _drawArgs = new ComputeBuffer(5, sizeof(uint), ComputeBufferType.IndirectArguments);
                _drawArgs.SetData(new uint[] { 0u, 0u, 0u, 0u, 0u });
            }

            _kernelBlindProbe = rainSplashCompute.FindKernel("CSBlindProbeEmitPoints");
            _kernelBuildDrawArgs = rainSplashCompute.FindKernel("CSBuildProbeDrawArgs");

            if (_effectPropertyBlock == null)
                _effectPropertyBlock = new MaterialPropertyBlock();

            EnsureDebugVisualizationResources();
            EnsureSplashResources();
        }

        private void EnsureSplashResources()
        {
            bool resized = false;
            if (_splashBuffer == null || _splashBuffer.count != maxSplashCount)
            {
                _splashBuffer?.Release();
                _splashBuffer = new ComputeBuffer(maxSplashCount, SplashDataStride, ComputeBufferType.Structured);
                resized = true;
            }

            if (_splashWriteHead == null)
            {
                _splashWriteHead = new ComputeBuffer(1, sizeof(uint), ComputeBufferType.Structured);
                _splashWriteHead.SetData(new uint[] { 0u });
            }
            else if (resized)
            {
                // buffer 大小变了，ring 指针归零，否则旧索引越界
                _splashWriteHead.SetData(new uint[] { 0u });
            }

            if (_splashDrawArgs == null)
                _splashDrawArgs = new ComputeBuffer(5, sizeof(uint), ComputeBufferType.IndirectArguments);

            if (_splashPropertyBlock == null)
                _splashPropertyBlock = new MaterialPropertyBlock();

            if (_splashQuadMesh == null)
                _splashQuadMesh = CreateSplashQuadMesh();
        }

        private void ReleaseResources()
        {
            _probePointCounter?.Release();
            _probePointCounter = null;

            _drawArgs?.Release();
            _drawArgs = null;

            if (_debugProbeMaterial != null)
                DestroyImmediate(_debugProbeMaterial);
            _debugProbeMaterial = null;

            if (_debugProbeMesh != null)
                DestroyImmediate(_debugProbeMesh);
            _debugProbeMesh = null;

            _splashBuffer?.Release();
            _splashBuffer = null;

            _splashWriteHead?.Release();
            _splashWriteHead = null;

            _splashDrawArgs?.Release();
            _splashDrawArgs = null;

            if (_splashQuadMesh != null)
                DestroyImmediate(_splashQuadMesh);
            _splashQuadMesh = null;

            if (_animLUT != null)
                DestroyImmediate(_animLUT);
            _animLUT = null;
        }

        private void BakeAnimLUT()
        {
            int n = Mathf.Max(lutResolution, 8);

            if (_animLUT == null || _animLUT.width != n || _animLUT.height != 1)
            {
                if (_animLUT != null)
                    DestroyImmediate(_animLUT);
                _animLUT = new Texture2D(n, 1, TextureFormat.RGBAFloat, false, true);
                _animLUT.filterMode = FilterMode.Bilinear;
                _animLUT.wrapMode   = TextureWrapMode.Clamp;
                _animLUT.name       = "SplashAnimLUT";
            }

            var pixels = new Color[n];
            for (int i = 0; i < n; i++)
            {
                float t = n > 1 ? i / (float)(n - 1) : 0f;
                pixels[i] = new Color(
                    sizeCurveX.Evaluate(t),
                    sizeCurveY.Evaluate(t),
                    sizeCurveZ.Evaluate(t),
                    1f);
            }
            _animLUT.SetPixels(pixels);
            _animLUT.Apply(false);

            if (splashMaterial != null)
                splashMaterial.SetTexture("_AnimLUT", _animLUT);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // Re-bake whenever a curve or resolution is changed in the Inspector
            if (isActiveAndEnabled)
                BakeAnimLUT();
        }
#endif

        internal void ExecuteForCameraWithRTHandles(CommandBuffer cmd, Camera cam, RTHandle depthTexture, RTHandle normalsTexture, int normalEncodingMode)
        {
            if (cam == null || cmd == null || depthTexture == null)
                return;

            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView)
                return;

            if (Time.frameCount == _lastFrameExecuted && _lastCameraId == cam.GetInstanceID())
                return;

            _lastFrameExecuted = Time.frameCount;
            _lastCameraId = cam.GetInstanceID();

            EnsureResources();
            if (!IsReady())
            {
                LogDiagnostic("RainSplashGpuDrivenSystem is not ready. Assign a valid ComputeShader.");
                return;
            }

            DispatchBlindProbe(cmd, cam, depthTexture, normalsTexture, normalEncodingMode);
            DrawProbeEffects(cmd);

            if (enableSplashRendering)
                DrawSplashEffects(cmd);
        }

        private bool IsReady()
        {
            return rainSplashCompute != null &&
                   _splashBuffer != null &&
                   _probePointCounter != null &&
                   _drawArgs != null;
        }

        private void DispatchBlindProbe(CommandBuffer cmd, Camera cam, RTHandle depthTexture, RTHandle normalsTexture, int normalEncodingMode)
        {
            Texture rainDirDepthTexture = Shader.GetGlobalTexture(RainDirDepthTexId);
            Vector4 rainDirDepthParams = Shader.GetGlobalVector(RainDirDepthParamsId);
            bool hasRainDirDepth = rainDirDepthTexture != null && rainDirDepthParams.z > 0.5f;

            _probePointCounter.SetData(new uint[] { 0u });
            cmd.SetGlobalBuffer(ProbePointCounterId, _probePointCounter);

            if (!hasRainDirDepth)
            {
                LogDiagnostic("Missing RainDirectionOcclusion globals. Blind probe skipped.");
                ResetDrawArgs();
                return;
            }

            bool hasNormals = normalsTexture != null;
            int probeWidth = Mathf.CeilToInt(cam.pixelWidth / (float)probeStride);
            int probeHeight = Mathf.CeilToInt(cam.pixelHeight / (float)probeStride);
            int groupX = Mathf.CeilToInt(probeWidth / 8f);
            int groupY = Mathf.CeilToInt(probeHeight / 8f);
            
            Matrix4x4 view = cam.worldToCameraMatrix;
            Matrix4x4 proj = GL.GetGPUProjectionMatrix(cam.projectionMatrix, true);
            Matrix4x4 invViewProj = (proj * view).inverse;

            rainSplashCompute.SetInts("_ScreenSize", cam.pixelWidth, cam.pixelHeight);
            rainSplashCompute.SetInts("_ProbeResolution", probeWidth, probeHeight);
            rainSplashCompute.SetInt("_ProbeStride", probeStride);
            rainSplashCompute.SetInt("_FrameIndex", Time.frameCount);
            rainSplashCompute.SetInt("_FlipY", SystemInfo.graphicsUVStartsAtTop ? 1 : 0);
            rainSplashCompute.SetInt("_HasNormalsTexture", hasNormals ? 1 : 0);
            rainSplashCompute.SetInt("_NormalEncodingMode", normalEncodingMode);
            // 每帧写入上限 = buffer总量 * (deltaTime / lifetime)
            // 保证 ring 转完一圈时旧粒子恰好 lifetime 到期
            float dt = Mathf.Max(Time.deltaTime, 0.001f);
            int spawnsPerFrame = Mathf.Max(Mathf.CeilToInt(maxSplashCount * dt / splashLifeTime), 1);

            rainSplashCompute.SetInt("_MaxProbePoints", spawnsPerFrame);
            rainSplashCompute.SetInt("_SplashBufferSize", maxSplashCount);
            rainSplashCompute.SetFloat("_MinUpDot", minUpDot);
            rainSplashCompute.SetFloat("_MaxProbeDistance", maxProbeDistance);
            rainSplashCompute.SetFloat("_RainDirDepthTolerance", rainDirDepthTolerance);
            rainSplashCompute.SetFloat("_DistanceDensityCompensation", distanceDensityCompensation);
            rainSplashCompute.SetFloat("_DistanceDensityRefDist", distanceDensityRefDist);
            rainSplashCompute.SetFloat("_CurrentTime", Time.time);
            rainSplashCompute.SetFloat("_SplashLifeTime", splashLifeTime);
            rainSplashCompute.SetVector("_SplashStartSize", splashBaseSize);
            rainSplashCompute.SetVector("_SplashStartAngle",        splashStartAngle        * Mathf.Deg2Rad);
            rainSplashCompute.SetVector("_SplashEndAngle",          enableAngleAnim ? (Vector4)(splashEndAngle * Mathf.Deg2Rad) : (Vector4)(splashStartAngle * Mathf.Deg2Rad));
            rainSplashCompute.SetVector("_SplashAngleRandomRange",  splashAngleRandomRange  * Mathf.Deg2Rad);
            rainSplashCompute.SetFloat("_SplashIntensity", splashIntensity);
            rainSplashCompute.SetVector("_CameraPositionWS", cam.transform.position);
            rainSplashCompute.SetVector("_ZBufferParams", Shader.GetGlobalVector("_ZBufferParams"));
            rainSplashCompute.SetVector("_RainDirDepthParams", rainDirDepthParams);
            rainSplashCompute.SetMatrix("_InvViewProj", invViewProj);
            rainSplashCompute.SetMatrix("_RainDirViewMatrix", Shader.GetGlobalMatrix(RainDirViewMatrixId));
            rainSplashCompute.SetMatrix("_RainDirVP", Shader.GetGlobalMatrix(RainDirVPId));

            cmd.SetComputeTextureParam(rainSplashCompute, _kernelBlindProbe, "_CameraDepthTexture", depthTexture);
            if (hasNormals)
                cmd.SetComputeTextureParam(rainSplashCompute, _kernelBlindProbe, "_CameraNormalsTexture", normalsTexture);
            cmd.SetComputeTextureParam(rainSplashCompute, _kernelBlindProbe, "_RainDirDepthTex", rainDirDepthTexture);
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBlindProbe, SplashBufferId, _splashBuffer);
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBlindProbe, "_SplashWriteHead", _splashWriteHead);
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBlindProbe, ProbePointCounterId, _probePointCounter);
            cmd.DispatchCompute(rainSplashCompute, _kernelBlindProbe, groupX, groupY, 1);
        }

        private void DrawProbeEffects(CommandBuffer cmd)
        {
            if (_drawArgs == null)
                return;

            if (enableDebugProbeVisualization)
            {
                EnsureDebugVisualizationResources();
                if (_debugProbeMesh != null && _debugProbeMaterial != null)
                {
                    DrawDebugProbeEffect(cmd);
                    return;
                }
            }

            ResetDrawArgs();
        }

        private void ResetDrawArgs()
        {
            if (_drawArgs == null)
                return;

            _drawArgs.SetData(new uint[] { 0u, 0u, 0u, 0u, 0u });
        }

        private void DrawDebugProbeEffect(CommandBuffer cmd)
        {
            if (_debugProbeMesh == null || _debugProbeMaterial == null)
                return;

            rainSplashCompute.SetInt("_MeshIndexCount", (int)_debugProbeMesh.GetIndexCount(0));
            rainSplashCompute.SetInt("_MeshIndexStart", (int)_debugProbeMesh.GetIndexStart(0));
            rainSplashCompute.SetInt("_MeshBaseVertex", (int)_debugProbeMesh.GetBaseVertex(0));
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBuildDrawArgs, ProbePointCounterId, _probePointCounter);
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBuildDrawArgs, "_RainSplashProbeDrawArgs", _drawArgs);
            cmd.DispatchCompute(rainSplashCompute, _kernelBuildDrawArgs, 1, 1, 1);

            _effectPropertyBlock.Clear();
            _effectPropertyBlock.SetBuffer(SplashBufferId, _splashBuffer);
            _effectPropertyBlock.SetFloat(CurrentTimeId, Time.time);
            _effectPropertyBlock.SetColor(BaseColorId, debugProbeColor);

            cmd.DrawMeshInstancedIndirect(_debugProbeMesh, 0, _debugProbeMaterial, 0, _drawArgs, 0, _effectPropertyBlock);
        }

        /// <summary>
        /// Same pattern as DrawDebugProbeEffect:
        /// 1. CSBuildProbeDrawArgs reads _splashCounter → fills _splashDrawArgs
        /// 2. DrawMeshInstancedIndirect draws instanceCount = counter value
        /// Your compute writes SplashData[0..N-1] + sets counter = N.
        /// </summary>
        private void DrawSplashEffects(CommandBuffer cmd)
        {
            Mesh mesh = splashMesh != null ? splashMesh : _splashQuadMesh;
            if (mesh == null || splashMaterial == null || _splashBuffer == null || _splashDrawArgs == null)
                return;

            if (!splashMaterial.enableInstancing)
            {
                splashMaterial.enableInstancing = true;
                LogDiagnostic($"Enabled GPU Instancing on splash material '{splashMaterial.name}'.");
            }

            splashMaterial.SetKeyword(new UnityEngine.Rendering.LocalKeyword(splashMaterial.shader, "_SIZE_ANIM"),  enableSizeAnim);
            splashMaterial.SetKeyword(new UnityEngine.Rendering.LocalKeyword(splashMaterial.shader, "_ANGLE_ANIM"), enableAngleAnim);

            // Draw args 直接从 C# 侧写入，instanceCount 固定为 maxSplashCount
            // Shader 通过 startTime/lifeTime 自行跳过死亡粒子
            _splashDrawArgs.SetData(new uint[]
            {
                (uint)mesh.GetIndexCount(0),
                (uint)maxSplashCount,
                (uint)mesh.GetIndexStart(0),
                (uint)mesh.GetBaseVertex(0),
                0u
            });

            _splashPropertyBlock.Clear();
            _splashPropertyBlock.SetBuffer(SplashBufferId, _splashBuffer);
            _splashPropertyBlock.SetFloat(CurrentTimeId, Time.time);

            cmd.DrawMeshInstancedIndirect(mesh, 0, splashMaterial, 0, _splashDrawArgs, 0, _splashPropertyBlock);
        }

        private void EnsureDebugVisualizationResources()
        {
            if (_debugProbeMesh == null)
                _debugProbeMesh = CreateDebugProbeQuadMesh();

            Shader resolvedShader = debugProbeShader != null
                ? debugProbeShader
                : Shader.Find("Hidden/Environment/RainSplashProbeIndirectSample");

            if (resolvedShader == null)
                return;

            if (_debugProbeMaterial == null || _debugProbeMaterial.shader != resolvedShader)
            {
                if (_debugProbeMaterial != null)
                    DestroyImmediate(_debugProbeMaterial);

                _debugProbeMaterial = new Material(resolvedShader)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    enableInstancing = true
                };
            }

            _debugProbeMaterial.SetColor(BaseColorId, debugProbeColor);
        }

        private static Mesh CreateSplashQuadMesh()
        {
            // XY-plane unit quad — shader reads positionOS.xy for billboard offset
            Mesh mesh = new Mesh
            {
                name = "Rain Splash Quad",
                hideFlags = HideFlags.HideAndDontSave
            };

            mesh.SetVertices(new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f)
            });
            mesh.SetUVs(0, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            });
            mesh.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateDebugProbeQuadMesh()
        {
            Mesh mesh = new Mesh
            {
                name = "Rain Splash Debug Probe Quad",
                hideFlags = HideFlags.HideAndDontSave
            };

            Vector3[] vertices =
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3( 0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f,  0.5f)
            };

            Vector3[] normals =
            {
                Vector3.up,
                Vector3.up,
                Vector3.up,
                Vector3.up
            };

            Vector2[] uvs =
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };

            int[] indices = { 0, 2, 1, 2, 3, 1 };

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(indices, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void LogDiagnostic(string message)
        {
            if (!verboseDiagnostics)
                return;
            if (Time.realtimeSinceStartup - _lastDiagLogTime < 1.5f)
                return;
            _lastDiagLogTime = Time.realtimeSinceStartup;
            Debug.Log($"[RainSplashGpuDrivenSystem] {message}", this);
        }
    }
}
