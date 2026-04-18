using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;
using UnityEngine.VFX;

namespace GlobalWindSystem
{
    /// <summary>
    /// 3D 体积风场模拟管理器
    /// 管线：Inheritance → Injection → Diffusion → Advection → Export
    /// 最终输出 _GlobalWindVolume3D 全局纹理供植被 Shader 采样
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [ExecuteAlways]
    public class GlobalWind3D : MonoBehaviour
    {
        [Header("Compute Shaders")]
        public ComputeShader csWindInheritance;
        public ComputeShader csInjectWindDirectionAndIntensity;
        public ComputeShader csWindDiffusion;
        [FormerlySerializedAs("csWindPropagation")] 
        public ComputeShader csWindAdvection;
        public ComputeShader csIntToHalfExport;

        private LocalKeyword _windExportFunctionNoise;
        private LocalKeyword _windExportTextureNoise;

        [Header("Volume Settings")]
        [SerializeField] private Transform windCenterTransform;
        [SerializeField] private Vector3 centerVolumePosition = Vector3.zero;
        private Vector3 _centerVolumePositionLastFrame = Vector3.zero;
        private Vector3 _deltaVolumePositionThisFrame = Vector3.zero;
        [SerializeField] private float sizePerVoxel = 1.0f;

        [Header("Wind Diffusion")]
        [SerializeField] private bool diffusionEnabled = true;
        [SerializeField] private float diffusionIntensity = .5f;
        [SerializeField] private int windDiffusionIteration = 5;
        
        [Header("Wind Advection")]
        [SerializeField] private bool advectionEnabled = true;
        [Range(0.01f, 0.99f), SerializeField] private float windAdvectionAttenuationStrength;
        [Min(0.000001f), SerializeField] private float windAdvectionIntensity = 1f;
        [Min(0.01f), SerializeField] private float propagationIntensityThreshold;

        [Header("Ambient Wind")]
        [Tooltip("环境风方向（世界空间），例如 (1,0,0) 表示东风")]
        [SerializeField] private Vector3 ambientWindDirection = new Vector3(1, 0, 0);
        [Tooltip("环境风强度/速度（m/s）")]
        [Min(0f), SerializeField] private float ambientWindStrength = 1.0f;
        [SerializeField] private float noiseWindIntensity = 1.0f;
        [SerializeField] private Vector3 noiseWindScrollDirection = Vector3.one;
        [SerializeField] private float noiseWindScrollSpeed = 1;
        [SerializeField] private bool textureNoise = false;
        [SerializeField] private Texture2D textureNoise2D;
        [SerializeField] private Vector3 noisePositionFrequency = Vector3.one;

        [Header("VFX Graph Support")]
        [SerializeField] private VisualEffect vfxSubGraphSampleGlobalWind;

        [Header("Debug")]
        [FormerlySerializedAs("debug")] 
        [SerializeField] private bool debug3DScene = false;
        [SerializeField, Range(1, 8)] private int debugSkipStep = 2;
        private Mesh _debugArrowMesh;
        private Material _debugMaterial;
        private int _debugInstanceCount;
        private int _cachedInstanceCount = -1;
        private int _cachedSkipStep = -1;
        private ComputeBuffer _debugHandlePositionBuffer;
        private ComputeBuffer _debugArgsBuffer;
        private uint[] args = new uint[5] { 0, 0, 0, 0, 0 };
        private bool _initialized3DDebugScene = false;
        private const string DebugShaderName = "Custom/Debug/Debug_Global_Wind_3D";

        private readonly Vector3Int _windInheritanceNumThreads = new Vector3Int(8, 4, 8);
        private readonly Vector3Int _windInjectionNumThreads = new Vector3Int(8, 4, 8);
        private readonly Vector3Int _windDiffusionNumThreads = new Vector3Int(8, 4, 8);
        private readonly Vector3Int _windAdvectionNumThreads = new Vector3Int(8, 4, 8);
        private readonly Vector3Int _windExportNumThreads = new Vector3Int(8, 4, 8);

        private bool _betaIsTarget = false;
        private RenderTexture _windVolumeHalf16;
        private RenderTexture _windVolumeSInt32RAlpha;
        private RenderTexture _windVolumeSInt32GAlpha;
        private RenderTexture _windVolumeSInt32BAlpha;
        private RenderTexture _windVolumeSInt32RBeta;
        private RenderTexture _windVolumeSInt32GBeta;
        private RenderTexture _windVolumeSInt32BBeta;
        
        private static readonly Vector3Int VolumeResolution = new Vector3Int(32, 16, 32);
        private Vector3 VolumeResolutionMinusOne => VolumeResolution - new Vector3Int(1, 1, 1);

        // Profiling
        private static readonly ProfilingSampler WindInheritanceProfilingSampler = new ProfilingSampler("GlobalWind3D.Inheritance");
        private static readonly ProfilingSampler WindInjectionProfilingSampler = new ProfilingSampler("GlobalWind3D.Injection");
        private static readonly ProfilingSampler WindDiffusionProfilingSampler = new ProfilingSampler("GlobalWind3D.Diffusion");
        private static readonly ProfilingSampler WindAdvectionProfilingSampler = new ProfilingSampler("GlobalWind3D.Advection");
        private static readonly ProfilingSampler WindExportProfilingSampler = new ProfilingSampler("GlobalWind3D.Export");

        #region Wind Shape Params

        public struct BoxWindParams
        {
            public uint calculationType;
            public uint calculationBufferIndex;
            public Vector3 extendsLocal;
            public Matrix4x4 worldToLocalMatrix;
        }
        private BoxWindParams[] _boxWindParams;
        private ComputeBuffer _boxWindParamsBuffer;
        
        public struct CylinderWindParams
        {
            public uint calculationType;
            public uint calculationBufferIndex;
            public Vector2 extends;
            public Matrix4x4 worldToLocalMatrix;
        }
        private CylinderWindParams[] _cylinderWindParams;
        private ComputeBuffer _cylinderWindParamsBuffer;
        
        public struct SphereWindParams
        {
            public uint calculationType;
            public uint calculationBufferIndex;
            public Vector3 centerWorldSpace;
            public float extendSquared;
        }
        private SphereWindParams[] _sphereWindParams;
        private ComputeBuffer _sphereWindParamsBuffer;

        #endregion

        #region Wind Calculation Type Params

        public struct FixedCalculationParams
        {
            public Vector3 fixedWindVelocityWorldSpace;
        }
        private FixedCalculationParams[] _fixedCalculationParams;
        private ComputeBuffer _fixedCalculationParamsBuffer;
        
        public struct PointBasedCalculationParams
        {
            public Vector4 pointBasedWindCalculationDataAlpha;
            public float distanceDecayInfluence;
        }
        private PointBasedCalculationParams[] _pointBasedCalculationParams;
        private ComputeBuffer _pointBasedCalculationParamsBuffer;
        
        public struct AxisBasedCalculationParams
        {
            public Vector4 axisBasedWindCalculationDataAlpha;
            public Vector4 axisBasedWindCalculationDataBeta;
        }
        private AxisBasedCalculationParams[] _axisBasedCalculationParams;
        private ComputeBuffer _axisBasedCalculationParamsBuffer;

        private uint _fixedCalculationTypeIndex = 0;
        private uint _pointBasedCalculationTypeIndex = 0;
        private uint _axisBasedCalculationTypeIndex = 0;
        
        #endregion

        private ComputeBuffer _dummyComputeBuffer;

        private void OnEnable()
        {
            ValidateInput();
            CheckIfNeedToInitResources();
            SetupWindConstantUniforms();
            
            if (vfxSubGraphSampleGlobalWind)
                vfxSubGraphSampleGlobalWind.SetTexture("GlobalWindTex3D", _windVolumeHalf16);

            RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;

            _debugArgsBuffer = new ComputeBuffer(1, args.Length * sizeof(uint), ComputeBufferType.IndirectArguments);
            if (debug3DScene)
                UpdateDebugBuffers3DScene();

#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaved += OnSceneSaved;
#endif
        }

        private void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaved -= OnSceneSaved;
#endif
            CleanUp();
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaved -= OnSceneSaved;
#endif
            CleanUp();
        }

#if UNITY_EDITOR
        private void OnSceneSaved(UnityEngine.SceneManagement.Scene scene)
        {
            OnDisable();
            OnEnable();
        }
#endif

        private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera currentCamera)
        {
            _centerVolumePositionLastFrame = centerVolumePosition;
            if (windCenterTransform)
                centerVolumePosition = windCenterTransform.position;
            _deltaVolumePositionThisFrame = centerVolumePosition - _centerVolumePositionLastFrame;
            
            var cmd = CommandBufferPool.Get();
            cmd.Clear();
            
            SetUpWindVariantUniforms(cmd);
            
            using (new ProfilingScope(cmd, WindInheritanceProfilingSampler))
            {
                // WindInheritance(cmd); // 暂未启用
            }
            
            using (new ProfilingScope(cmd, WindInjectionProfilingSampler))
            {
                WindInjection(cmd);   
            }

            using (new ProfilingScope(cmd, WindDiffusionProfilingSampler))
            {
                if (diffusionEnabled)
                    WindDiffusion(cmd);
            }

            using (new ProfilingScope(cmd, WindAdvectionProfilingSampler))
            {
                if (advectionEnabled)
                    WindAdvection(cmd);
            }

            using (new ProfilingScope(cmd, WindExportProfilingSampler))
            {
                WindExport(cmd);
            }

            cmd.SetGlobalTexture("_GlobalWindVolume3D", _windVolumeHalf16);
            context.ExecuteCommandBuffer(cmd);
            cmd.Release();
        }

        private void Update()
        {
            if (debug3DScene)
                Debug3DSceneDisplay();
        }

        private void ValidateInput() { }

        private void CleanUp()
        {
            _fixedCalculationTypeIndex = 0;
            _pointBasedCalculationTypeIndex = 0;
            _axisBasedCalculationTypeIndex = 0;

            DestroyImmediate(_windVolumeHalf16);
            DestroyImmediate(_windVolumeSInt32RAlpha);
            DestroyImmediate(_windVolumeSInt32GAlpha);
            DestroyImmediate(_windVolumeSInt32BAlpha);
            DestroyImmediate(_windVolumeSInt32RBeta);
            DestroyImmediate(_windVolumeSInt32GBeta);
            DestroyImmediate(_windVolumeSInt32BBeta);
            
            ReleaseComputeBuffer(ref _dummyComputeBuffer);
            ReleaseComputeBuffer(ref _boxWindParamsBuffer);
            ReleaseComputeBuffer(ref _sphereWindParamsBuffer);
            ReleaseComputeBuffer(ref _cylinderWindParamsBuffer);
            ReleaseComputeBuffer(ref _fixedCalculationParamsBuffer);
            ReleaseComputeBuffer(ref _pointBasedCalculationParamsBuffer);
            ReleaseComputeBuffer(ref _axisBasedCalculationParamsBuffer);
            
            _windVolumeHalf16 = null;
            _windVolumeSInt32RAlpha = null;
            _windVolumeSInt32GAlpha = null;
            _windVolumeSInt32BAlpha = null;
            _windVolumeSInt32RBeta = null;
            _windVolumeSInt32GBeta = null;
            _windVolumeSInt32BBeta = null;
            
            _initialized3DDebugScene = false;
            ReleaseComputeBuffer(ref _debugHandlePositionBuffer);
            ReleaseComputeBuffer(ref _debugArgsBuffer);
            
            if (_debugArrowMesh != null) { DestroyImmediate(_debugArrowMesh); _debugArrowMesh = null; }
            if (_debugMaterial != null) { DestroyImmediate(_debugMaterial); _debugMaterial = null; }
        }

        #region Wind Inheritance

        private void SetUpForWindInheritance(int kernel, CommandBuffer cmd)
        {
            ValidateInput();
            CheckIfNeedToInitResources();

            if (_betaIsTarget)
            {
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DXFrom", _windVolumeSInt32RAlpha);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DYFrom", _windVolumeSInt32GAlpha);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DZFrom", _windVolumeSInt32BAlpha);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DXTo", _windVolumeSInt32RBeta);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DYTo", _windVolumeSInt32GBeta);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DZTo", _windVolumeSInt32BBeta);
                _betaIsTarget = !_betaIsTarget;
            }
            else
            {
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DXFrom", _windVolumeSInt32RBeta);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DYFrom", _windVolumeSInt32GBeta);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DZFrom", _windVolumeSInt32BBeta);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DXTo", _windVolumeSInt32RAlpha);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DYTo", _windVolumeSInt32GAlpha);
                cmd.SetComputeTextureParam(csWindInheritance, kernel, "_GlobalWindVolume3DZTo", _windVolumeSInt32BAlpha);
                _betaIsTarget = !_betaIsTarget;
            }
            cmd.SetComputeVectorParam(csWindInheritance, "_DeltaWindCenterPosition", _deltaVolumePositionThisFrame);
            Vector3 windVolumeSizeXYZ = (Vector3)VolumeResolution * sizePerVoxel;
            cmd.SetComputeVectorParam(csWindInheritance, "_WindVolumeSizeXYZ", windVolumeSizeXYZ);
        }

        private void WindInheritance(CommandBuffer cmd)
        {
            int kernel = csWindInheritance.FindKernel("CSMain");
            SetUpForWindInheritance(kernel, cmd);
            cmd.DispatchCompute(csWindInheritance, kernel, 
                VolumeResolution.x / _windInheritanceNumThreads.x,
                VolumeResolution.y / _windInheritanceNumThreads.y,
                VolumeResolution.z / _windInheritanceNumThreads.z);
        }

        #endregion

        #region Wind Injection

        private uint RegisterNewWindCalculationType(WindContributorObject windContributorObject)
        {
            uint bufferIndexIdentifier = 0;
            int count = Mathf.Max(1, WindContributorManager.GetWindCalculationTypeCount(windContributorObject.CalculationType));

            switch (windContributorObject.CalculationType)
            {
                case BaseWindContributor.WindCalculationType.Fixed:
                    if (_fixedCalculationParams == null || _fixedCalculationParams.Length != count)
                    {
                        _fixedCalculationTypeIndex = 0;
                        _fixedCalculationParams = new FixedCalculationParams[count];
                    }
                    _fixedCalculationParams[_fixedCalculationTypeIndex].fixedWindVelocityWorldSpace =
                        windContributorObject.FixedWindVelocityWorldSpace * windContributorObject.intensityMult;
                    bufferIndexIdentifier = _fixedCalculationTypeIndex;
                    _fixedCalculationTypeIndex++;
                    break;
                case BaseWindContributor.WindCalculationType.Point:
                    if (_pointBasedCalculationParams == null || _pointBasedCalculationParams.Length != count)
                    {
                        _pointBasedCalculationTypeIndex = 0;
                        _pointBasedCalculationParams = new PointBasedCalculationParams[count];
                    }
                    var pointData = windContributorObject.PointBaseWindCalculationDataAlpha;
                    pointData.w *= windContributorObject.intensityMult;
                    _pointBasedCalculationParams[_pointBasedCalculationTypeIndex].pointBasedWindCalculationDataAlpha = pointData;
                    _pointBasedCalculationParams[_pointBasedCalculationTypeIndex].distanceDecayInfluence =
                        windContributorObject.PointBasedDistanceDecayInfluence;
                    bufferIndexIdentifier = _pointBasedCalculationTypeIndex;
                    _pointBasedCalculationTypeIndex++;
                    break;
                case BaseWindContributor.WindCalculationType.AxisVortex:
                    if (_axisBasedCalculationParams == null || _axisBasedCalculationParams.Length != count)
                    {
                        _axisBasedCalculationTypeIndex = 0;
                        _axisBasedCalculationParams = new AxisBasedCalculationParams[count];
                    }
                    _axisBasedCalculationParams[_axisBasedCalculationTypeIndex].axisBasedWindCalculationDataAlpha =
                        windContributorObject.AxisBaseWindCalculationDataAlpha;
                    var axisBeta = windContributorObject.AxisBaseWindCalculationDataBeta;
                    axisBeta.w *= windContributorObject.intensityMult;
                    _axisBasedCalculationParams[_axisBasedCalculationTypeIndex].axisBasedWindCalculationDataBeta = axisBeta;
                    bufferIndexIdentifier = _axisBasedCalculationTypeIndex;
                    _axisBasedCalculationTypeIndex++;
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
            
            return bufferIndexIdentifier;
        }

        private void UploadCalculationTypeBuffers(int kernel, CommandBuffer cmd)
        {
            UploadSingleCalculationBuffer<FixedCalculationParams>(
                kernel, cmd, BaseWindContributor.WindCalculationType.Fixed,
                ref _fixedCalculationParamsBuffer, _fixedCalculationParams, "_fixedCalculationParams");

            UploadSingleCalculationBuffer<PointBasedCalculationParams>(
                kernel, cmd, BaseWindContributor.WindCalculationType.Point,
                ref _pointBasedCalculationParamsBuffer, _pointBasedCalculationParams, "_pointBasedCalculationParams");

            UploadSingleCalculationBuffer<AxisBasedCalculationParams>(
                kernel, cmd, BaseWindContributor.WindCalculationType.AxisVortex,
                ref _axisBasedCalculationParamsBuffer, _axisBasedCalculationParams, "_axisBasedCalculationParams");
        }

        private void UploadSingleCalculationBuffer<T>(int kernel, CommandBuffer cmd,
            BaseWindContributor.WindCalculationType calcType,
            ref ComputeBuffer buffer, Array paramsArray, string shaderName) where T : struct
        {
            int count = WindContributorManager.GetWindCalculationTypeCount(calcType);
            if (buffer == null || (count != buffer.count && count > 0))
                CheckIfNeedToCreateComputeBuffer(ref buffer, count, Marshal.SizeOf(typeof(T)));

            if (paramsArray != null && paramsArray.Length > 0 && count > 0)
            {
                cmd.SetBufferData(buffer, paramsArray);
                cmd.SetComputeBufferParam(csInjectWindDirectionAndIntensity, kernel, shaderName, buffer);
            }
            else
            {
                cmd.SetComputeBufferParam(csInjectWindDirectionAndIntensity, kernel, shaderName, _dummyComputeBuffer);
            }
        }

        private void SetUpShapeWindComputeBuffers<TParams>(int kernel, CommandBuffer cmd,
            BaseWindContributor.WindContributorShape shape,
            ref TParams[] paramsArray, ref ComputeBuffer buffer, string bufferName, string countName,
            Func<WindContributorObject, int, TParams> fillFunc) where TParams : struct
        {
            int currentCount = WindContributorManager.GetWindShapeCount(shape);
            if (currentCount == 0)
            {
                csInjectWindDirectionAndIntensity.SetBuffer(kernel, bufferName, _dummyComputeBuffer);
                return;
            }

            if (paramsArray == null || paramsArray.Length != currentCount)
                paramsArray = new TParams[currentCount];

            int existingCount = 0;
            var windContributors = WindContributorManager.Get();
            foreach (var obj in windContributors)
            {
                if (obj == null || obj.Shape != shape || !obj.IsOn)
                    continue;
                paramsArray[existingCount] = fillFunc(obj, existingCount);
                existingCount++;
            }

            if (existingCount == 0)
            {
                csInjectWindDirectionAndIntensity.SetInt(countName, 0);
                csInjectWindDirectionAndIntensity.SetBuffer(kernel, bufferName, _dummyComputeBuffer);
                return;
            }

            if (buffer == null || existingCount != buffer.count)
                CheckIfNeedToCreateComputeBuffer(ref buffer, existingCount, Marshal.SizeOf(typeof(TParams)));

            csInjectWindDirectionAndIntensity.SetInt(countName, existingCount);
            cmd.SetBufferData(buffer, paramsArray);
            cmd.SetComputeBufferParam(csInjectWindDirectionAndIntensity, kernel, bufferName, buffer);
        }

        private void SetUpForWindInjection(int kernel, CommandBuffer cmd)
        {
            ValidateInput();
            CheckIfNeedToInitResources();
            
            // Box — sizeMult 缩放 extends
            SetUpShapeWindComputeBuffers(kernel, cmd,
                BaseWindContributor.WindContributorShape.Box,
                ref _boxWindParams, ref _boxWindParamsBuffer, "_boxWindContributors", "_boxWindCount",
                (obj, _) => new BoxWindParams
                {
                    extendsLocal = obj.BoxWindLocalExtends * obj.sizeMult,
                    worldToLocalMatrix = obj.WindTransformWorldToLocal,
                    calculationType = (uint)obj.CalculationType,
                    calculationBufferIndex = RegisterNewWindCalculationType(obj)
                });

            // Sphere — sizeMult 缩放半径（面积 = r²，所以 extendSquared *= sizeMult²）
            SetUpShapeWindComputeBuffers(kernel, cmd,
                BaseWindContributor.WindContributorShape.Sphere,
                ref _sphereWindParams, ref _sphereWindParamsBuffer, "_sphereWindContributors", "_sphereWindCount",
                (obj, _) => new SphereWindParams
                {
                    extendSquared = obj.SphereWindExtendSquared * obj.sizeMult * obj.sizeMult,
                    centerWorldSpace = obj.WindCenter,
                    calculationType = (uint)obj.CalculationType,
                    calculationBufferIndex = RegisterNewWindCalculationType(obj)
                });

            // Cylinder — sizeMult 缩放半径和高度
            SetUpShapeWindComputeBuffers(kernel, cmd,
                BaseWindContributor.WindContributorShape.Cylinder,
                ref _cylinderWindParams, ref _cylinderWindParamsBuffer, "_cylinderWindContributors", "_cylinderWindCount",
                (obj, _) =>
                {
                    var ext = obj.CylinderWindLocalExtendsRadiusSquared;
                    float sm = obj.sizeMult;
                    return new CylinderWindParams
                    {
                        extends = new Vector2(ext.x * sm * sm, ext.y * sm),
                        worldToLocalMatrix = obj.WindTransformWorldToLocal,
                        calculationType = (uint)obj.CalculationType,
                        calculationBufferIndex = RegisterNewWindCalculationType(obj)
                    };
                });

            UploadCalculationTypeBuffers(kernel, cmd);
            
            if (_betaIsTarget)
            {
                cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, kernel, "_GlobalWindVolume3DX", _windVolumeSInt32RAlpha);
                cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, kernel, "_GlobalWindVolume3DY", _windVolumeSInt32GAlpha);
                cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, kernel, "_GlobalWindVolume3DZ", _windVolumeSInt32BAlpha);
            }
            else
            {
                cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, kernel, "_GlobalWindVolume3DX", _windVolumeSInt32RBeta);
                cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, kernel, "_GlobalWindVolume3DY", _windVolumeSInt32GBeta);
                cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, kernel, "_GlobalWindVolume3DZ", _windVolumeSInt32BBeta);
            }
            
            _fixedCalculationTypeIndex = 0;
            _pointBasedCalculationTypeIndex = 0;
            _axisBasedCalculationTypeIndex = 0;
        }

        private void WindInjection(CommandBuffer cmd)
        {
            int kernel = csInjectWindDirectionAndIntensity.FindKernel("CSMain");
            SetUpForWindInjection(kernel, cmd);
            cmd.DispatchCompute(csInjectWindDirectionAndIntensity, kernel, 
                VolumeResolution.x / _windInjectionNumThreads.x,
                VolumeResolution.y / _windInjectionNumThreads.y,
                VolumeResolution.z / _windInjectionNumThreads.z);
        }

        #endregion

        #region Wind Diffusion

        private const float DiffusionFixedDt = 1f / 60f;

        private void SetUpForWindDiffusion(CommandBuffer cmd)
        {
            float alpha = DiffusionFixedDt * diffusionIntensity;
            cmd.SetComputeFloatParam(csWindDiffusion, "_DiffusionAlpha", alpha);
            cmd.SetComputeIntParams(csWindDiffusion, "_WindVolumeTextureSize",
                new int[]{ VolumeResolution.x, VolumeResolution.y, VolumeResolution.z });
        }

        private void WindDiffusion(CommandBuffer cmd)
        {
            int kernelX = csWindDiffusion.FindKernel("DiffusionX");
            int kernelY = csWindDiffusion.FindKernel("DiffusionY");
            int kernelZ = csWindDiffusion.FindKernel("DiffusionZ");
            
            SetUpForWindDiffusion(cmd);

            int gx = VolumeResolution.x / _windDiffusionNumThreads.x;
            int gy = VolumeResolution.y / _windDiffusionNumThreads.y;
            int gz = VolumeResolution.z / _windDiffusionNumThreads.z;

            // 3 个分量完全独立：各自操作不同纹理对，GPU 可交替调度填补 write stall
            // 同一迭代内共用 source/target，全部 dispatch 完再统一 swap
            for (int i = 0; i < windDiffusionIteration; i++)
            {
                var srcR = _betaIsTarget ? _windVolumeSInt32RAlpha : _windVolumeSInt32RBeta;
                var dstR = _betaIsTarget ? _windVolumeSInt32RBeta  : _windVolumeSInt32RAlpha;
                var srcG = _betaIsTarget ? _windVolumeSInt32GAlpha : _windVolumeSInt32GBeta;
                var dstG = _betaIsTarget ? _windVolumeSInt32GBeta  : _windVolumeSInt32GAlpha;
                var srcB = _betaIsTarget ? _windVolumeSInt32BAlpha : _windVolumeSInt32BBeta;
                var dstB = _betaIsTarget ? _windVolumeSInt32BBeta  : _windVolumeSInt32BAlpha;

                // X 分量：沿 X 轴扩散 vx
                cmd.SetComputeTextureParam(csWindDiffusion, kernelX, "_WindTexturePrevX", srcR);
                cmd.SetComputeTextureParam(csWindDiffusion, kernelX, "_WindTexturePrevPrevX", dstR);
                cmd.DispatchCompute(csWindDiffusion, kernelX, gx, gy, gz);

                // Y 分量：沿 Y 轴扩散 vy（填补 X 的 write stall）
                cmd.SetComputeTextureParam(csWindDiffusion, kernelY, "_WindTexturePrevY", srcG);
                cmd.SetComputeTextureParam(csWindDiffusion, kernelY, "_WindTexturePrevPrevY", dstG);
                cmd.DispatchCompute(csWindDiffusion, kernelY, gx, gy, gz);

                // Z 分量：沿 Z 轴扩散 vz（填补 Y 的 write stall）
                cmd.SetComputeTextureParam(csWindDiffusion, kernelZ, "_WindTexturePrevZ", srcB);
                cmd.SetComputeTextureParam(csWindDiffusion, kernelZ, "_WindTexturePrevPrevZ", dstB);
                cmd.DispatchCompute(csWindDiffusion, kernelZ, gx, gy, gz);

                // 3 个 dispatch 全部完成后统一 swap
                _betaIsTarget = !_betaIsTarget;
            }
        }

        #endregion

        #region Wind Advection

        private void SetUpForWindAdvection(CommandBuffer cmd)
        {
            ValidateInput();
            
            cmd.SetComputeVectorParam(csWindInheritance, "_DeltaWindCenterPosition", _deltaVolumePositionThisFrame);
            cmd.SetComputeIntParams(csWindAdvection, "_WindVolumeTextureSize", new int[]{32, 16, 32});
            cmd.SetComputeFloatParam(csWindAdvection, "_WindVoxelSize", sizePerVoxel);
            cmd.SetComputeFloatParam(csWindAdvection, "_WindAttenuationStrength", windAdvectionAttenuationStrength);
            cmd.SetComputeFloatParam(csWindAdvection, "_WindAdvectionIntensity", windAdvectionIntensity);
            
            if (_betaIsTarget)
            {
                cmd.SetGlobalTexture("_WindTexturePrevX", _windVolumeSInt32RAlpha);
                cmd.SetGlobalTexture("_WindTexturePrevY", _windVolumeSInt32GAlpha);
                cmd.SetGlobalTexture("_WindTexturePrevZ", _windVolumeSInt32BAlpha);
                cmd.SetGlobalTexture("_WindTexturePrevPrevX", _windVolumeSInt32RBeta);
                cmd.SetGlobalTexture("_WindTexturePrevPrevY", _windVolumeSInt32GBeta);
                cmd.SetGlobalTexture("_WindTexturePrevPrevZ", _windVolumeSInt32BBeta);
                _betaIsTarget = !_betaIsTarget;
            }
            else
            {
                cmd.SetGlobalTexture("_WindTexturePrevX", _windVolumeSInt32RBeta);
                cmd.SetGlobalTexture("_WindTexturePrevY", _windVolumeSInt32GBeta);
                cmd.SetGlobalTexture("_WindTexturePrevZ", _windVolumeSInt32BBeta);
                cmd.SetGlobalTexture("_WindTexturePrevPrevX", _windVolumeSInt32RAlpha);
                cmd.SetGlobalTexture("_WindTexturePrevPrevY", _windVolumeSInt32GAlpha);
                cmd.SetGlobalTexture("_WindTexturePrevPrevZ", _windVolumeSInt32BAlpha);
                _betaIsTarget = !_betaIsTarget;
            }
        }

        private void WindAdvection(CommandBuffer cmd)
        {
            int kernelForwardXYZ = csWindAdvection.FindKernel("ForwardAdvectionXYZ");
            int kernelBackwardXYZ = csWindAdvection.FindKernel("BackwardAdvectionXYZ");
            int kernelCleanPrevPrev = csWindAdvection.FindKernel("AdvectionCleanUp");
            
            SetUpForWindAdvection(cmd);

            cmd.DispatchCompute(csWindAdvection, kernelCleanPrevPrev, 
                VolumeResolution.x / _windAdvectionNumThreads.x, 
                VolumeResolution.y / _windAdvectionNumThreads.y, 
                VolumeResolution.z / _windAdvectionNumThreads.z);

            cmd.DispatchCompute(csWindAdvection, kernelForwardXYZ, 
                VolumeResolution.x / _windAdvectionNumThreads.x, 
                VolumeResolution.y / _windAdvectionNumThreads.y, 
                VolumeResolution.z / _windAdvectionNumThreads.z);

            cmd.DispatchCompute(csWindAdvection, kernelBackwardXYZ, 
                VolumeResolution.x / _windAdvectionNumThreads.x, 
                VolumeResolution.y / _windAdvectionNumThreads.y, 
                VolumeResolution.z / _windAdvectionNumThreads.z);
        }

        #endregion

        #region Wind Export

        private void SetUpForWindExport(int kernel, CommandBuffer cmd)
        {
            ValidateInput();

            cmd.SetComputeTextureParam(csIntToHalfExport, kernel, "_WindTextureTarget", _windVolumeHalf16);
            
            if (_betaIsTarget)
            {
                cmd.SetComputeTextureParam(csIntToHalfExport, kernel, "_WindTextureSourceX", _windVolumeSInt32RAlpha);
                cmd.SetComputeTextureParam(csIntToHalfExport, kernel, "_WindTextureSourceY", _windVolumeSInt32GAlpha);
                cmd.SetComputeTextureParam(csIntToHalfExport, kernel, "_WindTextureSourceZ", _windVolumeSInt32BAlpha);
            }
            else
            {
                cmd.SetComputeTextureParam(csIntToHalfExport, kernel, "_WindTextureSourceX", _windVolumeSInt32RBeta);
                cmd.SetComputeTextureParam(csIntToHalfExport, kernel, "_WindTextureSourceY", _windVolumeSInt32GBeta);
                cmd.SetComputeTextureParam(csIntToHalfExport, kernel, "_WindTextureSourceZ", _windVolumeSInt32BBeta);
            }
            
            cmd.SetComputeVectorParam(csIntToHalfExport, "_WindVolumeCenterPosition", centerVolumePosition);
            cmd.SetComputeFloatParam(csIntToHalfExport, "_WindVolumeVoxelSize", sizePerVoxel);
            cmd.SetComputeVectorParam(csIntToHalfExport, "_WindNoisePosFrequency", noisePositionFrequency);
            cmd.SetComputeFloatParam(csIntToHalfExport, "_NoiseWindIntensity", noiseWindIntensity);
            Vector3 normalizedDir = noiseWindScrollDirection.normalized;
            cmd.SetComputeVectorParam(csIntToHalfExport, "_WindNoiseScrollDirAndSpeed",
                new Vector4(normalizedDir.x, normalizedDir.y, normalizedDir.z, noiseWindScrollSpeed));
            
            if (textureNoise)
            {
                cmd.EnableKeyword(csIntToHalfExport, _windExportTextureNoise);
                cmd.DisableKeyword(csIntToHalfExport, _windExportFunctionNoise);
                cmd.SetComputeTextureParam(csIntToHalfExport, kernel, "_Noise", textureNoise2D);
            }
            else
            {
                cmd.EnableKeyword(csIntToHalfExport, _windExportFunctionNoise);
                cmd.DisableKeyword(csIntToHalfExport, _windExportTextureNoise);
            }
        }

        private void WindExport(CommandBuffer cmd)
        {
            int kernel = csIntToHalfExport.FindKernel("CSMain");
            SetUpForWindExport(kernel, cmd);
            cmd.DispatchCompute(csIntToHalfExport, kernel, 
                VolumeResolution.x / _windExportNumThreads.x, 
                VolumeResolution.y / _windExportNumThreads.y, 
                VolumeResolution.z / _windExportNumThreads.z);
        }

        #endregion

        #region Debug

        private static Mesh CreateArrowMesh()
        {
            var mesh = new Mesh { name = "DebugWindTriangle" };
            mesh.vertices = new[]
            {
                new Vector3(0, 1, 0),       // 尖端（风向方向）
                new Vector3(-0.25f, 0, 0),   // 底部左
                new Vector3(0.25f, 0, 0),    // 底部右
                // 背面（双面显示）
                new Vector3(0, 1, 0),
                new Vector3(0.25f, 0, 0),
                new Vector3(-0.25f, 0, 0),
            };
            mesh.triangles = new[] { 0, 1, 2, 3, 4, 5 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void EnsureDebugResources()
        {
            if (_debugArrowMesh == null)
                _debugArrowMesh = CreateArrowMesh();

            if (_debugMaterial == null)
            {
                var shader = Shader.Find(DebugShaderName);
                if (shader == null)
                {
                    Debug.LogWarning($"[GlobalWind3D] Debug shader '{DebugShaderName}' not found.");
                    return;
                }
                _debugMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                _debugMaterial.SetFloat("_BaseSize", 0.5f);
                _debugMaterial.SetFloat("_MaxSpeed", 5f);
            }
        }

        private void UpdateDebugBuffers3DScene()
        {
            if (_initialized3DDebugScene) return;
            
            EnsureDebugResources();
            if (_debugArrowMesh == null || _debugMaterial == null) return;

            int step = Mathf.Max(1, debugSkipStep);
            int countX = Mathf.CeilToInt((float)VolumeResolution.x / step);
            int countY = Mathf.CeilToInt((float)VolumeResolution.y / step);
            int countZ = Mathf.CeilToInt((float)VolumeResolution.z / step);
            _debugInstanceCount = countX * countY * countZ;

            _debugHandlePositionBuffer?.Release();
            _debugHandlePositionBuffer = new ComputeBuffer(_debugInstanceCount, 16);
            Vector4[] positions = new Vector4[_debugInstanceCount];
            int idx = 0;
            for (int x = 0; x < VolumeResolution.x; x += step)
            for (int y = 0; y < VolumeResolution.y; y += step)
            for (int z = 0; z < VolumeResolution.z; z += step)
            {
                positions[idx++] = sizePerVoxel * (new Vector3(x, y, z) - VolumeResolutionMinusOne / 2.0f);
            }
            _debugHandlePositionBuffer.SetData(positions);
            _debugMaterial.SetBuffer("_PositionOffset", _debugHandlePositionBuffer);

            args[0] = _debugArrowMesh.GetIndexCount(0);
            args[1] = (uint)_debugInstanceCount;
            args[2] = _debugArrowMesh.GetIndexStart(0);
            args[3] = _debugArrowMesh.GetBaseVertex(0);
            _debugArgsBuffer.SetData(args);

            _cachedInstanceCount = _debugInstanceCount;
            _cachedSkipStep = step;
            _initialized3DDebugScene = true;
        }

        private void Debug3DSceneDisplay()
        {
            if (!_initialized3DDebugScene) { UpdateDebugBuffers3DScene(); return; }
            if (_debugArrowMesh == null || _debugMaterial == null) return;
            
            if (_cachedSkipStep != Mathf.Max(1, debugSkipStep))
            {
                _initialized3DDebugScene = false;
                UpdateDebugBuffers3DScene();
            }

            Graphics.DrawMeshInstancedIndirect(_debugArrowMesh, 0, _debugMaterial,
                new Bounds(centerVolumePosition,
                    new Vector3(VolumeResolution.x, VolumeResolution.y, VolumeResolution.z) * (sizePerVoxel + 0.1f)),
                _debugArgsBuffer);
        }

        #endregion

        #region Utility

        private void SetupWindConstantUniforms()
        {
            Shader.SetGlobalFloat("_WindVolumeVoxelSize", sizePerVoxel);
        }

        private void ClearInt32Volumes(CommandBuffer cmd, RenderTexture x, RenderTexture y, RenderTexture z)
        {
            int clearKernel = csInjectWindDirectionAndIntensity.FindKernel("CSClear");
            cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, clearKernel, "_GlobalWindVolume3DX", x);
            cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, clearKernel, "_GlobalWindVolume3DY", y);
            cmd.SetComputeTextureParam(csInjectWindDirectionAndIntensity, clearKernel, "_GlobalWindVolume3DZ", z);
            cmd.DispatchCompute(csInjectWindDirectionAndIntensity, clearKernel,
                VolumeResolution.x / _windInjectionNumThreads.x,
                VolumeResolution.y / _windInjectionNumThreads.y,
                VolumeResolution.z / _windInjectionNumThreads.z);
        }

        private void SetUpWindVariantUniforms(CommandBuffer cmd)
        {
            cmd.SetGlobalVector("_WindVolumeCenterPosition", centerVolumePosition);

            // StaticWind: 在采样端与 DynamicWind 叠加 (God of War GDC 架构)
            Vector3 dir = ambientWindDirection.sqrMagnitude > 0.001f ? ambientWindDirection.normalized : Vector3.right;
            cmd.SetGlobalVector("_StaticWind", new Vector4(dir.x, dir.y, dir.z, ambientWindStrength));
        }

        private void CheckIfNeedToInitResources()
        {
            _windExportFunctionNoise = new LocalKeyword(csIntToHalfExport, "FUNCTION_NOISE");
            _windExportTextureNoise = new LocalKeyword(csIntToHalfExport, "TEXTURE_NOISE");
            
            CheckIfNeedToInitHalfVolume(ref _windVolumeHalf16);
            CheckIfNeedToInitInt32Volume(ref _windVolumeSInt32RAlpha);
            CheckIfNeedToInitInt32Volume(ref _windVolumeSInt32GAlpha);
            CheckIfNeedToInitInt32Volume(ref _windVolumeSInt32BAlpha);
            CheckIfNeedToInitInt32Volume(ref _windVolumeSInt32RBeta);
            CheckIfNeedToInitInt32Volume(ref _windVolumeSInt32GBeta);
            CheckIfNeedToInitInt32Volume(ref _windVolumeSInt32BBeta);

            int fixedCount = 0, pointCount = 0, axisCount = 0;
            int boxCount = 0, sphereCount = 0, cylinderCount = 0;

            foreach (var obj in WindContributorManager.Get())
            {
                if (obj == null || !obj.IsOn) continue;
                switch (obj.Shape)
                {
                    case BaseWindContributor.WindContributorShape.Box: boxCount++; break;
                    case BaseWindContributor.WindContributorShape.Sphere: sphereCount++; break;
                    case BaseWindContributor.WindContributorShape.Cylinder: cylinderCount++; break;
                }
                switch (obj.CalculationType)
                {
                    case BaseWindContributor.WindCalculationType.Fixed: fixedCount++; break;
                    case BaseWindContributor.WindCalculationType.Point: pointCount++; break;
                    case BaseWindContributor.WindCalculationType.AxisVortex: axisCount++; break;
                }
            }

            CheckIfNeedToCreateComputeBuffer(ref _boxWindParamsBuffer, boxCount, Marshal.SizeOf(typeof(BoxWindParams)));
            CheckIfNeedToCreateComputeBuffer(ref _cylinderWindParamsBuffer, cylinderCount, Marshal.SizeOf(typeof(CylinderWindParams)));
            CheckIfNeedToCreateComputeBuffer(ref _sphereWindParamsBuffer, sphereCount, Marshal.SizeOf(typeof(SphereWindParams)));
            CheckIfNeedToCreateComputeBuffer(ref _fixedCalculationParamsBuffer, fixedCount, Marshal.SizeOf(typeof(FixedCalculationParams)));
            CheckIfNeedToCreateComputeBuffer(ref _pointBasedCalculationParamsBuffer, pointCount, Marshal.SizeOf(typeof(PointBasedCalculationParams)));
            CheckIfNeedToCreateComputeBuffer(ref _axisBasedCalculationParamsBuffer, axisCount, Marshal.SizeOf(typeof(AxisBasedCalculationParams)));
            CheckIfNeedToCreateComputeBuffer(ref _dummyComputeBuffer, 1, 4);
        }

        private void CheckIfNeedToInitHalfVolume(ref RenderTexture volume)
        {
            if (volume) return;
            volume = new RenderTexture(VolumeResolution.x, VolumeResolution.y, 0, RenderTextureFormat.ARGBHalf)
            {
                volumeDepth = VolumeResolution.z,
                dimension = UnityEngine.Rendering.TextureDimension.Tex3D,
                enableRandomWrite = true
            };
            volume.Create();
        }

        private void CheckIfNeedToInitInt32Volume(ref RenderTexture volume)
        {
            if (volume) return;
            volume = new RenderTexture(VolumeResolution.x, VolumeResolution.y, 0, RenderTextureFormat.RInt)
            {
                volumeDepth = VolumeResolution.z,
                dimension = UnityEngine.Rendering.TextureDimension.Tex3D,
                enableRandomWrite = true
            };
            volume.Create();
        }

        private void CheckIfNeedToCreateComputeBuffer(ref ComputeBuffer buffer, int count, int stride)
        {
            if (buffer != null && buffer.count == count) return;
            buffer?.Release();
            buffer = null;
            if (count <= 0) return;
            buffer = new ComputeBuffer(count, stride);
        }
        
        private void ReleaseComputeBuffer(ref ComputeBuffer buffer)
        {
            buffer?.Release();
            buffer = null;
        }

        #endregion
    }
}
