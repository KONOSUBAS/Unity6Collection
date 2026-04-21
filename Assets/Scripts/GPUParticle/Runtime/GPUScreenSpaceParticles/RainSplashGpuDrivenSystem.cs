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

        private const int ProbePointStride = sizeof(float) * 8; // float3 positionWS + upDot + float3 normalWS + rainDepthDeltaWS

        [Header("Blind Probe Compute")]
        [SerializeField] private ComputeShader rainSplashCompute;
        [SerializeField] private bool verboseDiagnostics = true;

        [Header("Blind Probing")]
        [Min(1), SerializeField] private int probeStride = 50;
        [Tooltip("Hard cap on probe buffer size. The actual buffer auto-sizes to the probe grid (screen/probeStride)^2 up to this cap.")]
        [Min(1024), SerializeField] private int maxProbePoints = 524288;
        [Range(-1f, 1f), SerializeField] private float minUpDot = 0.6f;
        [Min(0.01f), SerializeField] private float maxProbeDistance = 35f;
        [Min(0f), SerializeField] private float rainDirDepthTolerance = 0.05f;
        [Range(0f, 1f), SerializeField] private float distanceDensityCompensation = 0.85f;
        [Min(0.1f), SerializeField] private float distanceDensityRefDist = 25f;

        [Header("Indirect Probe Effect")]
        [SerializeField] private Mesh probeEffectMesh;
        [SerializeField] private Material probeEffectMaterial;
        [SerializeField] private Vector3 probeEffectScale = Vector3.one * 0.1f;
        [Min(0f), SerializeField] private float probeEffectNormalOffset = 0.005f;

        [Header("Debug Probe Visualization")]
        [SerializeField] private bool enableDebugProbeVisualization = true;
        [SerializeField] private Shader debugProbeShader;
        [SerializeField] private Color debugProbeColor = new Color(1f, 0.2f, 0.9f, 0.9f);
        [SerializeField] private Vector3 debugProbeScale = new Vector3(0.12f, 0.02f, 0.12f);
        [Min(0f), SerializeField] private float debugProbeNormalOffset = 0.01f;

        private ComputeBuffer _probePoints;
        private ComputeBuffer _probePointCounter;
        private ComputeBuffer _drawArgs;
        private int _kernelBlindProbe;
        private int _kernelBuildDrawArgs;
        private MaterialPropertyBlock _effectPropertyBlock;
        private Material _debugProbeMaterial;
        private Mesh _debugProbeMesh;

        private int _lastFrameExecuted = -1;
        private int _lastCameraId = -1;
        private float _lastDiagLogTime = -999f;

        private static readonly int RainDirDepthTexId = Shader.PropertyToID("_RainDirDepthTex");
        private static readonly int RainDirViewMatrixId = Shader.PropertyToID("_RainDirViewMatrix");
        private static readonly int RainDirVPId = Shader.PropertyToID("_RainDirVP");
        private static readonly int RainDirDepthParamsId = Shader.PropertyToID("_RainDirDepthParams");
        private static readonly int ProbePointsId = Shader.PropertyToID("gRainSplashProbePoints");
        private static readonly int ProbePointCounterId = Shader.PropertyToID("_RainSplashProbePointCounter");
        private static readonly int EffectScaleId = Shader.PropertyToID("_RainSplashEffectScale");
        private static readonly int EffectNormalOffsetId = Shader.PropertyToID("_RainSplashEffectNormalOffset");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void OnEnable()
        {
            s_Instances.Add(this);
            EnsureResources();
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

        private int _currentProbeBufferCount;

        private void EnsureProbeBufferForCamera(Camera cam)
        {
            int probeWidth = Mathf.CeilToInt(cam.pixelWidth / (float)probeStride);
            int probeHeight = Mathf.CeilToInt(cam.pixelHeight / (float)probeStride);
            int required = Mathf.Clamp(probeWidth * probeHeight, 1024, maxProbePoints);

            if (_probePoints != null && _probePoints.count == required)
                return;

            _probePoints?.Release();
            _probePoints = new ComputeBuffer(required, ProbePointStride, ComputeBufferType.Structured);
            _currentProbeBufferCount = required;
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
        }

        private void ReleaseResources()
        {
            _probePoints?.Release();
            _probePoints = null;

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
        }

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
            EnsureProbeBufferForCamera(cam);
            if (!IsReady())
            {
                LogDiagnostic("RainSplashGpuDrivenSystem is not ready. Assign a valid ComputeShader.");
                return;
            }

            DispatchBlindProbe(cmd, cam, depthTexture, normalsTexture, normalEncodingMode);
            DrawProbeEffects(cmd);
        }

        private bool IsReady()
        {
            return rainSplashCompute != null &&
                   _probePoints != null &&
                   _probePointCounter != null &&
                   _drawArgs != null;
        }

        private void DispatchBlindProbe(CommandBuffer cmd, Camera cam, RTHandle depthTexture, RTHandle normalsTexture, int normalEncodingMode)
        {
            Texture rainDirDepthTexture = Shader.GetGlobalTexture(RainDirDepthTexId);
            Vector4 rainDirDepthParams = Shader.GetGlobalVector(RainDirDepthParamsId);
            bool hasRainDirDepth = rainDirDepthTexture != null && rainDirDepthParams.z > 0.5f;

            _probePointCounter.SetData(new uint[] { 0u });
            cmd.SetGlobalBuffer(ProbePointsId, _probePoints);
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
            rainSplashCompute.SetInt("_MaxProbePoints", _currentProbeBufferCount);
            rainSplashCompute.SetFloat("_MinUpDot", minUpDot);
            rainSplashCompute.SetFloat("_MaxProbeDistance", maxProbeDistance);
            rainSplashCompute.SetFloat("_RainDirDepthTolerance", rainDirDepthTolerance);
            rainSplashCompute.SetFloat("_DistanceDensityCompensation", distanceDensityCompensation);
            rainSplashCompute.SetFloat("_DistanceDensityRefDist", distanceDensityRefDist);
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
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBlindProbe, ProbePointsId, _probePoints);
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBlindProbe, ProbePointCounterId, _probePointCounter);
            cmd.DispatchCompute(rainSplashCompute, _kernelBlindProbe, groupX, groupY, 1);
        }

        private void DrawProbeEffects(CommandBuffer cmd)
        {
            if (_drawArgs == null)
                return;

            bool drewAnything = false;
            if (probeEffectMesh != null && probeEffectMaterial != null)
            {
                DrawSingleProbeEffect(cmd, probeEffectMesh, probeEffectMaterial, probeEffectScale, probeEffectNormalOffset, false);
                drewAnything = true;
            }

            if (enableDebugProbeVisualization)
            {
                EnsureDebugVisualizationResources();
                if (_debugProbeMesh != null && _debugProbeMaterial != null)
                {
                    DrawSingleProbeEffect(cmd, _debugProbeMesh, _debugProbeMaterial, debugProbeScale, debugProbeNormalOffset, true);
                    drewAnything = true;
                }
            }

            if (!drewAnything)
                ResetDrawArgs();
        }

        private void ResetDrawArgs()
        {
            if (_drawArgs == null)
                return;

            _drawArgs.SetData(new uint[] { 0u, 0u, 0u, 0u, 0u });
        }

        private void DrawSingleProbeEffect(CommandBuffer cmd, Mesh drawMesh, Material drawMaterial, Vector3 drawScale, float drawNormalOffset, bool isDebugDraw)
        {
            if (drawMesh == null || drawMaterial == null)
                return;

            if (!drawMaterial.enableInstancing)
            {
                drawMaterial.enableInstancing = true;
                LogDiagnostic($"Enabled GPU Instancing on probe effect material '{drawMaterial.name}'.");
            }

            rainSplashCompute.SetInt("_MeshIndexCount", (int)drawMesh.GetIndexCount(0));
            rainSplashCompute.SetInt("_MeshIndexStart", (int)drawMesh.GetIndexStart(0));
            rainSplashCompute.SetInt("_MeshBaseVertex", (int)drawMesh.GetBaseVertex(0));
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBuildDrawArgs, ProbePointCounterId, _probePointCounter);
            cmd.SetComputeBufferParam(rainSplashCompute, _kernelBuildDrawArgs, "_RainSplashProbeDrawArgs", _drawArgs);
            cmd.DispatchCompute(rainSplashCompute, _kernelBuildDrawArgs, 1, 1, 1);

            _effectPropertyBlock.Clear();
            _effectPropertyBlock.SetBuffer(ProbePointsId, _probePoints);
            _effectPropertyBlock.SetVector(EffectScaleId, new Vector4(drawScale.x, drawScale.y, drawScale.z, 1f));
            _effectPropertyBlock.SetFloat(EffectNormalOffsetId, drawNormalOffset);
            if (isDebugDraw)
                _effectPropertyBlock.SetColor(BaseColorId, debugProbeColor);

            cmd.DrawMeshInstancedIndirect(drawMesh, 0, drawMaterial, 0, _drawArgs, 0, _effectPropertyBlock);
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
