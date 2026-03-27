using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using SVTXPainter;
using System.IO;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using Sirenix.Utilities;

namespace SVTXPainterEditor
{
    public class SVTXPainterWindow : OdinEditorWindow
    {
        private const string MenuPathRoot = "Tools/Simple Vertex Painter/";

        #region Enums
        public enum PaintMode
        {
            Paint,
            UV3Edit
        }

        public enum BrushSubMode
        {
            FreeColor,
            Weight
        }
        
        public enum BrushMode
        {
            Paint,
            Erase,
            Smooth
        }
        #endregion

        #region Variables
        private bool isPaintModeActive = false;
        private string currentTarget = "无";
        
        private bool changingBrushValue = false;
        private bool isPainting = false;
        private bool isRecord = false;

        private Vector2 mousePos = Vector2.zero;
        private Vector2 lastMousePos = Vector2.zero;
        private RaycastHit curHit;

        [TitleGroup("绘制模式")]
        [EnumToggleButtons, HideLabel]
        [OnValueChanged("OnPaintModeChanged")]
        public PaintMode currentPaintMode = PaintMode.Paint;

        [BoxGroup("笔刷设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [EnumToggleButtons, HideLabel]
        public BrushMode currentBrushMode = BrushMode.Paint;

        [BoxGroup("笔刷设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [Range(0.01f, 10f)]
        [OnValueChanged("OnBrushChanged")]
        public float brushSize = 1.0f;

        [BoxGroup("笔刷设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [Range(0f, 1f)]
        [PropertyTooltip("绘制强度，值越大效果越明显")]
        public float brushStrength = 0.5f;

        [BoxGroup("笔刷设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [Range(0f, 1f)]
        [PropertyTooltip("边缘衰减，0=硬边缘，1=柔和边缘")]
        public float brushFalloff = 0.5f;

        // ── Stream 开关 ────────────────────────────────────────────────────────
        [BoxGroup("绘制设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ToggleLeft, LabelText("使用 Additional Vertex Stream（新增Asset文件，不修改原 Mesh）")]
        [OnValueChanged("OnStreamModeChanged")]
        public bool useVertexStream = false;

        [BoxGroup("绘制设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("useVertexStream")]
        [LabelText("自动创建 Stream Asset")]
        public bool streamAutoCreate = true;

        [BoxGroup("绘制设置"), ButtonGroup("绘制设置/stream创建")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("useVertexStream")]
        [Button("创建 Stream Asset")]
        private void CreateStreamAssetBtn()
        {
            if (curMesh == null || m_active == null) { Debug.LogWarning("[Stream] 未选中 Mesh。"); return; }
            if (GetMeshRenderer() == null) { Debug.LogWarning("[Stream] 仅支持 MeshRenderer。"); return; }
            if (m_target == null) m_target = m_active.AddComponent<SVTXObject>();

            string defaultBaseName = GetStreamMeshDefaultSaveBaseName();
            string assetPath = EditorUtility.SaveFilePanelInProject(
                "保存 Stream Mesh",
                defaultBaseName,
                "asset",
                "选择 Stream Mesh 在 Project 中的保存路径（Assets 内）");
            if (string.IsNullOrEmpty(assetPath))
                return;

            curStreamMesh = CreateStreamMeshAssetAtPath(assetPath);
            if (curStreamMesh == null) return;

            m_target.paintStreamMesh = curStreamMesh;
            ApplyStreamMeshToRenderer(curStreamMesh);
            streamVertCache.Clear();
            streamColorCache.Clear();
            if (curStreamMesh.colors32 == null || curStreamMesh.colors32.Length == 0)
            {
                curStreamMesh.colors32 = InitDefaultVertexColors32(curStreamMesh.vertexCount, brushSubMode == BrushSubMode.Weight);
                EditorUtility.SetDirty(curStreamMesh);
            }
        }

        private string GetStreamMeshDefaultSaveBaseName()
        {
            if (m_active == null || curMesh == null) return "StreamMesh";
            var safeName = m_active.name + "_" + curMesh.name;
            return string.Concat(safeName.Split(Path.GetInvalidFileNameChars()));
        }

        /// <summary>在指定 Assets 路径创建 Stream Mesh 资源文件。</summary>
        private Mesh CreateStreamMeshAssetAtPath(string assetPath)
        {
            if (curMesh == null || m_active == null) return null;

            assetPath = assetPath.Replace('\\', '/').Trim();
            if (string.IsNullOrEmpty(assetPath))
                return null;
            if (!assetPath.StartsWith("Assets/", System.StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogWarning("[Stream] 保存路径必须在 Assets 目录下。");
                return null;
            }
            if (!assetPath.EndsWith(".asset", System.StringComparison.OrdinalIgnoreCase))
                assetPath += ".asset";

            assetPath = AssetDatabase.GenerateUniqueAssetPath(assetPath);

            var parentDir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parentDir) && !AssetDatabase.IsValidFolder(parentDir))
            {
                if (!EnsureAssetDirectoryExists(parentDir))
                {
                    Debug.LogError($"[Stream] 无法创建文件夹：{parentDir}");
                    return null;
                }
            }

            var stream = CreateStreamMeshFromSource(curMesh, m_active.name, m_active.GetInstanceID());
            MeshUtility.SetMeshCompression(stream, ModelImporterMeshCompression.High);
            AssetDatabase.CreateAsset(stream, assetPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Stream] 已创建 Stream Mesh：{assetPath}");
            return stream;
        }

        private static bool EnsureAssetDirectoryExists(string assetFolderPath)
        {
            if (string.IsNullOrEmpty(assetFolderPath)) return false;
            assetFolderPath = assetFolderPath.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return true;

            int slash = assetFolderPath.LastIndexOf('/');
            if (slash <= 0) return false;

            string parent = assetFolderPath.Substring(0, slash);
            string name = assetFolderPath.Substring(slash + 1);
            if (string.IsNullOrEmpty(name)) return false;

            if (!EnsureAssetDirectoryExists(parent)) return false;
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return true;

            AssetDatabase.CreateFolder(parent, name);
            return AssetDatabase.IsValidFolder(assetFolderPath);
        }

        [BoxGroup("绘制设置"), ButtonGroup("绘制设置/stream创建")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@useVertexStream && m_target != null && m_target.paintStreamMesh != null")]
        [Button("还原并删除 Stream Asset")]
        private void ClearStreamAssetBtn() => DeleteStreamMeshAsset();

        [BoxGroup("绘制设置"), ButtonGroup("绘制设置/stream操作")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("useVertexStream")]
        [Button("Stream Color → Vertex Color")]
        private void ApplyStreamBtn() => ApplyStreamToMesh();

        [BoxGroup("绘制设置"), ButtonGroup("绘制设置/stream操作")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("useVertexStream")]
        [Button("Vertex Color → Stream Color")]
        private void ApplyMeshColorsToStreamBtn() => ApplyMeshColorsToStream();

        // ── 绘制子模式 ─────────────────────────────────────────────────────────
        [BoxGroup("绘制设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [EnumToggleButtons, LabelText("子模式")]
        [OnValueChanged("OnBrushSubModeChanged")]
        public BrushSubMode brushSubMode = BrushSubMode.FreeColor;

        // FreeColor 设置
        [BoxGroup("颜色设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.FreeColor")]
        public Color paintColor = Color.white;

        [BoxGroup("颜色设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.FreeColor")]
        [HorizontalGroup("颜色设置/通道"), LabelText("R"), LabelWidth(14)]
        public bool channelR = true;

        [BoxGroup("颜色设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.FreeColor")]
        [HorizontalGroup("颜色设置/通道"), LabelText("G"), LabelWidth(14)]
        public bool channelG = true;

        [BoxGroup("颜色设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.FreeColor")]
        [HorizontalGroup("颜色设置/通道"), LabelText("B"), LabelWidth(14)]
        public bool channelB = true;

        [BoxGroup("颜色设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.FreeColor")]
        [HorizontalGroup("颜色设置/通道"), LabelText("A"), LabelWidth(14)]
        public bool channelA = false;

        [BoxGroup("颜色设置"), ButtonGroup("颜色设置/操作")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.FreeColor")]
        [Button("填充所有顶点")]
        private void FillColorBtn()
        {
            if (useVertexStream) FillVertexColorStream();
            else FillVertexColor();
        }

        [BoxGroup("颜色设置"), ButtonGroup("颜色设置/操作")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.FreeColor")]
        [Button("清除所有顶点色")]
        private void ClearColorBtn()
        {
            if (EditorUtility.DisplayDialog("确认", "清除所有顶点颜色？", "确定", "取消"))
                ClearAllColors();
        }

        // Weight 设置
        [BoxGroup("权重设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.Weight")]
        [ValueDropdown("GetWeightChannels")]
        public int selectedWeightChannel = 0;

        [BoxGroup("权重设置")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.Weight")]
        [Range(0f, 1f)]
        [PropertyTooltip("当前通道权重上限（0~1）：R/G/B 绘制饱和目标为主通道 w、另两通道各 (1-w)/2，仍满足 R+G+B=1。笔刷 t = Falloff×BrushStrength。Alpha：绘制目标上限为该值")]
        public float weightValue = 1.0f;

        [BoxGroup("权重设置"), ButtonGroup("权重设置/操作")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.Weight")]
        [Button("填充权重通道")]
        private void FillWeightBtn() => FillWeightChannel();

        [BoxGroup("权重设置"), ButtonGroup("权重设置/操作")]
        [HideIf("@currentPaintMode == PaintMode.UV3Edit")]
        [ShowIf("@brushSubMode == BrushSubMode.Weight")]
        [Button("清除权重")]
        private void ClearWeightBtn()
        {
            if (EditorUtility.DisplayDialog("确认", "清除所有顶点颜色？", "确定", "取消"))
                ClearAllColors();
        }

        private const float MinBrushSize = 0.01f;
        private const float MaxBrushSize = 10f;

        /// <summary>权重 R+G+B=1 时未绘制区域的默认：单纯形中心，避免首笔仅刷到区域正常、其余全黑。</summary>
        private static readonly Color WeightNeutralColor = new Color(1.0f, 0.0f, 0.0f, 1f);
        private static readonly Color32 WeightNeutralColor32 = (Color32)new Color(1.0f, 0.0f, 0.0f, 1f);

        private Mesh curMesh;
        private Mesh curStreamMesh;
        private readonly List<Vector3> streamVertCache  = new List<Vector3>();
        private readonly List<Color32> streamColorCache = new List<Color32>();
        // 普通顶点绘制缓存，避免每次笔刷触发都分配新数组
        private readonly List<Vector3> paintVertCache  = new List<Vector3>();
        private readonly List<Color>   paintColorCache = new List<Color>();
        private int cachedTriCount = 0;
        /// <summary>权重平滑：与 curMesh 拓扑同步的邻接表（Stream 无 triangles 时仍用 curMesh 构建）。</summary>
        private Mesh cachedNeighborMesh;
        private List<int>[] vertexNeighborsCache;
        private float[] weightChannelScratch;
        private float[] weightRgbScratch;
        // LOD 选项缓存，仅在选中物体变化时重建
        private string[] cachedLodOptions    = System.Array.Empty<string>();
        private int      cachedLodGroupCount = -1;
        // 笔刷信息 GUI 样式，仅创建一次
        private GUIStyle brushInfoStyle;
        private SVTXObject m_target;
        private GameObject m_active;
        private GameObject hoveredObject;
        
        private bool showBrushPreview = true;
        private bool showMeshInfo = true;
        private bool showKeyboardShortcuts = false;
        private bool showSaveExport = true;

        /// <summary>传递到的最大 LOD 索引：1=Lod1, 2=Lod1+Lod2, 3=Lod1+Lod2+Lod3。0 表示不传递。</summary>
        private int transferLodMaxIndex = 1;

        private Vector2 mainScrollPos = Vector2.zero;

        // UV3 贴花网格工具
        private int gridCols = 3;
        private int gridRows = 3;
        private int selectedGridRow = 1;
        private int selectedGridCol = 1;
        private bool hideOtherIslands = false;
        private int selectedUVIsland = 0;
        private List<List<int>> uv3Islands = null;
        private Vector2[] uv3EditCache = null;
        private bool uv3Dirty = false;
        private bool scaleIslandToFitCell = false;
        private Texture2D uv3PreviewTex = null;
        private bool uv3PreviewDirty = true;
        private float minIslandSizeThreshold = 0.005f;

        // 预览交互
        private enum UV3DragMode { None, Move, Scale, Rotate }
        private UV3DragMode uv3DragMode        = UV3DragMode.None;
        private Vector2     uv3DragStartMouseUV;
        private Vector2     uv3DragIslandCenter;
        private Vector2[]   uv3CacheAtDragStart;
        private Rect        uv3PreviewRect;
        private static readonly Color[] IslandColors =
        {
            Color.red, Color.green, Color.blue, Color.yellow, Color.cyan, Color.magenta,
            new Color(1f, 0.5f, 0f), new Color(0.5f, 0f, 1f), new Color(0f, 1f, 0.5f),
            new Color(1f, 0f, 0.5f), new Color(0f, 0.5f, 1f), new Color(0.5f, 1f, 0f)
        };
        #endregion

        #region Window Setup
        [MenuItem(MenuPathRoot + "Mesh Paint Mode (Pro)")]
        public static void LaunchMeshPainter()
        {
            var window = GetWindow<SVTXPainterWindow>();
            window.titleContent = new GUIContent("Mesh Paint Pro");
            window.minSize = new Vector2(320, 400);
            window.Show();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            SceneView.duringSceneGui -= OnSceneGUI;
            SceneView.duringSceneGui += OnSceneGUI;
            Selection.selectionChanged -= OnSelectionChange;
            Selection.selectionChanged += OnSelectionChange;
            OnSelectionChange();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            SceneView.duringSceneGui -= OnSceneGUI;
            Selection.selectionChanged -= OnSelectionChange;
            if (isPaintModeActive)
            {
                isPaintModeActive = false;
            }
        }

        private void OnSelectionChange()
        {
            uv3EditCache = null;
            uv3Islands   = null;
            uv3Dirty     = false;
            uv3PreviewDirty  = true;
            paintVertCache.Clear();
            paintColorCache.Clear();
            cachedLodGroupCount = -1;

            if (Selection.activeGameObject != null)
            {
                SetupMeshForPainting(Selection.activeGameObject);
                // UV3Edit 模式下自动尝试从 DB 恢复上次编辑的 UV3
                if (currentPaintMode == PaintMode.UV3Edit)
                    LoadUV3FromStream();
            }
            else
            {
                m_active = null;
                m_target = null;
                curMesh  = null;
                currentTarget = "无";
                cachedNeighborMesh = null;
                vertexNeighborsCache = null;
            }
            Repaint();
        }
        #endregion

        #region Odin Callbacks
        private static readonly ValueDropdownList<int> s_weightChannelsDropdown = new ValueDropdownList<int>
        {
            { "Red (R)", 0 },
            { "Green (G)", 1 },
            { "Blue (B)", 2 },
            { "Alpha (A)", 3 }
        };

        private IEnumerable<ValueDropdownItem<int>> GetWeightChannels() => s_weightChannelsDropdown;

        private void OnPaintModeChanged()
        {
            if (currentPaintMode == PaintMode.UV3Edit)
            {
                if (isPaintModeActive)
                {
                    isPaintModeActive = false;
                    Tools.current = Tool.Move;
                }
            }
            else
            {
                if (m_active != null) SetupMeshForPainting(m_active);
            }
            Repaint();
        }

        private void OnStreamModeChanged()
        {
            if (m_active != null) SetupMeshForPainting(m_active);
            Repaint();
        }

        private void OnBrushChanged()
        {
            if (SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.Repaint();
        }

        private void OnBrushSubModeChanged()
        {
            paintColorCache.Clear();
            streamColorCache.Clear();
            Repaint();
        }

        #endregion

        #region Mesh Setup
        private void SetupMeshForPainting(GameObject targetObject)
        {
            if (targetObject == null) return;
            
            Mesh srcMesh = SVTXPainterUtils.GetMesh(targetObject);
            if (srcMesh == null) return;
            
            m_active = targetObject;
            m_target = targetObject.GetComponent<SVTXObject>();
            curStreamMesh = null;
            
            if (useVertexStream)
            {
                curMesh = srcMesh;
                var mr = GetMeshRenderer();
                if (mr != null)
                {
                    if (m_target != null && m_target.paintStreamMesh != null && m_target.paintStreamMesh.vertexCount == srcMesh.vertexCount)
                    {
                        curStreamMesh = m_target.paintStreamMesh;
                        curStreamMesh.MarkDynamic();
                        streamVertCache.Clear();
                        streamColorCache.Clear();
                    }
                    ApplyStreamMeshToRenderer(curStreamMesh);
                }
                else
                {
                    curStreamMesh = null;
                }
            }
            else
            {
                // 非 Stream 模式时不清除 additionalVertexStreams，保持视口效果，仅停止写入 curStreamMesh
                curStreamMesh = null;
                if (m_target != null && m_target.paintMeshAsset != null)
                {
                    curMesh = m_target.paintMeshAsset;
                    SetMeshOnRenderer(curMesh);
                }
                else
                {
                    curMesh = srcMesh;
                }
            }
            
            currentTarget = m_active.name;
            paintVertCache.Clear();
            paintColorCache.Clear();
            cachedNeighborMesh = null;
            vertexNeighborsCache = null;
            weightChannelScratch = null;
            weightRgbScratch = null;
            cachedTriCount = curMesh != null ? curMesh.triangles.Length / 3 : 0;
            RebuildLodOptionsCache();
        }

        private MeshRenderer GetMeshRenderer()
        {
            return m_active != null ? m_active.GetComponent<MeshRenderer>() : null;
        }

        private void SetMeshOnRenderer(Mesh mesh)
        {
            var mf = m_active.GetComponent<MeshFilter>();
            var smr = m_active.GetComponent<SkinnedMeshRenderer>();
            if (mf) mf.sharedMesh = mesh;
            else if (smr) smr.sharedMesh = mesh;
        }
        
        /// <summary>仅在真正执行绘制时挂 SVTXObject，直接使用原 mesh 不创建副本</summary>
        private void EnsureSVTXObjectBeforePaint()
        {
            if (m_active == null || curMesh == null) return;
            if (m_target == null)
                m_target = m_active.AddComponent<SVTXObject>();
            // 修复：SVTXObject 存在但 paintMeshAsset 为空（如从 Stream 模式切换过来）时也需要补充赋值
            if (m_target.paintMeshAsset == null)
                m_target.paintMeshAsset = curMesh;
        }

        private void EnsureStreamMeshBeforePaint()
        {
            if (m_active == null || curMesh == null || GetMeshRenderer() == null) return;
            if (curStreamMesh != null) return;

            if (!streamAutoCreate)
            {
                Debug.LogWarning("[Stream] 自动创建已关闭，请先点击「创建 Stream Asset」按钮。");
                return;
            }

            if (m_target == null) m_target = m_active.AddComponent<SVTXObject>();
            curStreamMesh = GetOrCreateStreamMeshAsset(curMesh);
            if (curStreamMesh == null) return;
            m_target.paintStreamMesh = curStreamMesh;
            ApplyStreamMeshToRenderer(curStreamMesh);
            streamVertCache.Clear();
            streamColorCache.Clear();
            // 顶点色 stream 首次创建时预填白色基底（UV3 模式不走这里，不会污染）
            if (curStreamMesh.colors32 == null || curStreamMesh.colors32.Length == 0)
            {
                curStreamMesh.colors32 = InitDefaultVertexColors32(curStreamMesh.vertexCount, brushSubMode == BrushSubMode.Weight);
                EditorUtility.SetDirty(curStreamMesh);
            }
        }

        /// <summary>将 stream mesh 赋给 MeshRenderer 并持久化，保证运行时也能加载。</summary>
        private void ApplyStreamMeshToRenderer(Mesh streamMesh)
        {
            var mr = GetMeshRenderer();
            if (mr == null) return;
            mr.additionalVertexStreams = streamMesh;
            EditorUtility.SetDirty(mr);
            if (PrefabUtility.IsPartOfPrefabInstance(mr.gameObject))
                PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
        }
        /// <summary>生成默认的 Color32 数组，体积缩小 75%。权重模式用单纯形中性色 (1/3,1/3,1/3)，非全黑。</summary>
        private static Color32[] InitDefaultVertexColors32(int count, bool weightMode = false)
        {
            var colors = new Color32[count];
            Color32 def = weightMode ? WeightNeutralColor32 : new Color32(255, 255, 255, 255);
            for (int i = 0; i < count; i++)
                colors[i] = def;
            return colors;
        }

        /// <summary>附加流只需 pos+color32，无需 triangles，避免 Asset 体积翻倍。</summary>
        private static Mesh CreateStreamMeshFromSource(Mesh source, string objectName = null, int instanceId = 0)
        {
            var baseName = string.IsNullOrEmpty(objectName) ? source.name : objectName + "_" + source.name;
            var stream = new Mesh { name = baseName + (instanceId != 0 ? "_" + instanceId.ToString("X") : "") + "_VertexStream" };

            // additionalVertexStreams 按顶点索引对应，必须保留顶点位置
            stream.vertices = source.vertices;
            // 不预填充顶点色，只在真正绘制时写入，避免 UV3 模式下误创建顶点色数据

            stream.MarkDynamic();
            return stream;
        }

        // ─── Scene Stream Database ───────────────────────────────────────────────

        /// <summary>
        /// 获取或创建 stream mesh 独立资产文件。
        /// 优先复用 SVTXObject.paintStreamMesh 上已有的合法引用，不存在时在
        /// [SceneDir]/[SceneName]_StreamMeshes/ 下创建新文件。
        /// 每个对象独立一个文件，场景流式加载时不会因单一 DB 把所有数据拖进内存。
        /// </summary>
        private Mesh GetOrCreateStreamMeshAsset(Mesh source, GameObject targetObj)
        {
            // 已有合法独立资产直接复用
            var svtx = targetObj != null ? targetObj.GetComponent<SVTXObject>() : null;
            if (svtx?.paintStreamMesh != null && svtx.paintStreamMesh.vertexCount == source.vertexCount)
            {
                if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(svtx.paintStreamMesh)))
                    return svtx.paintStreamMesh;
            }

            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                Debug.LogWarning("[Stream] 请先保存场景，再使用 Stream 功能。");
                return null;
            }

            var dir       = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var sceneName = System.IO.Path.GetFileNameWithoutExtension(scene.path);
            var meshDir   = $"{dir}/{sceneName}_StreamMeshes";
            if (!AssetDatabase.IsValidFolder(meshDir))
                AssetDatabase.CreateFolder(dir, $"{sceneName}_StreamMeshes");

            // 文件名：ObjectName_MeshName.asset，用于可读性；查找靠 SVTXObject 引用，不靠文件名
            var safeName  = (targetObj != null ? targetObj.name + "_" : "") + source.name;
            safeName      = string.Concat(safeName.Split(System.IO.Path.GetInvalidFileNameChars()));
            var assetPath = AssetDatabase.GenerateUniqueAssetPath($"{meshDir}/{safeName}.asset");

            var stream = CreateStreamMeshFromSource(source, targetObj != null ? targetObj.name : null,
                                                    targetObj != null ? targetObj.GetInstanceID() : 0);
            MeshUtility.SetMeshCompression(stream, ModelImporterMeshCompression.High);
            AssetDatabase.CreateAsset(stream, assetPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Stream] 已为 '{(targetObj != null ? targetObj.name : source.name)}' 创建独立 Stream Mesh：{assetPath}");
            return stream;
        }

        private Mesh GetOrCreateStreamMeshAsset(Mesh source) =>
            GetOrCreateStreamMeshAsset(source, m_active);

        /// <summary>删除独立 stream mesh 资产文件。</summary>
        private static void DeleteStreamMeshFile(Mesh streamMesh)
        {
            if (streamMesh == null) return;
            var path = AssetDatabase.GetAssetPath(streamMesh);
            if (!string.IsNullOrEmpty(path))
                AssetDatabase.DeleteAsset(path);
        }
        #endregion

        #region GUI Override
        protected override void OnImGUI()
        {
            // UV3Edit 模式完全跳过 base.OnImGUI()，避免渲染空的 Odin 属性面板
            if (currentPaintMode == PaintMode.UV3Edit)
            {
                DrawModeSelector();
                mainScrollPos = EditorGUILayout.BeginScrollView(mainScrollPos);
                if (m_active == null || !m_active.activeInHierarchy)
                    DrawNoSelectionUI();
                else
                    DrawUV3DecalSection();
                EditorGUILayout.EndScrollView();
                return;
            }

            base.OnImGUI();

            mainScrollPos = EditorGUILayout.BeginScrollView(mainScrollPos);

            if (m_active == null || !m_active.activeInHierarchy)
            {
                DrawNoSelectionUI();
                EditorGUILayout.EndScrollView();
                return;
            }

            DrawPaintModeToggle();

            if (!isPaintModeActive)
            {
                SirenixEditorGUI.InfoMessageBox("点击上方按钮启用绘制模式");
            }

            DrawQuickActions();
            DrawSaveExportSection();
            DrawKeyboardShortcuts();
            DrawMeshInfoSection();

            EditorGUILayout.EndScrollView();
        }

        private void DrawModeSelector()
        {
            // 与其他模式下 Odin [TitleGroup("绘制模式")][EnumToggleButtons] 保持相同外观
            SirenixEditorGUI.Title("绘制模式", null, TextAlignment.Left, true);
            var names = System.Enum.GetNames(typeof(PaintMode));
            var values = (PaintMode[])System.Enum.GetValues(typeof(PaintMode));
            EditorGUI.BeginChangeCheck();
            int cur = System.Array.IndexOf(values, currentPaintMode);
            int next = GUILayout.Toolbar(cur, names, EditorStyles.toolbarButton, GUILayout.Height(22f));
            if (EditorGUI.EndChangeCheck() && next != cur)
            {
                currentPaintMode = values[next];
                OnPaintModeChanged();
            }
        }

        private void DrawPaintModeToggle()
        {
            SirenixEditorGUI.BeginBox();
            GUI.backgroundColor = isPaintModeActive ? new Color(0.3f, 0.8f, 0.3f) : new Color(0.7f, 0.7f, 0.7f);
            
            string buttonText = isPaintModeActive ? "■ 绘制模式激活中 (点击退出)" : "▶ 启用绘制模式";
            if (GUILayout.Button(buttonText, GUILayout.Height(40)))
            {
                isPaintModeActive = !isPaintModeActive;
                if (isPaintModeActive)
                {
                    Tools.current = Tool.None;
                }
                else
                {
                    Tools.current = Tool.Move;
                }
            }
            
            GUI.backgroundColor = Color.white;
            SirenixEditorGUI.EndBox();
        }

        private void DrawNoSelectionUI()
        {
            SirenixEditorGUI.WarningMessageBox("请在场景中选择一个Mesh物体");
            
            if (hoveredObject != null)
            {
                EditorGUILayout.LabelField("鼠标悬停: " + hoveredObject.name);
                if (GUILayout.Button("绘制此物体"))
                {
                    Selection.activeGameObject = hoveredObject;
                    SetupMeshForPainting(hoveredObject);
                }
            }
        }

        private void DrawQuickActions()
        {
            if (useVertexStream && GetMeshRenderer() == null)
                SirenixEditorGUI.WarningMessageBox("Additional Vertex Stream 仅支持 MeshRenderer，当前物体为 SkinnedMeshRenderer。");
        }

        private void DrawSaveExportSection()
        {
            if (curMesh == null || m_active == null) return;

            showSaveExport = SirenixEditorGUI.Foldout(showSaveExport, "保存与导出");
            if (!showSaveExport) return;

            SirenixEditorGUI.BeginBox();

            if (useVertexStream)
            {
                SirenixEditorGUI.InfoMessageBox("Vertex Stream 模式不修改原 Mesh。需保存到 FBX/Asset 时，请先点击「Stream Color → Vertex Color」再使用下方功能。");
                EditorGUILayout.Space(4);
            }

            if (GUILayout.Button("保存并替换 源fbx文件", GUILayout.Height(25)))
            {
                SaveAndReplaceSourceFbx();
            }

            if (GUILayout.Button("另存为.fbx文件", GUILayout.Height(25)))
            {
                SaveAsFbxFile();
            }

            // 传递 LOD：下拉框按模型 LOD 层级动态生成选项，右侧为传递按钮
            DrawLodTransferRow();


            SirenixEditorGUI.EndBox();
        }

        /// <summary>仅在选中物体变化时重建，避免 Repaint 每帧分配 List。</summary>
        private void RebuildLodOptionsCache()
        {
            var obj      = m_active != null ? PrefabUtility.GetNearestPrefabInstanceRoot(m_active) : null;
            var lodGroup = obj != null ? obj.GetComponent<LODGroup>() : null;
            int lodCount = lodGroup != null ? lodGroup.lodCount : 0;
            if (lodCount == cachedLodGroupCount) return;
            cachedLodGroupCount = lodCount;

            var options = new List<string>(lodCount);
            for (int i = 1; i < lodCount; i++)
            {
                var parts = new System.Text.StringBuilder();
                for (int j = 1; j <= i; j++) { if (j > 1) parts.Append('+'); parts.Append("Lod").Append(j); }
                options.Add(parts.ToString());
            }
            cachedLodOptions = options.ToArray();
        }

        /// <summary>根据模型 LOD 层级动态生成下拉选项：4层→Lod1/Lod1+Lod2/Lod1+Lod2+Lod3；3层→Lod1/Lod1+Lod2；2层→Lod1</summary>
        private void DrawLodTransferRow()
        {
            GUILayout.BeginHorizontal();
            bool canStreamLod = GetLodTransferColorSourceMesh() != null;
            if (cachedLodOptions.Length == 0)
            {
                EditorGUILayout.PrefixLabel("传递到LOD");
                EditorGUILayout.LabelField("（无 LOD 或仅 LOD0）", EditorStyles.miniLabel);
            }
            else
            {
                transferLodMaxIndex = Mathf.Clamp(transferLodMaxIndex, 1, cachedLodOptions.Length);
                int selected = EditorGUILayout.Popup("传递到", transferLodMaxIndex - 1, cachedLodOptions);
                transferLodMaxIndex = selected + 1;
            }
            EditorGUILayout.LabelField(canStreamLod ? "色源:Stream" : "色源:Mesh", EditorStyles.miniLabel, GUILayout.Width(72));
            
            EditorGUI.BeginDisabledGroup(!canStreamLod);
            if (GUILayout.Button(new GUIContent("Stream→LOD", "将 LOD0 的 Additional Vertex Stream 顶点色按最近邻写入各子 LOD 的 Stream（不修改原 Mesh）"), GUILayout.Height(22), GUILayout.Width(88)))
                TransferStreamVertexColorsToChildLods();
            EditorGUI.EndDisabledGroup();

            if (GUILayout.Button(new GUIContent("替换FBX", "将顶点色烘焙进子 LOD Mesh 资产并写回 FBX（Stream 时色源优先用 LOD0 Stream）"), GUILayout.Height(22), GUILayout.Width(70)))
                TransferColorsToAllLodsReplaceFbx();

            GUILayout.EndHorizontal();
        }

        /// <summary>LOD 传递时顶点色来源：优先 LOD0 的 Additional Stream（顶点数与 LOD0 Mesh 一致且有颜色）。</summary>
        private Mesh GetLodTransferColorSourceMesh()
        {
            if (curMesh == null || m_target == null) return null;
            Mesh stream = curStreamMesh != null ? curStreamMesh : m_target.paintStreamMesh;
            if (stream == null || stream.vertexCount != curMesh.vertexCount) return null;
            bool hasColors = (stream.colors != null && stream.colors.Length > 0)
                || (stream.colors32 != null && stream.colors32.Length > 0);
            return hasColors ? stream : null;
        }

        private void DrawMeshInfoSection()
        {
            SirenixEditorGUI.BeginBox("状态 / 网格信息");
            EditorGUILayout.LabelField("当前目标", currentTarget);
            // 网格信息
            if (curMesh != null)
            {
                EditorGUILayout.LabelField("顶点数", curMesh.vertexCount.ToString());
                EditorGUILayout.LabelField("三角形数", cachedTriCount.ToString());
                if (useVertexStream)
                {
                    bool hasStream = curStreamMesh != null && curStreamMesh.colors32 != null && curStreamMesh.colors32.Length > 0;
                    EditorGUILayout.LabelField("顶点色(Stream)", hasStream ? "✓ 已绘制" : "✗ 未绘制");
                }
                else
                {
                    bool hasColors = curMesh.colors != null && curMesh.colors.Length > 0;
                    EditorGUILayout.LabelField("顶点颜色", hasColors ? "✓ 已绘制" : "✗ 未绘制");
                }
            }

            SirenixEditorGUI.EndBox();
        }

        private void DrawKeyboardShortcuts()
        {
            showKeyboardShortcuts = SirenixEditorGUI.Foldout(showKeyboardShortcuts, "键盘快捷键");
            if (showKeyboardShortcuts)
            {
                SirenixEditorGUI.BeginBox();
                EditorGUILayout.LabelField("左键拖拽", "绘制");
                EditorGUILayout.LabelField("Ctrl + 拖拽", "调整大小");
                EditorGUILayout.LabelField("Shift + 拖拽", "调整强度");
                EditorGUILayout.LabelField("Ctrl+Shift + 拖拽", "调整衰减");
                EditorGUILayout.LabelField("[/]", "减小/增大笔刷");
                SirenixEditorGUI.EndBox();
            }
        }
        #endregion

        #region Scene GUI
        void OnSceneGUI(SceneView sceneView)
        {
            if (currentPaintMode == PaintMode.UV3Edit) return;
            DetectHoveredObject();
            
            if (!isPaintModeActive)
            {
                return;
            }

            mousePos = Event.current.mousePosition;

            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            
            bool isHit = false;
            Ray worldRay = HandleUtility.GUIPointToWorldRay(mousePos);
            
            if (m_active != null && curMesh != null)
            {
                Matrix4x4 mtx = m_active.transform.localToWorldMatrix;
                RaycastHit tempHit;
                isHit = RXLookingGlass.IntersectRayMesh(worldRay, curMesh, mtx, out tempHit);
                
                if (isHit)
                {
                    if (!changingBrushValue)
                    {
                        curHit = tempHit;
                    }
                    
                    if (isPainting && m_active.activeInHierarchy && !changingBrushValue)
                    {
                        PerformPaint();
                    }
                }
            }

            if ((isHit || changingBrushValue) && showBrushPreview)
            {
                DrawEnhancedBrushPreview();
            }

            ProcessInputs();

            // 仅在绘制或需要笔刷预览时请求 Scene 重绘，避免每帧 Repaint 造成卡顿
            if (sceneView != null && (isPainting || ((isHit || changingBrushValue) && showBrushPreview)))
                sceneView.Repaint();
        }

        private void DetectHoveredObject()
        {
            if (isPaintModeActive) return;
            
            Ray ray = HandleUtility.GUIPointToWorldRay(Event.current.mousePosition);
            GameObject newHover = null;
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                if (hit.collider.GetComponent<MeshFilter>() != null || hit.collider.GetComponent<SkinnedMeshRenderer>() != null)
                    newHover = hit.collider.gameObject;
            }
            if (newHover != hoveredObject)
            {
                hoveredObject = newHover;
                Repaint();
            }
        }

        private void DrawEnhancedBrushPreview()
        {
            Color brushColor = GetBrushPreviewColor();
            
            // 外圈 - 最大半径
            Handles.color = new Color(brushColor.r, brushColor.g, brushColor.b, 0.2f);
            Handles.DrawWireDisc(curHit.point, curHit.normal, brushSize);
            
            // 内圈 - 衰减起始
            float falloffRadius = brushSize * (1f - brushFalloff);
            Handles.color = new Color(brushColor.r, brushColor.g, brushColor.b, 0.4f);
            Handles.DrawWireDisc(curHit.point, curHit.normal, falloffRadius);
            
            // 实心圆盘
            Handles.color = new Color(brushColor.r, brushColor.g, brushColor.b, 0.15f);
            Handles.DrawSolidDisc(curHit.point, curHit.normal, brushSize);
            
            // 中心点
            Handles.color = brushColor;
            Handles.DrawSolidDisc(curHit.point, curHit.normal, 0.02f);
            
            Handles.BeginGUI();
            if (brushInfoStyle == null)
            {
                brushInfoStyle = new GUIStyle(GUI.skin.box);
                brushInfoStyle.normal.textColor = Color.white;
                brushInfoStyle.fontSize = 10;
            }
            Vector2 screenPos = HandleUtility.WorldToGUIPoint(curHit.point);
            GUI.Box(new Rect(screenPos.x + 15, screenPos.y - 30, 150, 60),
                    $"Size: {brushSize:F2}\nStrength: {brushStrength:F2}\nFalloff: {brushFalloff:F2}",
                    brushInfoStyle);
            Handles.EndGUI();
        }

        private Color GetBrushPreviewColor()
        {
            if (currentBrushMode == BrushMode.Erase)
                return Color.red;
            else if (currentBrushMode == BrushMode.Smooth)
                return Color.yellow;
            else if (brushSubMode == BrushSubMode.FreeColor)
                return paintColor;
            else
                return Color.cyan;
        }
        #endregion

        #region Input Handling
        void ProcessInputs()
        {
            if (m_active == null) return;
            
            Event e = Event.current;
            mousePos = e.mousePosition;
            
            // 键盘快捷键
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.LeftBracket)
                {
                    brushSize = Mathf.Max(MinBrushSize, brushSize - 0.1f);
                    e.Use();
                }
                else if (e.keyCode == KeyCode.RightBracket)
                {
                    brushSize = Mathf.Min(MaxBrushSize, brushSize + 0.1f);
                    e.Use();
                }
            }
            
            if (e.type == EventType.MouseUp)
            {
                if (isPainting && useVertexStream && curStreamMesh != null)
                    EditorUtility.SetDirty(curStreamMesh);
                changingBrushValue = false;
                isPainting = false;
            }
            
            if (lastMousePos == mousePos)
            {
                isPainting = false;
            }
            
            if (isPaintModeActive)
            {
                if (e.type == EventType.MouseDrag && e.control && e.button == 0 && !e.shift)
                {
                    brushSize += e.delta.x * 0.01f;
                    brushSize = Mathf.Clamp(brushSize, MinBrushSize, MaxBrushSize);
                    changingBrushValue = true;
                    Repaint();
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && !e.control && e.button == 0 && e.shift)
                {
                    brushStrength += e.delta.x * 0.005f;
                    brushStrength = Mathf.Clamp01(brushStrength);
                    changingBrushValue = true;
                    Repaint();
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && e.control && e.button == 0 && e.shift)
                {
                    brushFalloff += e.delta.x * 0.005f;
                    brushFalloff = Mathf.Clamp01(brushFalloff);
                    changingBrushValue = true;
                    Repaint();
                    e.Use();
                }
                else if ((e.type == EventType.MouseDrag || e.type == EventType.MouseDown) && !e.control && e.button == 0 && !e.shift && !e.alt)
                {
                    isPainting = true;
                    if (e.type == EventType.MouseDown)
                    {
                        isRecord = true;
                    }
                    e.Use();
                }
            }
            
            lastMousePos = mousePos;
        }
        #endregion

        #region Painting
        private void PerformPaint()
        {
            if (brushSubMode == BrushSubMode.Weight)
            {
                if (useVertexStream) PaintVertexWeightStream();
                else PaintVertexWeight();
            }
            else
            {
                if (useVertexStream) PaintVertexColorStream();
                else PaintVertexColor();
            }
        }

        /// <summary>若 R+G+B&gt;0 则投影到单纯形（和为 1）；全 0 保持，供首次向角点绘制。</summary>
        private static void NormalizeRgbToSimplexIfNonZero(ref float r, ref float g, ref float b)
        {
            float s = r + g + b;
            if (s > 1e-5f)
            {
                r /= s;
                g /= s;
                b /= s;
            }
        }

        /// <summary>投影到单纯形；全 0 时退化为均匀分布。</summary>
        private static void NormalizeRgbToSimplexFinal(ref float r, ref float g, ref float b)
        {
            float s = r + g + b;
            if (s > 1e-5f)
            {
                r /= s;
                g /= s;
                b /= s;
            }
            else
            {
                float u = 1f / 3f;
                r = g = b = u;
            }
        }

        /// <summary>主通道最大为 w 时单纯形上的目标点（另两通道各 (1-w)/2）。</summary>
        private static void GetRgbCornerForChannel(int rgbChannel, float w, out float cr, out float cg, out float cb)
        {
            w = Mathf.Clamp01(w);
            float h = (1f - w) * 0.5f;
            if (rgbChannel == 0) { cr = w; cg = h; cb = h; }
            else if (rgbChannel == 1) { cr = h; cg = w; cb = h; }
            else { cr = h; cg = h; cb = w; }
        }

        /// <summary>RGB 作为归一化三元权重：绘制时向角点 (w,(1-w)/2,(1-w)/2) 等插值；擦除时向对边投影。之后保证 R+G+B=1。</summary>
        private static void ApplyRgbWeightSimplex(ref float r, ref float g, ref float b, int rgbChannel, float t, bool erase, float weightValue)
        {
            if (t <= 0f) return;
            NormalizeRgbToSimplexIfNonZero(ref r, ref g, ref b);
            const float eps = 1e-5f;

            if (erase)
            {
                float tr, tg, tb;
                if (rgbChannel == 0)
                {
                    float gb = g + b;
                    if (gb < eps) { tr = 0f; tg = 0.5f; tb = 0.5f; }
                    else { tr = 0f; tg = g / gb; tb = b / gb; }
                }
                else if (rgbChannel == 1)
                {
                    float rb = r + b;
                    if (rb < eps) { tr = 0.5f; tg = 0f; tb = 0.5f; }
                    else { tr = r / rb; tg = 0f; tb = b / rb; }
                }
                else
                {
                    float rg = r + g;
                    if (rg < eps) { tr = 0.5f; tg = 0.5f; tb = 0f; }
                    else { tr = r / rg; tg = g / rg; tb = 0f; }
                }

                r = Mathf.Lerp(r, tr, t);
                g = Mathf.Lerp(g, tg, t);
                b = Mathf.Lerp(b, tb, t);
            }
            else
            {
                GetRgbCornerForChannel(rgbChannel, weightValue, out float cr, out float cg, out float cb);
                r = (1f - t) * r + t * cr;
                g = (1f - t) * g + t * cg;
                b = (1f - t) * b + t * cb;
            }

            NormalizeRgbToSimplexFinal(ref r, ref g, ref b);
        }

        /// <summary>基于 curMesh 三角面构建顶点邻接表（与 Stream 顶点索引一致）。</summary>
        private void EnsureVertexNeighborsForMesh(Mesh mesh)
        {
            if (mesh == null) return;
            if (cachedNeighborMesh == mesh && vertexNeighborsCache != null && vertexNeighborsCache.Length == mesh.vertexCount)
                return;

            int vc = mesh.vertexCount;
            var sets = new HashSet<int>[vc];
            for (int i = 0; i < vc; i++)
                sets[i] = new HashSet<int>();

            int[] tris = mesh.triangles;
            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                AddNeighborEdge(sets, i0, i1);
                AddNeighborEdge(sets, i0, i2);
                AddNeighborEdge(sets, i1, i0);
                AddNeighborEdge(sets, i1, i2);
                AddNeighborEdge(sets, i2, i0);
                AddNeighborEdge(sets, i2, i1);
            }

            vertexNeighborsCache = new List<int>[vc];
            for (int i = 0; i < vc; i++)
                vertexNeighborsCache[i] = new List<int>(sets[i]);

            cachedNeighborMesh = mesh;
        }

        private static void AddNeighborEdge(HashSet<int>[] sets, int a, int b)
        {
            if (a == b) return;
            sets[a].Add(b);
        }

        void PaintVertexColor()
        {
            if (m_active == null || curMesh == null) return;
            EnsureSVTXObjectBeforePaint();

            if (isRecord) { m_target.PushUndo(); isRecord = false; }

            int vc = curMesh.vertexCount;
            if (paintVertCache.Count != vc)
            {
                paintVertCache.Clear();
                curMesh.GetVertices(paintVertCache);
            }
            if (paintColorCache.Count != vc)
            {
                paintColorCache.Clear();
                curMesh.GetColors(paintColorCache);
                if (paintColorCache.Count == 0)
                    for (int i = 0; i < vc; i++) paintColorCache.Add(Color.white);
            }

            Color targetColor = GetTargetColor();
            var tr = m_target.transform;
            for (int i = 0; i < vc; i++)
            {
                float distance = (tr.TransformPoint(paintVertCache[i]) - curHit.point).magnitude;
                if (distance > brushSize) continue;
                paintColorCache[i] = BlendColor(paintColorCache[i], targetColor, CalculateFalloff(distance) * brushStrength);
            }

            curMesh.SetColors(paintColorCache);
        }

        void PaintVertexColorStream()
        {
            if (m_active == null || curMesh == null || GetMeshRenderer() == null) return;
            EnsureStreamMeshBeforePaint();
            if (curStreamMesh == null) return;

            if (isRecord)
            {
                Undo.RegisterCompleteObjectUndo(curStreamMesh, "Vertex Stream Paint");
                isRecord = false;
            }

            int vc = curStreamMesh.vertexCount;
            if (streamVertCache.Count != vc)
            {
                streamVertCache.Clear();
                curStreamMesh.GetVertices(streamVertCache);
            }
            if (streamColorCache.Count != vc)
            {
                streamColorCache.Clear();
                curStreamMesh.GetColors(streamColorCache);
                if (streamColorCache.Count == 0)
                {
                    for (int i = 0; i < vc; i++) streamColorCache.Add(new Color32(255, 255, 255, 255));
                }
            }

            var tr = m_target.transform;
            for (int i = 0; i < vc; i++)
            {
                Vector3 vertPos = tr.TransformPoint(streamVertCache[i]);
                float distance = (vertPos - curHit.point).magnitude;

                if (distance > brushSize) continue;

                float falloff = CalculateFalloff(distance);
                float strength = falloff * brushStrength;

                Color targetColor = GetTargetColor();
                // 读写统一使用 Color32，避免隐式转换带来的性能损耗
                streamColorCache[i] = (Color32)BlendColor((Color)streamColorCache[i], targetColor, strength);
            }

            curStreamMesh.SetColors(streamColorCache);
        }

        void PaintVertexWeight()
        {
            if (m_active == null || curMesh == null) return;
            EnsureSVTXObjectBeforePaint();

            if (isRecord) { m_target.PushUndo(); isRecord = false; }

            int vc = curMesh.vertexCount;
            if (paintVertCache.Count != vc)
            {
                paintVertCache.Clear();
                curMesh.GetVertices(paintVertCache);
            }
            if (paintColorCache.Count != vc)
            {
                paintColorCache.Clear();
                curMesh.GetColors(paintColorCache);
                if (paintColorCache.Count == 0)
                {
                    for (int i = 0; i < vc; i++) paintColorCache.Add(WeightNeutralColor);
                }
            }

            int   channel = selectedWeightChannel;
            var   tr      = m_target.transform;

            // Alpha：不参与 R+G+B=1，单独通道
            if (channel == 3)
            {
                if (currentBrushMode == BrushMode.Smooth)
                {
                    EnsureVertexNeighborsForMesh(curMesh);
                    if (weightChannelScratch == null || weightChannelScratch.Length != vc)
                        weightChannelScratch = new float[vc];
                    for (int i = 0; i < vc; i++)
                        weightChannelScratch[i] = paintColorCache[i].a;

                    for (int i = 0; i < vc; i++)
                    {
                        float distance = (tr.TransformPoint(paintVertCache[i]) - curHit.point).magnitude;
                        if (distance > brushSize) continue;
                        float influence = CalculateFalloff(distance) * brushStrength;
                        var neigh = vertexNeighborsCache[i];
                        if (neigh == null || neigh.Count == 0) continue;

                        float sum = 0f;
                        for (int k = 0; k < neigh.Count; k++)
                            sum += weightChannelScratch[neigh[k]];
                        float avg = sum / neigh.Count;
                        float cur = weightChannelScratch[i];
                        float newVal = Mathf.Lerp(cur, avg, influence);
                        Color c = paintColorCache[i];
                        c.a = newVal;
                        paintColorCache[i] = c;
                    }

                    curMesh.SetColors(paintColorCache);
                    return;
                }

                float targetA = currentBrushMode == BrushMode.Erase ? 0f : weightValue;
                for (int i = 0; i < vc; i++)
                {
                    float distance = (tr.TransformPoint(paintVertCache[i]) - curHit.point).magnitude;
                    if (distance > brushSize) continue;
                    float t = Mathf.Clamp01(CalculateFalloff(distance) * brushStrength);
                    Color c = paintColorCache[i];
                    c.a = Mathf.Lerp(c.a, targetA, t);
                    paintColorCache[i] = c;
                }

                curMesh.SetColors(paintColorCache);
                return;
            }

            // RGB：单纯形 R+G+B=1；t = Falloff×BrushStrength，主通道上限由 weightValue 决定
            if (currentBrushMode == BrushMode.Smooth)
            {
                EnsureVertexNeighborsForMesh(curMesh);
                if (weightRgbScratch == null || weightRgbScratch.Length != vc * 3)
                    weightRgbScratch = new float[vc * 3];
                for (int i = 0; i < vc; i++)
                {
                    Color cc = paintColorCache[i];
                    float r = cc.r, g = cc.g, b = cc.b;
                    NormalizeRgbToSimplexIfNonZero(ref r, ref g, ref b);
                    weightRgbScratch[i * 3 + 0] = r;
                    weightRgbScratch[i * 3 + 1] = g;
                    weightRgbScratch[i * 3 + 2] = b;
                }

                for (int i = 0; i < vc; i++)
                {
                    float distance = (tr.TransformPoint(paintVertCache[i]) - curHit.point).magnitude;
                    if (distance > brushSize) continue;
                    float influence = CalculateFalloff(distance) * brushStrength;
                    var neigh = vertexNeighborsCache[i];
                    if (neigh == null || neigh.Count == 0) continue;

                    float sumR = 0f, sumG = 0f, sumB = 0f;
                    for (int k = 0; k < neigh.Count; k++)
                    {
                        int j = neigh[k];
                        sumR += weightRgbScratch[j * 3 + 0];
                        sumG += weightRgbScratch[j * 3 + 1];
                        sumB += weightRgbScratch[j * 3 + 2];
                    }

                    float inv = 1f / neigh.Count;
                    float avgR = sumR * inv, avgG = sumG * inv, avgB = sumB * inv;

                    Color cc = paintColorCache[i];
                    float r = cc.r, g = cc.g, b = cc.b;
                    NormalizeRgbToSimplexIfNonZero(ref r, ref g, ref b);
                    r = Mathf.Lerp(r, avgR, influence);
                    g = Mathf.Lerp(g, avgG, influence);
                    b = Mathf.Lerp(b, avgB, influence);
                    NormalizeRgbToSimplexFinal(ref r, ref g, ref b);
                    cc.r = r;
                    cc.g = g;
                    cc.b = b;
                    paintColorCache[i] = cc;
                }

                curMesh.SetColors(paintColorCache);
                return;
            }

            bool erase = currentBrushMode == BrushMode.Erase;
            for (int i = 0; i < vc; i++)
            {
                float distance = (tr.TransformPoint(paintVertCache[i]) - curHit.point).magnitude;
                if (distance > brushSize) continue;
                float t = Mathf.Clamp01(CalculateFalloff(distance) * brushStrength);
                Color c = paintColorCache[i];
                float r = c.r, g = c.g, b = c.b;
                float a = c.a;
                ApplyRgbWeightSimplex(ref r, ref g, ref b, channel, t, erase, weightValue);
                c.r = r;
                c.g = g;
                c.b = b;
                c.a = a;
                paintColorCache[i] = c;
            }

            curMesh.SetColors(paintColorCache);
        }

        void PaintVertexWeightStream()
        {
            if (m_active == null || curMesh == null || GetMeshRenderer() == null) return;
            EnsureStreamMeshBeforePaint();
            if (curStreamMesh == null) return;

            if (isRecord)
            {
                Undo.RegisterCompleteObjectUndo(curStreamMesh, "Vertex Stream Weight Paint");
                isRecord = false;
            }

            int vc = curStreamMesh.vertexCount;
            if (streamVertCache.Count != vc)
            {
                streamVertCache.Clear();
                curStreamMesh.GetVertices(streamVertCache);
            }
            if (streamColorCache.Count != vc)
            {
                streamColorCache.Clear();
                curStreamMesh.GetColors(streamColorCache);
                if (streamColorCache.Count == 0)
                {
                    for (int i = 0; i < vc; i++) streamColorCache.Add(WeightNeutralColor32);
                }
            }

            int channel = selectedWeightChannel;
            var tr      = m_target.transform;

            if (channel == 3)
            {
                if (currentBrushMode == BrushMode.Smooth)
                {
                    EnsureVertexNeighborsForMesh(curMesh);
                    if (weightChannelScratch == null || weightChannelScratch.Length != vc)
                        weightChannelScratch = new float[vc];
                    for (int i = 0; i < vc; i++)
                        weightChannelScratch[i] = ((Color)streamColorCache[i]).a;

                    for (int i = 0; i < vc; i++)
                    {
                        float distance = (tr.TransformPoint(streamVertCache[i]) - curHit.point).magnitude;
                        if (distance > brushSize) continue;
                        float influence = CalculateFalloff(distance) * brushStrength;
                        var neigh = vertexNeighborsCache[i];
                        if (neigh == null || neigh.Count == 0) continue;

                        float sum = 0f;
                        for (int k = 0; k < neigh.Count; k++)
                            sum += weightChannelScratch[neigh[k]];
                        float avg = sum / neigh.Count;
                        float cur = weightChannelScratch[i];
                        float newVal = Mathf.Lerp(cur, avg, influence);
                        Color c = (Color)streamColorCache[i];
                        c.a = newVal;
                        streamColorCache[i] = (Color32)c;
                    }

                    curStreamMesh.SetColors(streamColorCache);
                    return;
                }

                float targetA = currentBrushMode == BrushMode.Erase ? 0f : weightValue;
                for (int i = 0; i < vc; i++)
                {
                    float distance = (tr.TransformPoint(streamVertCache[i]) - curHit.point).magnitude;
                    if (distance > brushSize) continue;
                    float t = Mathf.Clamp01(CalculateFalloff(distance) * brushStrength);
                    Color c = (Color)streamColorCache[i];
                    c.a = Mathf.Lerp(c.a, targetA, t);
                    streamColorCache[i] = (Color32)c;
                }

                curStreamMesh.SetColors(streamColorCache);
                return;
            }

            if (currentBrushMode == BrushMode.Smooth)
            {
                EnsureVertexNeighborsForMesh(curMesh);
                if (weightRgbScratch == null || weightRgbScratch.Length != vc * 3)
                    weightRgbScratch = new float[vc * 3];
                for (int i = 0; i < vc; i++)
                {
                    Color cc = (Color)streamColorCache[i];
                    float r = cc.r, g = cc.g, b = cc.b;
                    NormalizeRgbToSimplexIfNonZero(ref r, ref g, ref b);
                    weightRgbScratch[i * 3 + 0] = r;
                    weightRgbScratch[i * 3 + 1] = g;
                    weightRgbScratch[i * 3 + 2] = b;
                }

                for (int i = 0; i < vc; i++)
                {
                    float distance = (tr.TransformPoint(streamVertCache[i]) - curHit.point).magnitude;
                    if (distance > brushSize) continue;
                    float influence = CalculateFalloff(distance) * brushStrength;
                    var neigh = vertexNeighborsCache[i];
                    if (neigh == null || neigh.Count == 0) continue;

                    float sumR = 0f, sumG = 0f, sumB = 0f;
                    for (int k = 0; k < neigh.Count; k++)
                    {
                        int j = neigh[k];
                        sumR += weightRgbScratch[j * 3 + 0];
                        sumG += weightRgbScratch[j * 3 + 1];
                        sumB += weightRgbScratch[j * 3 + 2];
                    }

                    float inv = 1f / neigh.Count;
                    float avgR = sumR * inv, avgG = sumG * inv, avgB = sumB * inv;

                    Color cc = (Color)streamColorCache[i];
                    float r = cc.r, g = cc.g, b = cc.b;
                    NormalizeRgbToSimplexIfNonZero(ref r, ref g, ref b);
                    r = Mathf.Lerp(r, avgR, influence);
                    g = Mathf.Lerp(g, avgG, influence);
                    b = Mathf.Lerp(b, avgB, influence);
                    NormalizeRgbToSimplexFinal(ref r, ref g, ref b);
                    cc.r = r;
                    cc.g = g;
                    cc.b = b;
                    streamColorCache[i] = (Color32)cc;
                }

                curStreamMesh.SetColors(streamColorCache);
                return;
            }

            bool erase = currentBrushMode == BrushMode.Erase;
            for (int i = 0; i < vc; i++)
            {
                float distance = (tr.TransformPoint(streamVertCache[i]) - curHit.point).magnitude;
                if (distance > brushSize) continue;
                float t = Mathf.Clamp01(CalculateFalloff(distance) * brushStrength);
                Color c = (Color)streamColorCache[i];
                float r = c.r, g = c.g, b = c.b;
                float a = c.a;
                ApplyRgbWeightSimplex(ref r, ref g, ref b, channel, t, erase, weightValue);
                c.r = r;
                c.g = g;
                c.b = b;
                c.a = a;
                streamColorCache[i] = (Color32)c;
            }
            curStreamMesh.SetColors(streamColorCache);
        }

        private float CalculateFalloff(float distance)
        {
            float normalizedDist = distance / brushSize;
            float falloffStart = 1f - brushFalloff;
            
            if (normalizedDist <= falloffStart)
                return 1f;
            
            float falloffRange = brushFalloff;
            if (falloffRange < 0.001f) return 1f;
            
            float t = (normalizedDist - falloffStart) / falloffRange;
            return 1f - Mathf.Clamp01(t);
        }

        private Color GetTargetColor()
        {
            if (currentBrushMode == BrushMode.Erase)
                return Color.black;
            
            return new Color(
                channelR ? paintColor.r : 0f,
                channelG ? paintColor.g : 0f,
                channelB ? paintColor.b : 0f,
                channelA ? paintColor.a : 0f
            );
        }

        private Color BlendColor(Color current, Color target, float strength)
        {
            if (currentBrushMode == BrushMode.Smooth)
            {
                return current;
            }
            
            return new Color(
                channelR ? Mathf.Lerp(current.r, target.r, strength) : current.r,
                channelG ? Mathf.Lerp(current.g, target.g, strength) : current.g,
                channelB ? Mathf.Lerp(current.b, target.b, strength) : current.b,
                channelA ? Mathf.Lerp(current.a, target.a, strength) : current.a
            );
        }

        void FillVertexColor()
        {
            if (curMesh == null) return;
            EnsureSVTXObjectBeforePaint();
            m_target.PushUndo();

            int vc = curMesh.vertexCount;
            paintColorCache.Clear();
            Color fill = GetTargetColor();
            for (int i = 0; i < vc; i++) paintColorCache.Add(fill);
            curMesh.SetColors(paintColorCache);
        }

        void FillWeightChannel()
        {
            if (useVertexStream)
            {
                FillWeightChannelStream();
                return;
            }
            if (curMesh == null) return;
            EnsureSVTXObjectBeforePaint();
            m_target.PushUndo();

            int vc = curMesh.vertexCount;
            if (paintColorCache.Count != vc)
            {
                paintColorCache.Clear();
                curMesh.GetColors(paintColorCache);
                if (paintColorCache.Count == 0)
                {
                    for (int i = 0; i < vc; i++) paintColorCache.Add(WeightNeutralColor);
                }
            }
            int channel = selectedWeightChannel;
            for (int i = 0; i < vc; i++)
            {
                Color c = paintColorCache[i];
                if (channel <= 2)
                {
                    float na = c.a;
                    float w = Mathf.Clamp01(weightValue);
                    float h = (1f - w) * 0.5f;
                    if (channel == 0) c = new Color(w, h, h, na);
                    else if (channel == 1) c = new Color(h, w, h, na);
                    else c = new Color(h, h, w, na);
                }
                else
                    c.a = weightValue;
                paintColorCache[i] = c;
            }
            curMesh.SetColors(paintColorCache);
        }

        void FillWeightChannelStream()
        {
            if (curMesh == null || GetMeshRenderer() == null) return;
            EnsureStreamMeshBeforePaint();
            if (curStreamMesh == null) return;

            Undo.RegisterCompleteObjectUndo(curStreamMesh, "Fill Vertex Stream Weight");

            int vc = curStreamMesh.vertexCount;
            streamColorCache.Clear();
            curStreamMesh.GetColors(streamColorCache);
            if (streamColorCache.Count == 0)
            {
                for (int i = 0; i < vc; i++) streamColorCache.Add(WeightNeutralColor32);
            }

            int channel = selectedWeightChannel;
            for (int i = 0; i < vc; i++)
            {
                Color c = (Color)streamColorCache[i];
                if (channel <= 2)
                {
                    float na = c.a;
                    float w = Mathf.Clamp01(weightValue);
                    float h = (1f - w) * 0.5f;
                    if (channel == 0) c = new Color(w, h, h, na);
                    else if (channel == 1) c = new Color(h, w, h, na);
                    else c = new Color(h, h, w, na);
                }
                else
                    c.a = weightValue;
                streamColorCache[i] = (Color32)c;
            }
            curStreamMesh.SetColors(streamColorCache);
            EditorUtility.SetDirty(curStreamMesh);
        }

        void ClearAllColors()
        {
            // 必须同步清空缓存，否则下次绘制仍认为 Count==vc 而跳过 GetColors，把旧数据写回 Mesh
            paintColorCache.Clear();
            streamColorCache.Clear();
            weightChannelScratch = null;
            weightRgbScratch = null;

            if (useVertexStream)
            {
                if (curStreamMesh == null) return;
                EnsureStreamMeshBeforePaint();
                Undo.RegisterCompleteObjectUndo(curStreamMesh, "Clear Vertex Stream");
                curStreamMesh.colors32 = null;
                EditorUtility.SetDirty(curStreamMesh);
                TryAutoDeleteStreamIfEmpty(curStreamMesh);
                return;
            }
            else
            {
                if (curMesh == null) return;
                EnsureSVTXObjectBeforePaint();
                m_target.PushUndo();
                curMesh.colors = new Color[0];
            }
        }

        void FillVertexColorStream()
        {
            if (curMesh == null || GetMeshRenderer() == null) return;
            EnsureStreamMeshBeforePaint();
            if (curStreamMesh == null) return;
            Undo.RegisterCompleteObjectUndo(curStreamMesh, "Fill Vertex Stream");
            var fillColor32 = (Color32)GetTargetColor();
            var colors = new Color32[curStreamMesh.vertexCount];
            for (int i = 0; i < colors.Length; i++)
                colors[i] = fillColor32;
            curStreamMesh.colors32 = colors;
            EditorUtility.SetDirty(curStreamMesh);
        }

        void ApplyMeshColorsToStream()
        {
            if (curMesh == null) return;
            EnsureStreamMeshBeforePaint();
            if (curStreamMesh == null) return;
            if (curMesh.vertexCount != curStreamMesh.vertexCount) { Debug.LogWarning("顶点数不匹配"); return; }

            var src = curMesh.colors32;
            if (src == null || src.Length == 0)
            {
                Debug.LogWarning("[Stream] 底层 Mesh 没有顶点色数据。");
                return;
            }

            Undo.RegisterCompleteObjectUndo(curStreamMesh, "Apply Mesh Colors To Stream");
            curStreamMesh.colors32 = (Color32[])src.Clone();
            EditorUtility.SetDirty(curStreamMesh);
            streamColorCache.Clear();
            Debug.Log("[Stream] 已将底层 Mesh 顶点色复制到 Stream。");
        }

        void ApplyStreamToMesh()
        {
            if (curStreamMesh == null || curMesh == null) return;
            if (curStreamMesh.vertexCount != curMesh.vertexCount) { Debug.LogWarning("顶点数不匹配"); return; }
            EnsureSVTXObjectBeforePaint();
            m_target.PushUndo();
            curMesh.colors32 = (Color32[])curStreamMesh.colors32.Clone();
            EditorUtility.SetDirty(curMesh);
            DeleteStreamMeshAsset();
            Debug.Log("已将 VertexStream 应用到底层 Mesh，Stream Asset 已删除");
        }

        /// <summary>清除 MeshRenderer 引用、SVTXObject 引用，并从磁盘删除 Stream Asset 文件。</summary>
        private void DeleteStreamMeshAsset()
        {
            var mr = GetMeshRenderer();
            if (mr != null)
            {
                mr.additionalVertexStreams = null;
                EditorUtility.SetDirty(mr);
                if (PrefabUtility.IsPartOfPrefabInstance(mr.gameObject))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
            }

            DeleteStreamMeshFile(curStreamMesh);

            if (m_target != null) m_target.paintStreamMesh = null;
            curStreamMesh = null;
            streamVertCache.Clear();
            streamColorCache.Clear();
        }
        #endregion

        #region Save & Export

        /// <summary>从 curMesh 解析源 FBX 路径和对应 Prefab。</summary>
        private bool TryGetSourceFbx(out string fbxPath, out GameObject fbxPrefab)
        {
            fbxPath   = null;
            fbxPrefab = null;
            if (curMesh == null) return false;
            var meshPath = AssetDatabase.GetAssetPath(curMesh);
            if (string.IsNullOrEmpty(meshPath)) { Debug.LogWarning("无法获取Mesh资源路径"); return false; }
            fbxPath   = AssetImporter.GetAtPath(meshPath).assetPath;
            fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbxPrefab == null) { Debug.LogWarning("无法加载原始FBX"); return false; }
            return true;
        }

        /// <summary>实例化 FBX Prefab → 准备材质 → 导出 → 清理。三处导出共用此方法。</summary>
        private static void DoExportFbx(string destPath, GameObject fbxPrefab)
        {
            var tempObj = Object.Instantiate(fbxPrefab);
            tempObj.hideFlags = HideFlags.HideAndDontSave;
            tempObj.name      = fbxPrefab.name;
            Material[] tempMats = null;
            try
            {
                PrepareExportMaterials(tempObj, fbxPrefab, ref tempMats);
                UnityEditor.Formats.Fbx.Exporter.ModelExporter.ExportObject(destPath, tempObj);
            }
            finally
            {
                if (tempMats != null) foreach (var m in tempMats) Object.DestroyImmediate(m);
                Object.DestroyImmediate(tempObj);
            }
        }

        private void SaveAndReplaceSourceFbx()
        {
            if (TryGetSourceFbx(out string path, out GameObject prefab))
                DoExportFbx(path, prefab);
        }

        private void SaveAsFbxFile()
        {
            if (!TryGetSourceFbx(out string srcPath, out GameObject prefab)) return;
            var split    = srcPath.Replace('\\', '/').Split('/', '.');
            var fileName = split.Length >= 2 ? split[split.Length - 2] + "_instance.fbx" : "export.fbx";
            var dest     = EditorUtility.SaveFilePanel("Export To FBX", Path.GetDirectoryName(srcPath), fileName, "fbx");
            if (!string.IsNullOrEmpty(dest))
                DoExportFbx(dest, prefab);
        }

        /// <summary>将 LOD0 Stream 顶点色映射到子 LOD，写入各子物体 MeshRenderer.additionalVertexStreams（不烘焙 FBX）。</summary>
        private void TransferStreamVertexColorsToChildLods()
        {
            var colorSource = GetLodTransferColorSourceMesh();
            if (colorSource == null)
            {
                Debug.LogWarning("[Stream LOD] LOD0 无有效 Stream 顶点色（需 paintStreamMesh / additionalVertexStreams 与 LOD0 Mesh 顶点数一致且含颜色）。");
                return;
            }
            if (curMesh == null || m_active == null) return;

            var obj = PrefabUtility.GetNearestPrefabInstanceRoot(m_active);
            if (obj == null)
            {
                Debug.LogWarning("[Stream LOD] 需要 Prefab 实例以获取 LODGroup。");
                return;
            }

            var lodGroup = obj.GetComponent<LODGroup>();
            if (lodGroup == null)
            {
                Debug.LogWarning("[Stream LOD] 未找到 LODGroup。");
                return;
            }

            var lodBaseName = GetLodFamilyBaseName();
            var lods = lodGroup.GetLODs();
            int count = 0;

            for (int li = 0; li < lods.Length && li <= 3; li++)
            {
                if (!ShouldTransferToLod(li)) continue;
                foreach (var r in lods[li].renderers)
                {
                    if (r == null || !IsSameLodFamily(r, lodBaseName)) continue;
                    var mr = r as MeshRenderer;
                    if (mr == null) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    var sm = mf != null ? mf.sharedMesh : null;
                    if (sm == null || sm == curMesh) continue;

                    Color[] remapped = SVTXPainterUtils.RemapVertexColorsByNearestPosition(curMesh, sm, colorSource);
                    if (remapped == null || remapped.Length == 0) continue;

                    var svtx = mr.GetComponent<SVTXObject>() ?? mr.gameObject.AddComponent<SVTXObject>();
                    Mesh streamMesh;
                    if (mr.additionalVertexStreams != null && mr.additionalVertexStreams.vertexCount == sm.vertexCount)
                        streamMesh = mr.additionalVertexStreams;
                    else if (svtx.paintStreamMesh != null && svtx.paintStreamMesh.vertexCount == sm.vertexCount)
                        streamMesh = svtx.paintStreamMesh;
                    else
                        streamMesh = GetOrCreateStreamMeshAsset(sm, mr.gameObject);

                    if (streamMesh == null)
                    {
                        Debug.LogWarning($"[Stream LOD] 无法为 {mr.gameObject.name} 创建 Stream（场景是否已保存？）。");
                        continue;
                    }

                    Undo.RegisterCompleteObjectUndo(streamMesh, "Transfer Stream colors to LOD");
                    streamMesh.vertices = sm.vertices;
                    streamMesh.colors = remapped;
                    EditorUtility.SetDirty(streamMesh);

                    svtx.paintStreamMesh = streamMesh;
                    mr.additionalVertexStreams = streamMesh;
                    EditorUtility.SetDirty(mr);
                    if (PrefabUtility.IsPartOfPrefabInstance(mr.gameObject))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
                    count++;
                    Debug.Log($"[Stream LOD] 已写入 {mr.gameObject.name}（{remapped.Length} 顶点）");
                }
            }

            if (count > 0)
                AssetDatabase.SaveAssets();
            Debug.Log(count > 0 ? $"[Stream LOD] 完成，共 {count} 个 MeshRenderer。" : "[Stream LOD] 未写入任何 Renderer（检查 LOD 层级与命名）。");
        }

        private void TransferColorsToAllLodsReplaceFbx()
        {
            if (curMesh == null || m_active == null) return;

            Mesh colorSource = GetLodTransferColorSourceMesh();

            var obj = PrefabUtility.GetNearestPrefabInstanceRoot(m_active);
            if (obj == null) return;

            var lodGroup = obj.GetComponent<LODGroup>();
            var lodBaseName = GetLodFamilyBaseName();
            if (lodGroup != null)
            {
                var lods = lodGroup.GetLODs();
                for (int li = 0; li < lods.Length && li <= 3; li++)
                {
                    if (!ShouldTransferToLod(li)) continue;
                    foreach (var r in lods[li].renderers)
                    {
                        if (r == null || !IsSameLodFamily(r, lodBaseName)) continue;
                        var mf = r.GetComponent<MeshFilter>();
                        var sm = mf != null ? mf.sharedMesh : null;
                        if (sm != null && sm != curMesh) SVTXPainterUtils.TransferColors(curMesh, sm, colorSource);
                    }
                }
            }

            if (TryGetSourceFbx(out string path, out GameObject prefab))
                DoExportFbx(path, prefab);
        }

        private bool ShouldTransferToLod(int lodIndex) => lodIndex >= 1 && lodIndex <= transferLodMaxIndex;

        /// <summary>从当前选中对象名或 Mesh 名提取 LOD 家族前缀（如 "aaaaa_LOD0" → "aaaaa"），用于只传递到同家族 LOD。</summary>
        private string GetLodFamilyBaseName()
        {
            if (m_active == null) return null;
            foreach (var name in new[] { m_active.name, curMesh?.name })
            {
                if (string.IsNullOrEmpty(name)) continue;
                var idx = name.IndexOf("_LOD", System.StringComparison.OrdinalIgnoreCase);
                if (idx > 0) return name.Substring(0, idx);
            }
            return null;
        }

        /// <summary>判断目标 renderer 是否与当前选中对象属于同一 LOD 家族（如 aaaaa_LOD1 与 aaaaa_LOD0）。</summary>
        private bool IsSameLodFamily(Renderer r, string baseName)
        {
            if (r == null || string.IsNullOrEmpty(baseName)) return true; // 无前缀时不过滤
            var prefix = baseName + "_LOD";
            if (r.gameObject.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)) return true;
            var mf = r.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            return mesh != null && mesh.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase);
        }

        private static void PrepareExportMaterials(GameObject tempObj, GameObject originalFbx, ref Material[] tempMats)
        {
            var allFilters      = tempObj.GetComponentsInChildren<MeshFilter>(true);
            int maxSubMeshCount = 0;
            MeshRenderer srcRenderer = null;
            foreach (var mf in allFilters)
            {
                if (mf.sharedMesh != null && mf.sharedMesh.subMeshCount > maxSubMeshCount)
                {
                    maxSubMeshCount = mf.sharedMesh.subMeshCount;
                    srcRenderer     = mf.GetComponent<MeshRenderer>();
                }
            }
            if (maxSubMeshCount > 0)
            {
                var origMats = srcRenderer != null ? srcRenderer.sharedMaterials : null;
                tempMats     = new Material[maxSubMeshCount];
                for (int i = 0; i < maxSubMeshCount; i++)
                {
                    var base_ = origMats != null && i < origMats.Length && origMats[i] != null
                        ? origMats[i] : new Material(Shader.Find("Standard"));
                    tempMats[i] = new Material(base_) { name = $"MI_T_{originalFbx.name}_{i}" };
                }
            }
            foreach (var mf in allFilters)
            {
                if (mf.sharedMesh == null || mf.sharedMesh.subMeshCount < 1) continue;
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null) continue;
                var mats = new Material[mf.sharedMesh.subMeshCount];
                for (int i = 0; i < mats.Length; i++) mats[i] = tempMats[i];
                r.sharedMaterials = mats;
            }
        }

        #endregion

        #region UV3 Decal Tool

        private void DrawUV3DecalSection()
        {
            SirenixEditorGUI.BeginBox("UV3 贴花九宫格");

            if (curMesh == null)
            {
                SirenixEditorGUI.WarningMessageBox("请先选择一个 Mesh 物体");
                SirenixEditorGUI.EndBox();
                return;
            }

            // 优先使用编辑缓存（非破坏性模式），缓存为空时才退回到 Mesh 资产的 UV3
            var uv3Src = (uv3EditCache != null && uv3EditCache.Length > 0)
                ? uv3EditCache
                : curMesh.uv3;

            if (uv3Src == null || uv3Src.Length == 0)
            {
                SirenixEditorGUI.WarningMessageBox("当前 Mesh 没有 UV3 通道");
                if (curMesh.uv != null && curMesh.uv.Length > 0)
                {
                    if (GUILayout.Button("从 UV 复制到 UV3", GUILayout.Height(28)))
                        CopyUVChannelToUV3();
                }
                else
                {
                    SirenixEditorGUI.ErrorMessageBox("Mesh 也没有 UV 通道，无法复制");
                }
                SirenixEditorGUI.EndBox();
                return;
            }

            EditorGUILayout.LabelField("UV3 顶点数", uv3Src.Length.ToString());

            minIslandSizeThreshold = EditorGUILayout.Slider("忽略岛块阈值", minIslandSizeThreshold, 0f, 0.05f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("分析 UV3 岛块", GUILayout.Height(25)))
            {
                AnalyzeUV3Islands();
                uv3PreviewDirty = true;
            }
            if (uv3Dirty && GUILayout.Button("还原修改", GUILayout.Height(25)))
            {
                uv3EditCache = null;
                uv3DragMode = UV3DragMode.None;
                uv3CacheAtDragStart = null;
                uv3Dirty = false;
                uv3PreviewDirty = true;
                if (uv3Islands != null) AnalyzeUV3Islands();
            }
            GUILayout.EndHorizontal();

            if (uv3Islands != null && uv3Islands.Count > 0)
            {
                // ── 行1：岛块数 + 岛块下拉 ──────────────────────────────────────
                GUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("岛块数", uv3Islands.Count.ToString(), GUILayout.Width(70));
                string[] islandNames = new string[uv3Islands.Count];
                for (int i = 0; i < uv3Islands.Count; i++)
                    islandNames[i] = $"#{i}  ({uv3Islands[i].Count}v)";
                selectedUVIsland = Mathf.Clamp(selectedUVIsland, 0, uv3Islands.Count - 1);
                int newSel = EditorGUILayout.Popup(selectedUVIsland, islandNames);
                if (newSel != selectedUVIsland) { selectedUVIsland = newSel; uv3PreviewDirty = true; }
                GUILayout.EndHorizontal();

                // ── 行2：缩放铺满 + 隐藏其他 ────────────────────────────────────
                GUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("列", GUILayout.Width(14));
                int newCols = Mathf.Clamp(EditorGUILayout.IntField(gridCols, GUILayout.Width(32)), 1, 16);
                EditorGUILayout.LabelField("行", GUILayout.Width(14));
                int newRows = Mathf.Clamp(EditorGUILayout.IntField(gridRows, GUILayout.Width(32)), 1, 16);
                GUILayout.FlexibleSpace();
                // ── 行3：网格尺寸 ────────────────────────────────────────────────
                scaleIslandToFitCell = EditorGUILayout.ToggleLeft("缩放铺满格子", scaleIslandToFitCell, GUILayout.Width(110));
                bool newHide = EditorGUILayout.ToggleLeft("隐藏其他岛块", hideOtherIslands);
                if (newHide != hideOtherIslands) { hideOtherIslands = newHide; uv3PreviewDirty = true; }
                GUILayout.EndHorizontal();
                
                if (newCols != gridCols || newRows != gridRows)
                {
                    gridCols = newCols; gridRows = newRows;
                    selectedGridCol = Mathf.Clamp(selectedGridCol, 0, gridCols - 1);
                    selectedGridRow = Mathf.Clamp(selectedGridRow, 0, gridRows - 1);
                    uv3PreviewDirty = true;
                }

                EditorGUILayout.Space(3);

                // ── 行4：格子选择器（左）+ 预览图（右）并排 ─────────────────────
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));

                // 左列：格子选择器 + 移动按钮 + Alpha 按钮
                GUILayout.BeginVertical(GUILayout.Width(180));
                DrawGridSelector();
                EditorGUILayout.Space(4);
                if (GUILayout.Button("移动到选中格", GUILayout.Height(26)))
                {
                    MoveIslandToGridCell(selectedUVIsland, selectedGridRow, selectedGridCol);
                    uv3PreviewDirty = true;
                }
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("选中格 Alpha:", EditorStyles.miniLabel);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("→ 0", GUILayout.Height(22)))
                    SetAlphaForVerticesInCell(selectedGridRow, selectedGridCol, 0f);
                if (GUILayout.Button("→ 1", GUILayout.Height(22)))
                    SetAlphaForVerticesInCell(selectedGridRow, selectedGridCol, 1f);
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();

                GUILayout.Space(4);

                // 右列：预览图
                GUILayout.BeginVertical();
                DrawUV3Preview();
                GUILayout.EndVertical();

                GUILayout.EndHorizontal();

                SirenixEditorGUI.InfoMessageBox("拖移动 | 角点缩放 | 黄柄旋转 | 点击选岛");
                if (uv3Dirty)
                {
                    EditorGUILayout.Space(4);
                    SirenixEditorGUI.WarningMessageBox("UV3 已修改，记得保存");
                    SirenixEditorGUI.BeginHorizontalToolbar();
                    if (SirenixEditorGUI.ToolbarButton(new GUIContent("保存到 Stream（非破坏）")))
                        SaveUV3ToStream();
                    if (SirenixEditorGUI.ToolbarButton(new GUIContent("写入 Mesh 并替换 FBX")))
                        SaveUV3ToMesh();
                    SirenixEditorGUI.EndHorizontalToolbar();
                }

                EditorGUILayout.Space(2);
                SirenixEditorGUI.BeginHorizontalToolbar();
                if (SirenixEditorGUI.ToolbarButton(new GUIContent("从 Stream 加载 UV3")))
                    LoadUV3FromStream();
                SirenixEditorGUI.EndHorizontalToolbar();

                EditorGUILayout.Space(2);
                SirenixEditorGUI.BeginHorizontalToolbar();
                if (SirenixEditorGUI.ToolbarButton(new GUIContent("清除 Stream UV3")))
                {
                    if (EditorUtility.DisplayDialog("确认", "清除 Stream Mesh 中的 UV3 数据？（不影响主 Mesh 资产）", "确定", "取消"))
                        ClearStreamUV3();
                }
                SirenixEditorGUI.EndHorizontalToolbar();

                // LOD 传递
                EditorGUILayout.Space(4);
                GUILayout.BeginHorizontal();
                if (cachedLodOptions.Length == 0)
                {
                    EditorGUILayout.PrefixLabel("传递UV3到LOD");
                    EditorGUILayout.LabelField("（无 LOD 或仅 LOD0）", EditorStyles.miniLabel);
                }
                else
                {
                    transferLodMaxIndex = Mathf.Clamp(transferLodMaxIndex, 1, cachedLodOptions.Length);
                    int sel = EditorGUILayout.Popup("传递UV3到", transferLodMaxIndex - 1, cachedLodOptions);
                    transferLodMaxIndex = sel + 1;
                    if (GUILayout.Button("写Strem Mesh", GUILayout.Height(22), GUILayout.Width(60)))
                        TransferUV3ToAllLods();
                    if (GUILayout.Button("写Mesh+FBX", GUILayout.Height(22), GUILayout.Width(90)))
                        TransferUV3ToAllLodsMesh();
                }
                GUILayout.EndHorizontal();
            }

            SirenixEditorGUI.EndBox();
        }

        private void CopyUVChannelToUV3()
        {
            if (curMesh == null) return;
            var srcUV = curMesh.uv;
            if (srcUV == null || srcUV.Length == 0) { Debug.LogWarning("[UV3 贴花] 源 UV 为空"); return; }

            // 只写入编辑缓存，不修改 Mesh 资产，避免 FBX 被污染
            uv3EditCache    = (Vector2[])srcUV.Clone();
            uv3Islands      = null;
            uv3Dirty        = true;
            uv3PreviewDirty = true;
            AnalyzeUV3Islands();
            Repaint();
            Debug.Log($"[UV3 贴花] 已将 UV（{srcUV.Length} 顶点）复制到 UV3 编辑缓存（未写入 Mesh）");
        }

        private void DrawGridSelector()
        {
            // 按钮宽度自适应：左栏宽约 176px
            float btnW = Mathf.Max(20f, 176f / gridCols - 2f);
            float btnH = Mathf.Max(18f, Mathf.Min(btnW, 176f / gridRows - 2f));

            for (int row = 0; row < gridRows; row++)
            {
                GUILayout.BeginHorizontal();
                for (int col = 0; col < gridCols; col++)
                {
                    bool isSelected = row == selectedGridRow && col == selectedGridCol;
                    GUI.backgroundColor = isSelected ? new Color(0.3f, 0.6f, 1f) : Color.white;
                    string label = $"{row},{col}";
                    if (GUILayout.Button(label, GUILayout.Width(btnW), GUILayout.Height(btnH)))
                    {
                        selectedGridRow = row;
                        selectedGridCol = col;
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUI.backgroundColor = Color.white;
        }

        /// <summary>
        /// 通过 UV3 坐标的连通性（Union-Find）将顶点分组为 UV 岛块。
        /// UV 接缝处顶点已被 DCC 工具拆分为不同坐标，因此自然形成独立岛块。
        /// </summary>
        private void AnalyzeUV3Islands()
        {
            if (curMesh == null) return;

            var uv3 = uv3EditCache ?? curMesh.uv3;
            if (uv3 == null || uv3.Length == 0) { uv3Islands = null; return; }

            int vertCount = uv3.Length;
            int[] tris = curMesh.triangles;
            int triCount = tris.Length / 3;

            // 将 UV 位置量化后去重，得到 UV 组 ID
            var uvPosToGroup = new Dictionary<long, int>(vertCount);
            int[] vertToGroup = new int[vertCount];
            int totalGroups = 0;
            for (int i = 0; i < vertCount; i++)
            {
                int ux = Mathf.RoundToInt(uv3[i].x * 65536f);
                int uy = Mathf.RoundToInt(uv3[i].y * 65536f);
                long key = ((long)(uint)ux << 32) | (uint)uy;
                if (!uvPosToGroup.TryGetValue(key, out int gid))
                {
                    gid = totalGroups++;
                    uvPosToGroup[key] = gid;
                }
                vertToGroup[i] = gid;
            }

            // Union-Find：同一三角面的三个 UV 组合并为同一岛块
            int[] parent = new int[totalGroups];
            for (int i = 0; i < totalGroups; i++) parent[i] = i;

            for (int t = 0; t < triCount; t++)
            {
                int g0 = vertToGroup[tris[t * 3]];
                int g1 = vertToGroup[tris[t * 3 + 1]];
                int g2 = vertToGroup[tris[t * 3 + 2]];
                UF_Union(parent, g0, g1);
                UF_Union(parent, g1, g2);
            }

            var islandMap = new Dictionary<int, List<int>>();
            for (int i = 0; i < vertCount; i++)
            {
                int root = UF_Find(parent, vertToGroup[i]);
                if (!islandMap.TryGetValue(root, out var list))
                {
                    list = new List<int>();
                    islandMap[root] = list;
                }
                list.Add(i);
            }

            uv3Islands = new List<List<int>>(islandMap.Values);
            uv3Islands.Sort((a, b) => b.Count.CompareTo(a.Count));

            // 过滤包围盒对角线小于阈值的细碎岛块
            if (minIslandSizeThreshold > 0f)
            {
                var srcUV3 = uv3EditCache ?? curMesh.uv3;
                uv3Islands.RemoveAll(island =>
                {
                    GetIslandBoundsFromList(island, srcUV3, out Vector2 mn, out Vector2 mx);
                    return (mx - mn).magnitude < minIslandSizeThreshold;
                });
            }

            selectedUVIsland = 0;
            Debug.Log($"[UV3 贴花] 分析完成，共 {uv3Islands.Count} 个岛块（已过滤过小岛块）");
        }

        /// <summary>
        /// 将 UV3 坐标落在指定九宫格格子内的所有顶点的顶点色 Alpha 设为 targetAlpha。
        /// 行 0 = 顶部（UV Y 最大），列 0 = 左侧。
        /// </summary>
        private void SetAlphaForVerticesInCell(int row, int col, float targetAlpha)
        {
            if (curMesh == null) return;
            var uv3 = uv3EditCache ?? curMesh.uv3;
            if (uv3 == null || uv3.Length == 0) { Debug.LogWarning("[UV3 贴花] 无 UV3 数据"); return; }

            float cellW = 1f / gridCols;
            float cellH = 1f / gridRows;
            float xMin = col * cellW,                      xMax = xMin + cellW;
            float yMin = (gridRows - 1 - row) * cellH,    yMax = yMin + cellH;

            int vc = curMesh.vertexCount;
            if (paintColorCache.Count != vc)
            {
                paintColorCache.Clear();
                curMesh.GetColors(paintColorCache);
                if (paintColorCache.Count == 0)
                    for (int i = 0; i < vc; i++) paintColorCache.Add(Color.white);
            }

            int count = 0;
            for (int i = 0; i < vc && i < uv3.Length; i++)
            {
                var uv = uv3[i];
                if (uv.x < xMin || uv.x > xMax || uv.y < yMin || uv.y > yMax) continue;
                Color c = paintColorCache[i];
                c.a = targetAlpha;
                paintColorCache[i] = c;
                count++;
            }

            if (count > 0)
            {
                EnsureSVTXObjectBeforePaint();
                m_target.PushUndo();
                curMesh.SetColors(paintColorCache);
                EditorUtility.SetDirty(curMesh);
                Debug.Log($"[UV3 贴花] 格子 (行{row}, 列{col}) 内 {count} 个顶点 Alpha 设为 {targetAlpha}");
            }
            else
            {
                Debug.LogWarning($"[UV3 贴花] 格子 (行{row}, 列{col}) 内未找到任何顶点，请确认 UV3 是否已设置");
            }
        }

        private static int UF_Find(int[] parent, int x)
        {
            while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
            return x;
        }

        private static void UF_Union(int[] parent, int a, int b)
        {
            int ra = UF_Find(parent, a), rb = UF_Find(parent, b);
            if (ra != rb) parent[ra] = rb;
        }

        /// <summary>
        /// 将选中 UV 岛块整体平移（或缩放）到九宫格目标格子。
        /// 行 0 = 顶部（UV Y 最大），行 2 = 底部。
        /// </summary>
        private void MoveIslandToGridCell(int islandIndex, int targetRow, int targetCol)
        {
            if (uv3Islands == null || islandIndex < 0 || islandIndex >= uv3Islands.Count) return;
            if (curMesh == null) return;

            if (uv3EditCache == null)
                uv3EditCache = (Vector2[])curMesh.uv3.Clone();

            var island = uv3Islands[islandIndex];
            var uv3 = uv3EditCache;

            // 计算岛块 AABB
            Vector2 bMin = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 bMax = new Vector2(float.MinValue, float.MinValue);
            foreach (int vi in island)
            {
                if (uv3[vi].x < bMin.x) bMin.x = uv3[vi].x;
                if (uv3[vi].y < bMin.y) bMin.y = uv3[vi].y;
                if (uv3[vi].x > bMax.x) bMax.x = uv3[vi].x;
                if (uv3[vi].y > bMax.y) bMax.y = uv3[vi].y;
            }
            Vector2 islandCenter = (bMin + bMax) * 0.5f;
            Vector2 islandSize   = bMax - bMin;

            // 目标格子中心（row 0 = 顶部，UV Y 轴向上）
            float cellW = 1f / gridCols;
            float cellH = 1f / gridRows;
            float cellMinX = targetCol * cellW;
            float cellMinY = (gridRows - 1 - targetRow) * cellH;
            Vector2 cellCenter = new Vector2(cellMinX + cellW * 0.5f, cellMinY + cellH * 0.5f);

            if (scaleIslandToFitCell && islandSize.x > 1e-6f && islandSize.y > 1e-6f)
            {
                float scaleX = cellW / islandSize.x;
                float scaleY = cellH / islandSize.y;
                foreach (int vi in island)
                {
                    Vector2 local = uv3[vi] - islandCenter;
                    uv3[vi] = cellCenter + new Vector2(local.x * scaleX, local.y * scaleY);
                }
            }
            else
            {
                Vector2 delta = cellCenter - islandCenter;
                foreach (int vi in island)
                    uv3[vi] += delta;
            }

            uv3Dirty = true;
            Debug.Log($"[UV3 贴花] 岛块 {islandIndex} 已移动到格子 (行{targetRow}, 列{targetCol})");
        }

        private void SaveUV3ToMesh()
        {
            if (uv3EditCache == null || curMesh == null) return;
            Undo.RecordObject(curMesh, "Modify UV3 Decal");
            curMesh.uv3 = uv3EditCache;
            EditorUtility.SetDirty(curMesh);
            uv3Dirty = false;
            SaveAndReplaceSourceFbx();
            Debug.Log("[UV3 贴花] UV3 已写回 Mesh 并替换源 FBX");
        }

        /// <summary>将当前 uv3EditCache 保存到场景 StreamDB（非破坏性，不写 FBX）。</summary>
        /// <summary>将 uv3EditCache 写入 stream mesh UV channel 2 并持久化。UV3 数据随 stream mesh 子资产保存，不再单独序列化。</summary>
        private void SaveUV3ToStream()
        {
            if (uv3EditCache == null || curMesh == null || m_active == null) return;
            ApplyUV3ToStreamMesh(uv3EditCache);
            AssetDatabase.SaveAssets();
            Debug.Log($"[UV3] 已将 '{m_active.name}' 的 UV3 写入 Stream Mesh（channel 2）。");
        }

        /// <summary>从 stream mesh UV channel 2 直接读取 UV3，无需路径查表。</summary>
        private bool LoadUV3FromStream()
        {
            if (curMesh == null || m_active == null) return false;

            var mr         = GetMeshRenderer();
            var streamMesh = mr?.additionalVertexStreams;
            if (streamMesh == null && m_target != null)
                streamMesh = m_target.paintStreamMesh;
            if (streamMesh == null || streamMesh.vertexCount != curMesh.vertexCount) return false;

            var uvList = new List<Vector2>();
            streamMesh.GetUVs(2, uvList);
            if (uvList.Count != curMesh.vertexCount) return false;

            uv3EditCache    = uvList.ToArray();
            uv3Dirty        = false;
            uv3PreviewDirty = true;
            AnalyzeUV3Islands();
            Debug.Log($"[UV3] 已从 '{m_active.name}' 的 Stream Mesh 加载 UV3。");
            return true;
        }

        /// <summary>UV3Edit 模式下确保 SVTXObject 和 stream mesh 已存在并赋给 renderer。</summary>
        private void EnsureStreamMeshForUV3Edit()
        {
            if (m_active == null || curMesh == null || GetMeshRenderer() == null) return;

            // 确保 SVTXObject 挂载
            if (m_target == null)
                m_target = m_active.AddComponent<SVTXObject>();

            var mr = GetMeshRenderer();

            // 已有合法 stream mesh 就直接用
            if (mr.additionalVertexStreams != null && mr.additionalVertexStreams.vertexCount == curMesh.vertexCount)
            {
                curStreamMesh = mr.additionalVertexStreams;
                return;
            }
            if (m_target.paintStreamMesh != null && m_target.paintStreamMesh.vertexCount == curMesh.vertexCount)
            {
                curStreamMesh = m_target.paintStreamMesh;
                ApplyStreamMeshToRenderer(curStreamMesh);
                return;
            }

            // 创建新的 stream mesh
            curStreamMesh = GetOrCreateStreamMeshAsset(curMesh);
            if (curStreamMesh == null) return;
            m_target.paintStreamMesh = curStreamMesh;
            ApplyStreamMeshToRenderer(curStreamMesh);
            Debug.Log($"[Stream] 已为 '{m_active.name}' 创建 Stream Mesh。");
        }

        /// <summary>将 UV3 数据写入 additionalVertexStreams mesh（channel 2）。
        /// 若 stream mesh 尚不存在则自动创建。</summary>
        private void ApplyUV3ToStreamMesh(Vector2[] uv3Data)
        {
            if (uv3Data == null) return;

            EnsureStreamMeshForUV3Edit();

            var mr = GetMeshRenderer();
            var streamMesh = mr?.additionalVertexStreams ?? curStreamMesh;
            if (streamMesh == null) return;
            streamMesh.SetUVs(2, uv3Data);
            EditorUtility.SetDirty(streamMesh);
        }

        /// <summary>清除 Stream Mesh 中的 UV3 数据，不影响主 Mesh 资产。若 stream 已无任何数据则自动删除。</summary>
        private void ClearStreamUV3()
        {
            EnsureStreamMeshForUV3Edit();

            var mr         = GetMeshRenderer();
            var streamMesh = mr?.additionalVertexStreams ?? curStreamMesh;
            if (streamMesh != null)
            {
                streamMesh.SetUVs(2, (Vector2[])null);
                EditorUtility.SetDirty(streamMesh);
                TryAutoDeleteStreamIfEmpty(streamMesh);
            }

            uv3EditCache    = null;
            uv3Dirty        = false;
            uv3PreviewDirty = true;
            uv3Islands      = null;

            Debug.Log($"[UV3] 已清除 '{m_active?.name}' 的 Stream Mesh UV3。");
        }

        /// <summary>若 stream mesh 中顶点色和 UV3 均无数据，自动删除整个 stream asset。</summary>
        private void TryAutoDeleteStreamIfEmpty(Mesh streamMesh)
        {
            if (streamMesh == null) return;

            var uvs    = new List<Vector2>();
            streamMesh.GetUVs(2, uvs);
            bool hasUV3    = uvs.Count > 0;
            bool hasColors = streamMesh.colors32 != null && streamMesh.colors32.Length > 0;

            if (hasUV3 || hasColors) return;

            Debug.Log($"[Stream] '{streamMesh.name}' 已无数据，自动删除 Stream Asset。");
            DeleteStreamMeshAsset();
        }

        /// <summary>将当前 uv3EditCache 通过最近顶点匹配传递到各 LOD，写入 DB + stream mesh（非破坏性）。</summary>
        private void TransferUV3ToAllLods()
        {
            if (curMesh == null || m_active == null)
            {
                Debug.LogWarning("[UV3 LOD] 未选中 Mesh。");
                return;
            }
            // 优先从 stream 加载，其次用 curMesh.uv3，避免“无 UV3 数据”报错
            if (uv3EditCache == null || uv3EditCache.Length == 0)
            {
                if (LoadUV3FromStream()) { /* 已加载 */ }
                else if (curMesh.uv3 != null && curMesh.uv3.Length == curMesh.vertexCount)
                    uv3EditCache = (Vector2[])curMesh.uv3.Clone();
                if (uv3EditCache == null || uv3EditCache.Length == 0)
                {
                    Debug.LogWarning("[UV3 LOD] uv3EditCache 为空，请先编辑、加载 UV3 或从 UV 复制。");
                    return;
                }
            }

            var obj = PrefabUtility.GetNearestPrefabInstanceRoot(m_active);
            if (obj == null) { Debug.LogWarning("[UV3 LOD] 当前对象不是 Prefab 实例，无法获取 LODGroup。"); return; }

            var lodGroup = obj.GetComponent<LODGroup>();
            if (lodGroup == null) { Debug.LogWarning("[UV3 LOD] 未找到 LODGroup。"); return; }

            var srcVerts   = curMesh.vertices;
            var tree       = new SVTXPainter.KDTree(srcVerts);
            var lods       = lodGroup.GetLODs();
            var lodBaseName = GetLodFamilyBaseName();
            int count     = 0;

            for (int li = 1; li < lods.Length && li <= 3; li++)
            {
                if (!ShouldTransferToLod(li)) continue;
                foreach (var r in lods[li].renderers)
                {
                    if (r == null || !IsSameLodFamily(r, lodBaseName)) continue;
                    var mr = r as MeshRenderer;
                    if (mr == null) continue;
                    var mf         = mr.GetComponent<MeshFilter>();
                    var targetMesh = mf != null ? mf.sharedMesh : null;
                    if (targetMesh == null || targetMesh == curMesh) continue;
                    if (!targetMesh.isReadable)
                    {
                        Debug.LogWarning($"[UV3 LOD] LOD{li} Mesh 不可读（Read/Write 未开启）: {mr.gameObject.name}，已跳过。");
                        continue;
                    }

                    var dstVerts = targetMesh.vertices;
                    var newUV3   = new Vector2[dstVerts.Length];
                    for (int i = 0; i < dstVerts.Length; i++)
                        newUV3[i] = uv3EditCache[tree.FindNearest(dstVerts[i])];

                    ApplyUV3ToStreamMeshForRenderer(mr, targetMesh, newUV3);
                    count++;
                    Debug.Log($"[UV3 LOD] 传递到 LOD{li}: {mr.gameObject.name} ({dstVerts.Length} 顶点)");
                }
            }

            Debug.Log(count > 0
                ? $"[UV3 LOD] 共传递到 {count} 个 LOD Mesh。"
                : "[UV3 LOD] 没有找到可传递的 LOD Mesh。");
        }

        /// <summary>将当前 uv3EditCache 通过最近顶点匹配传递到各 LOD，直接写入 Mesh 资产并替换 FBX。</summary>
        private void TransferUV3ToAllLodsMesh()
        {
            if (curMesh == null || m_active == null)
            {
                Debug.LogWarning("[UV3 LOD] 未选中 Mesh。");
                return;
            }
            // 优先从 stream 加载，其次用 curMesh.uv3，避免“无 UV3 数据”报错
            if (uv3EditCache == null || uv3EditCache.Length == 0)
            {
                if (LoadUV3FromStream()) { /* 已加载 */ }
                else if (curMesh.uv3 != null && curMesh.uv3.Length == curMesh.vertexCount)
                    uv3EditCache = (Vector2[])curMesh.uv3.Clone();
                if (uv3EditCache == null || uv3EditCache.Length == 0)
                {
                    Debug.LogWarning("[UV3 LOD] uv3EditCache 为空，请先编辑、加载 UV3 或从 UV 复制。");
                    return;
                }
            }

            var obj = PrefabUtility.GetNearestPrefabInstanceRoot(m_active);
            if (obj == null) { Debug.LogWarning("[UV3 LOD] 当前对象不是 Prefab 实例，无法获取 LODGroup。"); return; }

            var lodGroup = obj.GetComponent<LODGroup>();
            if (lodGroup == null) { Debug.LogWarning("[UV3 LOD] 未找到 LODGroup。"); return; }

            var srcVerts     = curMesh.vertices;
            var tree         = new SVTXPainter.KDTree(srcVerts);
            var lods         = lodGroup.GetLODs();
            var lodBaseName  = GetLodFamilyBaseName();
            int count        = 0;

            for (int li = 1; li < lods.Length && li <= 3; li++)
            {
                if (!ShouldTransferToLod(li)) continue;
                foreach (var r in lods[li].renderers)
                {
                    if (r == null || !IsSameLodFamily(r, lodBaseName)) continue;
                    var mf         = r.GetComponent<MeshFilter>();
                    var targetMesh = mf != null ? mf.sharedMesh : null;
                    if (targetMesh == null || targetMesh == curMesh) continue;

                    if (!targetMesh.isReadable)
                    {
                        Debug.LogWarning($"[UV3 LOD] LOD{li} Mesh 不可写（Read/Write 未开启）: {r.gameObject.name}，已跳过。");
                        continue;
                    }

                    var dstVerts = targetMesh.vertices;
                    var newUV3   = new Vector2[dstVerts.Length];
                    for (int i = 0; i < dstVerts.Length; i++)
                        newUV3[i] = uv3EditCache[tree.FindNearest(dstVerts[i])];

                    Undo.RecordObject(targetMesh, "Transfer UV3 to LOD Mesh");
                    targetMesh.uv3 = newUV3;
                    EditorUtility.SetDirty(targetMesh);
                    count++;
                    Debug.Log($"[UV3 LOD] 写入 Mesh LOD{li}: {r.gameObject.name} ({dstVerts.Length} 顶点)");
                }
            }

            if (count > 0 && TryGetSourceFbx(out string path, out GameObject prefab))
                DoExportFbx(path, prefab);
            else if (count == 0)
                Debug.LogWarning("[UV3 LOD] 没有找到可传递的 LOD Mesh。");
        }

        /// <summary>为指定 MeshRenderer 获取或创建 stream mesh，并将 uv3Data 写入 channel 2。</summary>
        private void ApplyUV3ToStreamMeshForRenderer(MeshRenderer mr, Mesh lodMesh, Vector2[] uv3Data)
        {
            if (mr == null || lodMesh == null || uv3Data == null) return;

            var svtx = mr.GetComponent<SVTXObject>() ?? mr.gameObject.AddComponent<SVTXObject>();

            Mesh streamMesh = null;
            if (mr.additionalVertexStreams != null && mr.additionalVertexStreams.vertexCount == lodMesh.vertexCount)
                streamMesh = mr.additionalVertexStreams;
            else if (svtx.paintStreamMesh != null && svtx.paintStreamMesh.vertexCount == lodMesh.vertexCount)
                streamMesh = svtx.paintStreamMesh;
            else
                streamMesh = GetOrCreateStreamMeshAsset(lodMesh, mr.gameObject);

            if (streamMesh == null) return;
            svtx.paintStreamMesh = streamMesh;

            streamMesh.SetUVs(2, uv3Data);
            EditorUtility.SetDirty(streamMesh);

            mr.additionalVertexStreams = streamMesh;
            EditorUtility.SetDirty(mr);
            if (PrefabUtility.IsPartOfPrefabInstance(mr.gameObject))
                PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
        }

        private void DrawUV3Preview()
        {
            if (uv3PreviewDirty || uv3PreviewTex == null)
            {
                RebuildUV3PreviewTex();
                uv3PreviewDirty = false;
            }
            if (uv3PreviewTex == null) return;

            var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
                GUILayout.Width(270), GUILayout.Height(270));

            // 非 Layout 事件才存 rect（Layout 阶段 rect 是占位值）
            if (Event.current.type != EventType.Layout)
                uv3PreviewRect = rect;

            GUI.DrawTexture(rect, uv3PreviewTex, ScaleMode.StretchToFill);

            bool hasIsland = uv3Islands != null && uv3Islands.Count > 0
                          && selectedUVIsland >= 0 && selectedUVIsland < uv3Islands.Count;
            if (hasIsland && Event.current.type != EventType.Layout)
            {
                ProcessUV3PreviewInteraction(rect);
                DrawUV3IslandHandles(rect);
            }
        }

        // ─── UV ↔ 屏幕坐标转换（UV Y=0 在底部，GUI Y=0 在顶部）────────────────

        private static Vector2 UVToScreen(Vector2 uv, Rect r)
            => new Vector2(r.x + uv.x * r.width, r.y + (1f - uv.y) * r.height);

        private static Vector2 ScreenToUV(Vector2 scr, Rect r)
            => new Vector2((scr.x - r.x) / r.width, 1f - (scr.y - r.y) / r.height);

        // ─── 岛块包围盒 ───────────────────────────────────────────────────────

        private void GetIslandBounds(int islandIndex, out Vector2 bMin, out Vector2 bMax)
        {
            var uv3 = uv3EditCache ?? curMesh.uv3;
            GetIslandBoundsFromList(uv3Islands[islandIndex], uv3, out bMin, out bMax);
        }

        private static void GetIslandBoundsFromList(List<int> island, Vector2[] uv3,
            out Vector2 bMin, out Vector2 bMax)
        {
            bMin = new Vector2(float.MaxValue, float.MaxValue);
            bMax = new Vector2(float.MinValue, float.MinValue);
            foreach (int vi in island)
            {
                var p = uv3[vi];
                if (p.x < bMin.x) bMin.x = p.x;
                if (p.y < bMin.y) bMin.y = p.y;
                if (p.x > bMax.x) bMax.x = p.x;
                if (p.y > bMax.y) bMax.y = p.y;
            }
        }

        // ─── 拖拽交互处理 ─────────────────────────────────────────────────────

        private void ProcessUV3PreviewInteraction(Rect r)
        {
            var e    = Event.current;
            var mScr = e.mousePosition;

            GetIslandBounds(selectedUVIsland, out Vector2 bMin, out Vector2 bMax);
            Vector2 center = (bMin + bMax) * 0.5f;

            Vector2 scrMin = UVToScreen(bMin, r);
            Vector2 scrMax = UVToScreen(bMax, r);
            float sxMin = Mathf.Min(scrMin.x, scrMax.x), sxMax = Mathf.Max(scrMin.x, scrMax.x);
            float syMin = Mathf.Min(scrMin.y, scrMax.y), syMax = Mathf.Max(scrMin.y, scrMax.y);

            const float hs = 7f;
            Vector2 topCenter  = UVToScreen(new Vector2(center.x, bMax.y), r);
            Vector2 rotPos     = new Vector2(topCenter.x, topCenter.y - 20f);
            var     rotRect    = new Rect(rotPos.x - hs, rotPos.y - hs, hs * 2, hs * 2);
            Rect[]  scaleRects =
            {
                new Rect(sxMin - hs, syMin - hs, hs * 2, hs * 2),
                new Rect(sxMax - hs, syMin - hs, hs * 2, hs * 2),
                new Rect(sxMin - hs, syMax - hs, hs * 2, hs * 2),
                new Rect(sxMax - hs, syMax - hs, hs * 2, hs * 2),
            };
            var moveRect = new Rect(sxMin, syMin, sxMax - sxMin, syMax - syMin);

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                Vector2 mUV = ScreenToUV(mScr, r);
                if (rotRect.Contains(mScr))
                {
                    BeginUV3Drag(UV3DragMode.Rotate, mUV, center);
                    e.Use();
                }
                else
                {
                    bool hitScale = false;
                    foreach (var sr in scaleRects)
                    {
                        if (!sr.Contains(mScr)) continue;
                        BeginUV3Drag(UV3DragMode.Scale, mUV, center);
                        hitScale = true;
                        e.Use();
                        break;
                    }
                    if (!hitScale)
                    {
                        if (moveRect.Contains(mScr) && r.Contains(mScr))
                        {
                            BeginUV3Drag(UV3DragMode.Move, mUV, center);
                            e.Use();
                        }
                        else if (r.Contains(mScr) && TrySelectIslandAtUV(mUV))
                        {
                            // 点中了其他岛块，切换选中
                            e.Use();
                        }
                    }
                }
            }
            else if (e.type == EventType.MouseDrag && e.button == 0 && uv3DragMode != UV3DragMode.None)
            {
                ApplyUV3DragTransform(ScreenToUV(mScr, r));
                uv3PreviewDirty = true;
                e.Use();
                Repaint();
            }
            else if (e.type == EventType.MouseUp && uv3DragMode != UV3DragMode.None)
            {
                uv3DragMode         = UV3DragMode.None;
                uv3CacheAtDragStart = null;
                uv3Dirty            = true;
                e.Use();
            }
        }

        /// <summary>
        /// 在预览图中点击选岛：找到包围盒包含 uvPos 且面积最小的岛块，切换 selectedUVIsland。
        /// 返回 true 表示成功切换。
        /// </summary>
        private bool TrySelectIslandAtUV(Vector2 uvPos)
        {
            if (uv3Islands == null || uv3Islands.Count == 0) return false;
            var uv3 = uv3EditCache ?? curMesh.uv3;

            int   bestIndex = -1;
            float bestArea  = float.MaxValue;
            for (int ii = 0; ii < uv3Islands.Count; ii++)
            {
                GetIslandBoundsFromList(uv3Islands[ii], uv3, out Vector2 mn, out Vector2 mx);
                if (uvPos.x < mn.x || uvPos.x > mx.x || uvPos.y < mn.y || uvPos.y > mx.y) continue;
                float area = (mx.x - mn.x) * (mx.y - mn.y);
                if (area < bestArea) { bestArea = area; bestIndex = ii; }
            }

            if (bestIndex < 0 || bestIndex == selectedUVIsland) return false;
            selectedUVIsland = bestIndex;
            uv3PreviewDirty  = true;
            Repaint();
            return true;
        }

        private void BeginUV3Drag(UV3DragMode mode, Vector2 mouseUV, Vector2 islandCenter)
        {
            uv3DragMode         = mode;
            uv3DragStartMouseUV = mouseUV;
            uv3DragIslandCenter = islandCenter;
            if (uv3EditCache == null) uv3EditCache = (Vector2[])curMesh.uv3.Clone();
            uv3CacheAtDragStart = (Vector2[])uv3EditCache.Clone();
        }

        private void ApplyUV3DragTransform(Vector2 curMouseUV)
        {
            if (uv3CacheAtDragStart == null || uv3Islands == null) return;
            var     island = uv3Islands[selectedUVIsland];
            Vector2 pivot  = uv3DragIslandCenter;

            switch (uv3DragMode)
            {
                case UV3DragMode.Move:
                {
                    Vector2 delta = curMouseUV - uv3DragStartMouseUV;
                    foreach (int vi in island)
                        uv3EditCache[vi] = uv3CacheAtDragStart[vi] + delta;
                    break;
                }
                case UV3DragMode.Scale:
                {
                    // 分别计算 X/Y 缩放比，实现非等比缩放
                    Vector2 d0 = uv3DragStartMouseUV - pivot;
                    Vector2 d1 = curMouseUV           - pivot;
                    float sx = Mathf.Abs(d0.x) > 1e-6f ? d1.x / d0.x : 1f;
                    float sy = Mathf.Abs(d0.y) > 1e-6f ? d1.y / d0.y : 1f;
                    foreach (int vi in island)
                    {
                        Vector2 local = uv3CacheAtDragStart[vi] - pivot;
                        uv3EditCache[vi] = pivot + new Vector2(local.x * sx, local.y * sy);
                    }
                    break;
                }
                case UV3DragMode.Rotate:
                {
                    float a0  = Mathf.Atan2(uv3DragStartMouseUV.y - pivot.y, uv3DragStartMouseUV.x - pivot.x);
                    float a1  = Mathf.Atan2(curMouseUV.y           - pivot.y, curMouseUV.x           - pivot.x);
                    float da  = a1 - a0;
                    float cos = Mathf.Cos(da), sin = Mathf.Sin(da);
                    foreach (int vi in island)
                    {
                        Vector2 local = uv3CacheAtDragStart[vi] - pivot;
                        uv3EditCache[vi] = pivot + new Vector2(
                            local.x * cos - local.y * sin,
                            local.x * sin + local.y * cos);
                    }
                    break;
                }
            }
        }

        // ─── Handle 绘制 ──────────────────────────────────────────────────────

        private void DrawUV3IslandHandles(Rect r)
        {
            GetIslandBounds(selectedUVIsland, out Vector2 bMin, out Vector2 bMax);
            Vector2 center = (bMin + bMax) * 0.5f;

            Vector2 scrMin = UVToScreen(bMin, r);
            Vector2 scrMax = UVToScreen(bMax, r);
            float sxMin = Mathf.Min(scrMin.x, scrMax.x), sxMax = Mathf.Max(scrMin.x, scrMax.x);
            float syMin = Mathf.Min(scrMin.y, scrMax.y), syMax = Mathf.Max(scrMin.y, scrMax.y);

            var lineCol   = new Color(0.3f, 0.7f, 1f,  0.9f);
            var cornerCol = new Color(0.3f, 0.7f, 1f,  1f);
            var rotCol    = new Color(1f,   0.85f, 0.1f, 1f);
            const float T  = 1f;
            const float HS = 5f;

            // 包围盒四条边
            EditorGUI.DrawRect(new Rect(sxMin, syMin, sxMax - sxMin, T), lineCol);
            EditorGUI.DrawRect(new Rect(sxMin, syMax, sxMax - sxMin, T), lineCol);
            EditorGUI.DrawRect(new Rect(sxMin, syMin, T, syMax - syMin), lineCol);
            EditorGUI.DrawRect(new Rect(sxMax, syMin, T, syMax - syMin + T), lineCol);

            // 四角缩放 handle
            void Box(float cx, float cy, Color c) =>
                EditorGUI.DrawRect(new Rect(cx - HS, cy - HS, HS * 2, HS * 2), c);
            Box(sxMin, syMin, cornerCol);
            Box(sxMax, syMin, cornerCol);
            Box(sxMin, syMax, cornerCol);
            Box(sxMax, syMax, cornerCol);

            // 旋转 handle（顶部中央上方 20px，黄色方块 + 连接线）
            Vector2 topCenter = UVToScreen(new Vector2(center.x, bMax.y), r);
            Vector2 rotPos    = new Vector2(topCenter.x, topCenter.y - 20f);
            EditorGUI.DrawRect(new Rect(topCenter.x - 0.5f, rotPos.y, T, 20f), lineCol);
            Box(rotPos.x, rotPos.y, rotCol);

            // 当前操作模式提示
            if (uv3DragMode != UV3DragMode.None)
            {
                string label = uv3DragMode == UV3DragMode.Move   ? "移动中" :
                               uv3DragMode == UV3DragMode.Scale  ? "缩放中" : "旋转中";
                GUI.Label(new Rect(r.x + 4, r.y + 4, 60, 16), label, EditorStyles.miniLabel);
            }
        }

        private void RebuildUV3PreviewTex()
        {
            if (curMesh == null) return;
            var uv3 = uv3EditCache ?? curMesh.uv3;
            if (uv3 == null || uv3.Length == 0) return;

            const int TS = 270;
            if (uv3PreviewTex == null || uv3PreviewTex.width != TS)
                uv3PreviewTex = new Texture2D(TS, TS, TextureFormat.RGBA32, false);

            // Color32 比 Color 节省 75% 内存（4 byte vs 16 byte per pixel）
            var pix    = new Color32[TS * TS];
            var bg     = new Color32(31,  31,  31,  255);
            var gridC  = new Color32(97,  97,  97,  255);
            for (int i = 0; i < pix.Length; i++) pix[i] = bg;

            // 动态网格线（根据 gridCols / gridRows）
            for (int c = 0; c <= gridCols; c++)
            {
                int p = c == gridCols ? TS - 1 : Mathf.RoundToInt((float)c / gridCols * (TS - 1));
                p = Mathf.Clamp(p, 0, TS - 1);
                for (int y = 0; y < TS; y++) pix[y * TS + p] = gridC;
            }
            for (int rr = 0; rr <= gridRows; rr++)
            {
                int p = rr == gridRows ? TS - 1 : Mathf.RoundToInt((float)rr / gridRows * (TS - 1));
                p = Mathf.Clamp(p, 0, TS - 1);
                for (int x = 0; x < TS; x++) pix[p * TS + x] = gridC;
            }


            int[] tris     = curMesh.triangles;
            int   triCount = tris.Length / 3;

            if (uv3Islands != null && uv3Islands.Count > 0)
            {
                int[] vertToIsland = new int[uv3.Length];
                for (int i = 0; i < vertToIsland.Length; i++) vertToIsland[i] = -1;
                for (int ii = 0; ii < uv3Islands.Count; ii++)
                    foreach (int vi in uv3Islands[ii]) vertToIsland[vi] = ii;

                for (int t = 0; t < triCount; t++)
                {
                    int i0 = tris[t * 3], i1 = tris[t * 3 + 1], i2 = tris[t * 3 + 2];
                    int isl = i0 < vertToIsland.Length ? vertToIsland[i0] : -1;
                    if (hideOtherIslands && isl != selectedUVIsland) continue;
                    Color32 c = isl >= 0 ? (Color32)IslandColors[isl % IslandColors.Length] : new Color32(128, 128, 128, 255);
                    if (isl == selectedUVIsland) c = new Color32(255, 255, 255, 255);
                    DrawUVTriangle(pix, TS, uv3[i0], uv3[i1], uv3[i2], c);
                }
            }
            else
            {
                var defCol = new Color32(140, 140, 140, 255);
                for (int t = 0; t < triCount; t++)
                    DrawUVTriangle(pix, TS, uv3[tris[t * 3]], uv3[tris[t * 3 + 1]], uv3[tris[t * 3 + 2]], defCol);
            }

            uv3PreviewTex.SetPixels32(pix);
            uv3PreviewTex.Apply();
        }

        private static void DrawUVTriangle(Color32[] pix, int TS, Vector2 a, Vector2 b, Vector2 c, Color32 col)
        {
            DrawUVLine(pix, TS, a, b, col);
            DrawUVLine(pix, TS, b, c, col);
            DrawUVLine(pix, TS, c, a, col);
        }

        private static void DrawUVLine(Color32[] pix, int TS, Vector2 a, Vector2 b, Color32 col)
        {
            int x0 = Mathf.Clamp(Mathf.RoundToInt(a.x * (TS - 1)), 0, TS - 1);
            int y0 = Mathf.Clamp(Mathf.RoundToInt(a.y * (TS - 1)), 0, TS - 1);
            int x1 = Mathf.Clamp(Mathf.RoundToInt(b.x * (TS - 1)), 0, TS - 1);
            int y1 = Mathf.Clamp(Mathf.RoundToInt(b.y * (TS - 1)), 0, TS - 1);
            int dx = Mathf.Abs(x1 - x0), dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;
            for (int guard = 0; guard < TS * 3; guard++)
            {
                pix[y0 * TS + x0] = col;
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx)  { err += dx; y0 += sy; }
            }
        }

        #endregion

        #region Save Mesh Asset (internal)

        /// <summary>返回（或创建）紧邻 sourceMesh 所在目录的 MeshVariant 子文件夹的 Asset 相对路径。</summary>
        private static string GetOrCreateMeshVariantFolder(Mesh sourceMesh)
        {
            var path       = AssetDatabase.GetAssetPath(sourceMesh);
            var folder     = string.IsNullOrEmpty(path) ? "Assets" : Path.GetDirectoryName(path).Replace('\\', '/');
            if (folder == "Library") folder = "Assets";
            if (path.Contains("MeshVariant")) return folder;

            var rel      = folder == "Assets" ? "" : folder.Replace("Assets/", "");
            var fullPath = string.IsNullOrEmpty(rel)
                ? Path.Combine(Application.dataPath, "MeshVariant")
                : Path.Combine(Application.dataPath, rel, "MeshVariant");

            if (Directory.Exists(fullPath))
                return folder == "Assets" ? "Assets/MeshVariant" : folder + "/MeshVariant";

            var guid = AssetDatabase.CreateFolder(folder, "MeshVariant");
            return AssetDatabase.GUIDToAssetPath(guid);
        }

        private static Mesh SaveMeshAsset(Mesh srcMesh, string filename)
        {
            var assetPath = GetOrCreateMeshVariantFolder(srcMesh) + "/" + filename + ".asset";
            AssetDatabase.CreateAsset(Object.Instantiate(srcMesh), assetPath);
            Debug.Log("Auto Create Mesh Asset exported: " + assetPath);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            return mesh != null ? mesh : srcMesh;
        }
        #endregion
    }
}
