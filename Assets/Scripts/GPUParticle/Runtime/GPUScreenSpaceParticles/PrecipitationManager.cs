using System;
using System.Collections;
using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GPUScreenSpaceParticles
{
/// <summary>
/// 在相机渲染前绘制雨雪，以便在开启 3D 全局风时，晚于 GlobalWind3D 绑定 _GlobalWindVolume3D 再采样。
/// </summary>
[RequireComponent(typeof(GridHandler3D))]
[DefaultExecutionOrder(100)]
[ExecuteInEditMode]
public class PrecipitationManager : MonoBehaviour
{
    [System.Serializable] public class EnvironmentParticlesSettings
    {
        [Range(0, 1)] public float amount = 1.0f;
        public Color color = Color.white;

        [Tooltip("Alpha = variation amount")]
        public Color colorVariation = Color.white;
        public float fallSpeed;
        public Vector2 cameraRange; 
        public Vector2 flutterFrequency;
        public Vector2 flutterSpeed;
        public Vector2 flutterMagnitude;
        public Vector2 sizeRange;
        
        public EnvironmentParticlesSettings (Color color, Color colorVariation, float fallSpeed, Vector2 cameraRange, Vector2 flutterFrequency, Vector2 flutterSpeed, Vector2 flutterMagnitude, Vector2 sizeRange) {
            this.color = color;
            this.colorVariation = colorVariation;
            this.fallSpeed = fallSpeed;
            this.cameraRange = cameraRange;
            this.flutterFrequency = flutterFrequency;
            this.flutterSpeed = flutterSpeed;
            this.flutterMagnitude = flutterMagnitude;
            this.sizeRange = sizeRange;
        }
    }
    
    [SerializeField] private Texture2D mainTexture;
    [SerializeField] private Texture2D noiseTexture;
    
    [Range(0,1)] public float windStrength;
    [Range(-180,180)] public float windYRotation;
    public float WindStrength => windStrength;
    public float WindYRotation => windYRotation;
    public float RainFallSpeed => rain != null ? rain.fallSpeed : 0f;

    [Header("Rain Direction Occlusion Map")]
    [SerializeField] private bool enableRainDirectionOcclusion = true;
    [Tooltip("URP Renderer index used by the rain-depth capture camera. Match the dedicated depth-only renderer in the active URP asset.")]
    [Min(0), SerializeField] private int rainDepthRendererIndex = 2;
    [SerializeField] private LayerMask rainOccluderMask = ~0;
    [Range(256, 4096), SerializeField] private int rainOcclusionResolution = 1024;
    [Min(1f), SerializeField] private float rainOcclusionOrthoSize = 45f;
    [Min(0.01f), SerializeField] private float rainOcclusionNear = 0.1f;
    [Min(10f), SerializeField] private float rainOcclusionFar = 160f;
    [Min(1f), SerializeField] private float rainOcclusionHeight = 70f;
    [Min(0f), SerializeField] private float rainOcclusionDepthBias = 0.002f;
    [Tooltip("遮挡边界过渡带宽度（世界空间单位）。值越大边缘越柔和，适合雪的飘摆；雨保持较小值即可。")]
    [Min(0f), SerializeField] private float precipitationOcclusionFadeRange = 0.5f;
    [Tooltip("雪落地后静止淡出的范围（世界空间单位）。粒子穿入表面的深度用作「落地后的时间」驱动淡出，0 = 关闭。")]
    [Min(0f), SerializeField] private float snowSettleDepth = 0.5f;

    [Header("3D 全局风 (GlobalWind3D) — 物理近似")]
    [Tooltip("在 shader 内用 SampleWindVolume：合速度方向 normalize(g_ws + k*V_air)，沿该方向下落；k 雨雪分离。需 GlobalWind3D。")]
    [SerializeField] private bool useGlobalWind3D;
    [Tooltip("风体积采样得到的 |V| 与 _FallSpeed 的换算系数（风场单位与场景尺度相关，需自行微调）。")]
    [SerializeField] private float globalWindVelocityScale = 0.08f;
    [Tooltip("雨：拖拽弱，轨迹更接近竖直重力 + 小幅偏风。")]
    [SerializeField] private float rainWindStokes = 0.12f;
    [Tooltip("雪：拖拽强，更易被水平风带走。")]
    [SerializeField] private float snowWindStokes = 0.62f;
    [Tooltip("雪相对雨的终端下落强度倍率（<1 更飘、更慢）。")]
    [Range(0.05f, 1f), SerializeField] private float snowGravityFallScale = 0.42f;
    
    // populate the settings with some initial values
    [SerializeField]
    private EnvironmentParticlesSettings rain = new EnvironmentParticlesSettings(
        Color.white, Color.white, 3,  // color, colorVariation, fall speed
        new Vector2(0,15), //camera range
        new Vector2(0.988f, 1.234f), //flutter frequency
        new Vector2(.01f, .01f), //flutter speed
        new Vector2(.35f, .25f), //flutter magnitude
        new Vector2(.5f, 1f)//, //size range 
    );
    
    [SerializeField]
    private EnvironmentParticlesSettings snow = new EnvironmentParticlesSettings(	
        Color.white, Color.white, .25f,  // color, colorVariation, fall speed
        new Vector2(0,10), //camera range
        new Vector2(0.988f, 1.234f), //flutter frequency
        new Vector2(1f, .5f), //flutter speed
        new Vector2(.35f, .25f), //flutter magnitude
        new Vector2(.05f, .025f)//, //size range 
    );
    
    // 65536 (256 x 256) vertices is the max per mesh
    [Range(2, 256), SerializeField] private int meshSubdivisions = 200;

    private GridHandler3D _gridHandler;
    private Mesh _meshToDraw;
    
    private Matrix4x4[] _renderMatrices = new Matrix4x4[3 * 3 * 3];
    private Material _rainMaterial, _snowMaterial;

    private Matrix4x4 _cachedWindRotationMatrix;
    private float _cachedMaxTravelDistance;
    private bool _renderMatricesInitialized;
    private Vector3Int _currentPlayerGrid;
    private Camera _rainOcclusionCamera;
    private RenderTexture _rainOcclusionTexture;
    private static bool s_RenderingRainOcclusion;
    
    // automatic material creation
    static Material CreateMaterialIfNull(string shaderName, ref Material reference) {
        if (reference == null) {
            reference = new Material(Shader.Find(shaderName));
            reference.hideFlags = HideFlags.HideAndDontSave;
            reference.renderQueue = 3000;
            reference.enableInstancing = true;
        }
        return reference;
    }
    
    void OnEnable () {
        _gridHandler = GetComponent<GridHandler3D>();
        _renderMatricesInitialized = false;
        if (_gridHandler != null)
        {
            _currentPlayerGrid = GetPlayerGridFromTransform();
            OnPlayerGridChange(_currentPlayerGrid);
            _gridHandler.OnPlayerGridChange += OnPlayerGridChange;
        }
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    void OnDisable() {
        if (_gridHandler != null)
            _gridHandler.OnPlayerGridChange -= OnPlayerGridChange;
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        _renderMatricesInitialized = false;
        ReleaseRainOcclusionResources();
    }

    void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera) {
        if (_meshToDraw == null || _gridHandler == null)
            return;
        if (s_RenderingRainOcclusion || camera == _rainOcclusionCamera)
            return;
        // 仅主游戏/场景视图相机，避免在反射探针等上重复提交
        if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView)
            return;

        SetupRainOcclusionGlobals();

        RenderEnvironmentParticles(
            rain,
            CreateMaterialIfNull("Hidden/Environment/GridRainParticle", ref _rainMaterial), _cachedMaxTravelDistance * 3f,
            _cachedWindRotationMatrix,
            rainWindStokes,
            1f);
        
        RenderEnvironmentParticles(
            snow,
            CreateMaterialIfNull("Hidden/Environment/GridSnowParticle", ref _snowMaterial), _cachedMaxTravelDistance,
            _cachedWindRotationMatrix,
            snowWindStokes,
            snowGravityFallScale);
        _snowMaterial?.SetFloat("_SnowSettleDepth", snowSettleDepth);
    }
    
    void OnPlayerGridChange(Vector3Int playerGrid) {
        _currentPlayerGrid = playerGrid;

        if (_renderMatrices == null || _renderMatrices.Length != 27)
            _renderMatrices = new Matrix4x4[27];

        // index for each individual matrix
        int i = 0;

        // loop in a 3 x 3 x 3 grid
        for (int x = -1; x <= 1; x++) {
            for (int y = -1; y <= 1; y++) {
                for (int z = -1; z <= 1; z++) {

                    Vector3Int neighborOffset = new Vector3Int(x, y, z);
                    
                    // adjust the rendering position matrix, leaving rotation and scale alone
                    _renderMatrices[i++].SetTRS(
                        _gridHandler.GetGridCenter(playerGrid + neighborOffset), 
                        Quaternion.identity, 
                        Vector3.one
                    );
                }
            }
        }

        _renderMatricesInitialized = true;
    }

    void Update() {
        if (_gridHandler == null)
            _gridHandler = GetComponent<GridHandler3D>();

        if (_gridHandler == null)
        {
            Debug.LogError("PrecipitationManager requires GridHandler3D on the same GameObject.", this);
            return;
        }

        Vector3Int playerGrid = GetPlayerGridFromTransform();
        if (playerGrid != _currentPlayerGrid)
            OnPlayerGridChange(playerGrid);
        else if (!_renderMatricesInitialized)
            OnPlayerGridChange(playerGrid);

        // update the mesh automatically if it doesnt exist
        if (_meshToDraw == null)
            RebuildPrecipitationMesh();

        // the higher the windstrength, the more the precipitation
        // "leans" in the direction of the wind (with a max lean angle of 45 degrees)
        float windStrengthAngle = Mathf.Lerp(0, 45, windStrength);
        Vector3 windRotationEulerAngles = new Vector3(
            -windStrengthAngle,
            windYRotation,
            0
        );
        // we need to supply the shader with the rotation matrix so it can "fall" in the correct direction
        _cachedWindRotationMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(windRotationEulerAngles), Vector3.one);
        
        /*
            when falling straight down, the max travel distance of a particle is
            the grid size.  but when we account for the wind angle, we have to consider
            the max travel distance the hypotenuse of a right triangle with it's adjacent
            side as the grid size
                    |\
                    |a\
          gridSize  |  \
                    |   \
                    |    \
            cos(a) = gridSize / maxTravelDistance 
            maxTravelDistance = gridSize / cos(a)
        */
        _cachedMaxTravelDistance = _gridHandler.GridSize / Mathf.Cos(windStrengthAngle * Mathf.Deg2Rad);
    }

    void LateUpdate()
    {
        if (!enableRainDirectionOcclusion)
            return;
        if (s_RenderingRainOcclusion)
            return;

        Camera targetCamera = Camera.main;
        if (targetCamera == null && _gridHandler == null)
            return;

        UpdateRainDirectionOcclusion(targetCamera);
    }

    private void RenderEnvironmentParticles(EnvironmentParticlesSettings settings, Material material, float maxTravelDistance, Matrix4x4 windRotationMatrix, float windStokes, float gravityFallScale) 
    {
        if (settings.amount <= 0)
            return;
        
        material.SetTexture("_MainTex", mainTexture);
        material.SetTexture("_NoiseTex", noiseTexture);  
        
        material.SetFloat("_GridSize", _gridHandler.GridSize);
        
        material.SetFloat("_Amount", settings.amount);
        
        material.SetColor("_Color", settings.color);
        material.SetColor("_ColorVariation", settings.colorVariation);
        material.SetFloat("_FallSpeed", settings.fallSpeed);
        material.SetVector("_FlutterFrequency", settings.flutterFrequency);
        material.SetVector("_FlutterSpeed", settings.flutterSpeed);
        material.SetVector("_FlutterMagnitude", settings.flutterMagnitude);
        material.SetVector("_CameraRange", settings.cameraRange);
        material.SetVector("_SizeRange", settings.sizeRange);
        
        material.SetFloat("_MaxTravelDistance", maxTravelDistance);
        
        material.SetMatrix("_WindRotationMatrix", windRotationMatrix);

        material.SetFloat("_PrecipitationUseGlobalWind3D", useGlobalWind3D ? 1f : 0f);
        material.SetFloat("_PrecipitationWindVelocityScale", globalWindVelocityScale);
        material.SetFloat("_PrecipitationWindStokes", windStokes);
        material.SetFloat("_PrecipitationGravityFallScale", gravityFallScale);
     
        Graphics.DrawMeshInstanced(
            _meshToDraw, 0, material,
            _renderMatrices, _renderMatrices.Length, 
            null, ShadowCastingMode.Off, 
            true, 0, null, LightProbeUsage.Off);
    }

    private void SetupRainOcclusionGlobals()
    {
        if (!enableRainDirectionOcclusion || _rainOcclusionTexture == null)
        {
            Shader.SetGlobalVector("_RainDirDepthParams", new Vector4(0f, 0f, 0f, 0f));
            return;
        }

        Shader.SetGlobalTexture("_RainDirDepthTex", _rainOcclusionTexture);
        if (_rainOcclusionCamera != null)
        {
            Matrix4x4 view = _rainOcclusionCamera.worldToCameraMatrix;
            Matrix4x4 proj = GL.GetGPUProjectionMatrix(_rainOcclusionCamera.projectionMatrix, false);
            Shader.SetGlobalMatrix("_RainDirViewMatrix", view);
            Shader.SetGlobalMatrix("_RainDirVP", proj * view);
            Shader.SetGlobalVector("_RainDirDepthParams", new Vector4(
                _rainOcclusionCamera.farClipPlane,
                rainOcclusionDepthBias,
                1f,
                precipitationOcclusionFadeRange));
        }
        else
        {
            Shader.SetGlobalVector("_RainDirDepthParams", new Vector4(0f, 0f, 0f, 0f));
        }
    }

    private void EnsureRainOcclusionResources()
    {
        if (_rainOcclusionCamera == null)
        {
            GameObject go = new GameObject("RainDirectionOcclusionCamera");
            go.hideFlags = HideFlags.HideAndDontSave;
            _rainOcclusionCamera = go.AddComponent<Camera>();
            UniversalAdditionalCameraData cameraData = _rainOcclusionCamera.GetUniversalAdditionalCameraData();
            _rainOcclusionCamera.enabled = false;
            _rainOcclusionCamera.orthographic = true;
            _rainOcclusionCamera.allowHDR = false;
            _rainOcclusionCamera.allowMSAA = false;
            _rainOcclusionCamera.clearFlags = CameraClearFlags.SolidColor;
            _rainOcclusionCamera.backgroundColor = Color.white;
            _rainOcclusionCamera.cullingMask = rainOccluderMask;
            _rainOcclusionCamera.useOcclusionCulling = false;
            _rainOcclusionCamera.forceIntoRenderTexture = true;
            _rainOcclusionCamera.depthTextureMode = DepthTextureMode.None;

            cameraData.renderType = CameraRenderType.Base;
            cameraData.SetRenderer(rainDepthRendererIndex);
            cameraData.renderPostProcessing = false;
            cameraData.antialiasing = AntialiasingMode.None;
            cameraData.renderShadows = false;
            cameraData.requiresColorOption = CameraOverrideOption.Off;
            cameraData.requiresDepthOption = CameraOverrideOption.Off;
            cameraData.stopNaN = false;
            cameraData.dithering = false;
            cameraData.allowXRRendering = false;
            cameraData.volumeLayerMask = 0;
            cameraData.volumeTrigger = transform;
        }

        if (_rainOcclusionCamera != null)
            _rainOcclusionCamera.GetUniversalAdditionalCameraData().SetRenderer(rainDepthRendererIndex);

        if (_rainOcclusionTexture == null || _rainOcclusionTexture.width != rainOcclusionResolution || _rainOcclusionTexture.height != rainOcclusionResolution)
        {
            if (_rainOcclusionTexture != null)
                _rainOcclusionTexture.Release();

            _rainOcclusionTexture = new RenderTexture(rainOcclusionResolution, rainOcclusionResolution, 24, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
            _rainOcclusionTexture.filterMode = FilterMode.Point;
            _rainOcclusionTexture.wrapMode = TextureWrapMode.Clamp;
            _rainOcclusionTexture.name = "RainDirectionDepthRT";
            _rainOcclusionTexture.Create();
        }
    }

    private void UpdateRainDirectionOcclusion(Camera referenceCamera)
    {
        EnsureRainOcclusionResources();
        if (_rainOcclusionCamera == null || _rainOcclusionTexture == null)
            return;

        Vector3 rainDirWS = transform.TransformDirection(_cachedWindRotationMatrix.MultiplyVector(Vector3.down)).normalized;
        if (rainDirWS.sqrMagnitude < 1e-6f)
            rainDirWS = Vector3.down;

        Vector3 refUp = Mathf.Abs(Vector3.Dot(rainDirWS, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up;
        Quaternion rainRot = Quaternion.LookRotation(rainDirWS, refUp);
        Vector3 center = _gridHandler != null
            ? _gridHandler.GetGridCenter(_currentPlayerGrid)
            : referenceCamera.transform.position;
        Vector3 camPos = center - rainDirWS * rainOcclusionHeight;

        _rainOcclusionCamera.transform.SetPositionAndRotation(camPos, rainRot);
        _rainOcclusionCamera.aspect = 1f;
        _rainOcclusionCamera.orthographicSize = Mathf.Max(rainOcclusionOrthoSize, _gridHandler != null ? _gridHandler.GridSize * 1.5f : rainOcclusionOrthoSize);
        _rainOcclusionCamera.nearClipPlane = rainOcclusionNear;
        _rainOcclusionCamera.farClipPlane = Mathf.Max(rainOcclusionFar, (_gridHandler != null ? _gridHandler.GridSize * 4f : 0f) + rainOcclusionHeight);
        _rainOcclusionCamera.cullingMask = rainOccluderMask;
        _rainOcclusionCamera.targetTexture = _rainOcclusionTexture;

        s_RenderingRainOcclusion = true;
        _rainOcclusionCamera.Render();
        s_RenderingRainOcclusion = false;
    }

    private Vector3Int GetPlayerGridFromTransform()
    {
        if (_gridHandler == null)
            return Vector3Int.zero;

        Vector3 playerPos = _gridHandler.TransformCenterPosition;
        float gridSize = Mathf.Max(_gridHandler.GridSize, 0.0001f);
        return new Vector3Int(
            Mathf.FloorToInt(playerPos.x / gridSize),
            Mathf.FloorToInt(playerPos.y / gridSize),
            Mathf.FloorToInt(playerPos.z / gridSize)
        );
    }

    private void ReleaseRainOcclusionResources()
    {
        Shader.SetGlobalVector("_RainDirDepthParams", new Vector4(0f, 0f, 0f, 0f));
        if (_rainOcclusionTexture != null)
        {
            _rainOcclusionTexture.Release();
            DestroyImmediate(_rainOcclusionTexture);
            _rainOcclusionTexture = null;
        }

        if (_rainOcclusionCamera != null)
        {
            DestroyImmediate(_rainOcclusionCamera.gameObject);
            _rainOcclusionCamera = null;
        }
    }
    
    // the mesh created has a 
    // center at [0,0], 
    // min at [-.5, -.5] 
    // max at [.5, .5]
    public void RebuildPrecipitationMesh() {
        Mesh mesh = new Mesh ();
        List<int> indicies = new List<int>();
        List<Vector3> vertices = new List<Vector3>();
        List<Vector3> uvs = new List<Vector3>();
            
        // use 0 - 100 range instead of 0 to 1
        // to avoid precision errors when subdivisions
        // are too high
        float f = 100f / meshSubdivisions;
        int i  = 0;
        for (float x = 0.0f; x <= 100f; x += f) {
            for (float y = 0.0f; y <= 100f; y += f) {
      
                // normalize x and y to a value between 0 and 1
                float x01 = x / 100.0f;
                float y01 = y / 100.0f;
        
                vertices.Add(new Vector3(x01 - .5f, 0, y01 - .5f));
                
                // this threshold is similar to a unity transparent blending culling
                float vertexIntensityThreshold = Mathf.Max(
                    (float)((x / f) % 4.0f) / 4.0f, 
                    (float)((y / f) % 4.0f) / 4.0f
                );
        
                // store the `vertexIntensityThreshold` value as the z component in the uv's
                uvs.Add(new Vector3(x01, y01, vertexIntensityThreshold));
        
                indicies.Add(i++);
            }    
        }
            
        mesh.SetVertices(vertices);
        mesh.SetUVs(0,uvs);
        mesh.SetIndices(indicies.ToArray(), MeshTopology.Points, 0);
    
        // give a large bounds so it's always visible, we'll handle culling manually
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(500, 500, 500));
    
        // dont save as an asset
        mesh.hideFlags = HideFlags.HideAndDontSave;
    
        _meshToDraw = mesh;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        float windStrengthAngle = Mathf.Lerp(0, 45, windStrength);
        Vector3 windRotationEulerAngles = new Vector3(
            windStrengthAngle,
            windYRotation,
            0
        );
        // we need to supply the shader with the rotation matrix so it can "fall" in the correct direction
        Matrix4x4 windRotationMatrix = Matrix4x4.TRS(this._gridHandler.TransformCenterPosition, Quaternion.identity, Vector3.one * 5 * windStrength);

        Handles.matrix = windRotationMatrix;
        Handles.ArrowHandleCap(0, Vector3.zero, Quaternion.Euler(windRotationEulerAngles), 1.0f, EventType.Repaint);
    }
#endif
}
}
