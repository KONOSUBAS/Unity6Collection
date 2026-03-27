#if USE_LWGUI
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LWGUI;

using Unity.EditorCoroutines.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Yongshi.Rendering.M03
{
	[Serializable]
	public class GradientObject : ScriptableObject
	{
		[SerializeField, GradientUsage(false, ColorSpace.Gamma)] public Gradient gradientSrgb = new Gradient();
		[SerializeField, GradientUsage(false, ColorSpace.Linear)] public Gradient gradientLiner = new Gradient();
	}
    public class MultiRampHelper
	{
		
		#region RampEditor

		static MultiRampHelper()
		{
			Undo.undoRedoPerformed += SaveAndReimport;
		}

		private static void SaveAndReimport()
		{
			if (undoImporter)
			{
				var path = undoImporter.assetPath;
				var ramp = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
				var systemPath = projectPath + path;
				VersionControlHelper.Checkout(path);
				
				var multiRampObject = GetMultiRampFromTexture(undoImporter, 999);
				ramp = CreateMultiRamp(ramp, multiRampObject, undoDefaultWidth, undoDefaultHeight);
				File.WriteAllBytes(systemPath, ramp.EncodeToPNG());
				undoImporter.SaveAndReimport();
			}
		}

		public static readonly string projectPath = Application.dataPath.Substring(0, Application.dataPath.Length - 6);

		public static SavedString lastSavePath = new SavedString("P10.ShaderGUI.MultiRampHelper.lastSavePath", "Assets");

		private static readonly GUIContent _iconAdd =
			new GUIContent(EditorGUIUtility.IconContent("d_Toolbar Plus").image, "Add");

		private static readonly GUIContent _iconRemove =
			new GUIContent(EditorGUIUtility.IconContent("d_winbtn_win_close").image, "Remove");

		private static EditorCoroutine createNewMultiRamp;
		private static EditorCoroutine delaySaveToDisk;
		public static bool RampEditor(
			Rect               rampFieldRect,
			Texture2D          ramp,
			string             defaultFileName,
			int                defaultWidth,
			int                defaultHeight,
			int                defaultRampCount,
			out int            rampCount,
			Action<Texture2D>  createCallback)
		{
			rampCount = 0;
			var showAddButton = defaultRampCount >= 999;
			var singleButtonWidth = 40;
			// used to read/write Gradient value in code
			var assetImporter = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(ramp)) as TextureImporter;
			if (!assetImporter)
			{
				// Create button
				EditorGUI.BeginDisabledGroup(createNewMultiRamp != null);
				if (GUI.Button(rampFieldRect, "Create New Ramp Texture"))
				{
					var newMultiRampObject = new List<GradientObject>();
					for (int i = 0; i < (showAddButton ? 1 : defaultRampCount); i++)
						newMultiRampObject.Add(CreateGradientObject());
					createNewMultiRamp = EditorCoroutineUtility.StartCoroutine(CreateNewMultiRampAsync(createCallback,
						defaultFileName,
						defaultWidth,
						defaultHeight, newMultiRampObject), "Create New Ramp Texture");
				}
				EditorGUI.EndDisabledGroup();
				return false;
			}
			
			var multiRampObject = GetMultiRampFromTexture(assetImporter, defaultRampCount);
			if (multiRampObject == null)
			{
				EditorGUI.HelpBox(rampFieldRect, "不是一个可编辑的Ramp", MessageType.Warning);
				rampFieldRect.x += 200;
				rampFieldRect.width -= 200;
				if (GUI.Button(rampFieldRect, "转化"))
				{
					createNewMultiRamp = EditorCoroutineUtility.StartCoroutine(CreateNewMultiRampAsync(createCallback,
						ramp.name,
						128,
						4, ConvertTex2MultiRamp.DoConvertTex2MultiRamp(ramp, defaultHeight)), "Create Multi Ramp");
				}
				return false;
			}
			
			rampCount = multiRampObject.Count;
			if (defaultRampCount < 999 && rampCount != defaultRampCount)
			{
				EditorGUI.HelpBox(rampFieldRect, $"只支持 ramp 条数为 {defaultRampCount} 的 Tex", MessageType.Warning);
				return false;
			}
			var hasChange = false;
			if (showAddButton)
			{
				var addRect = new Rect(rampFieldRect.x + rampFieldRect.width - singleButtonWidth, rampFieldRect.y + rampCount * EditorGUIUtility.singleLineHeight, singleButtonWidth, EditorGUIUtility.singleLineHeight);

				if (GUI.Button(addRect, _iconAdd))
				{
					multiRampObject.Add(CreateGradientObject(multiRampObject.Count > 0 ? multiRampObject[multiRampObject.Count - 1]:null));
					hasChange = true;
				}
			}

			bool isLiner = !assetImporter.sRGBTexture && PlayerSettings.colorSpace == ColorSpace.Linear;
			// used to modify Gradient value for users
			List<SerializedObject> serializedObjects = new List<SerializedObject>();
			List<SerializedProperty> serializedProperties = new List<SerializedProperty>();
			foreach (var gradientObject in multiRampObject)
			{
				SerializedObject serializedObject = new SerializedObject(gradientObject);
				// MultiRampObject > SerializedObject
				serializedObject.Update();
				serializedObjects.Add(serializedObject);
				serializedProperties.Add(serializedObject.FindProperty(isLiner ? "gradientLiner" : "gradientSrgb"));
			}

			
			// Gradient Editor
			var previewRect = new Rect(rampFieldRect.x + 1, rampFieldRect.y + 1, rampFieldRect.width - 2, EditorGUIUtility.singleLineHeight - 2);
			for (int i = 0; i < serializedProperties.Count; i++)
			{
				EditorGUI.BeginChangeCheck();
				EditorGUI.PropertyField(previewRect, serializedProperties[i], GUIContent.none);

				if (showAddButton)
				{
					var removeRect = new Rect(previewRect.x + previewRect.width, previewRect.y, _iconRemove.image.width, _iconRemove.image.height);
					if (EditorGUIHelper.DrawTextureButton(removeRect, _iconRemove.image))
					{
						multiRampObject.RemoveAt(i);
						hasChange = true;
					}
				}
				
				if (EditorGUI.EndChangeCheck())
				{
					hasChange = true;
				}
				previewRect.y += EditorGUIUtility.singleLineHeight;
			}
			
			
			// Save gradient changes
			if (hasChange)
			{
				// SerializedObject > MultiRampObject
				foreach (var serializedObject in serializedObjects)
					serializedObject.ApplyModifiedProperties();
				// MultiRampObject > Tex
				SetMultiRampToTexture(ramp, multiRampObject, ramp.width, defaultHeight);
			}
			
			return hasChange;
		}

		// SaveFilePanel 会报错，有看到类似的问题，目前用协程解决（不在ongui过程中打开SaveFilePanel）
		// https://discussions.unity.com/t/editorutility-savefilepanel-and-beginhorizontal-cause-object-reference-not-set/187506
		// 下一帧调用
		public static void CreateNewMultiRamp(
			Action<Texture2D>       createCallback,
			string defaultFileName,
			int defaultWidth,
			int defaultHeight,
			List<GradientObject> multiRampObject)
		{
			
			if (multiRampObject != null && multiRampObject.Count > 0)
			{
				if (!Directory.Exists(projectPath + lastSavePath))
					Directory.CreateDirectory(projectPath + lastSavePath);

				var absPath = EditorUtility.SaveFilePanel("Create New Ramp Texture", lastSavePath, defaultFileName, "png");

				if (absPath.StartsWith(projectPath))
				{
					//Create texture and save PNG
					var saveUnityPath = absPath.Replace(projectPath, String.Empty);
					lastSavePath.value = Path.GetDirectoryName(saveUnityPath);
					CreateAndSaveNewMultiRamp(defaultWidth, defaultHeight, saveUnityPath, multiRampObject);
					// VersionControlHelper.Add(saveUnityPath);
					//Load created texture
					createCallback?.Invoke(AssetDatabase.LoadAssetAtPath<Texture2D>(saveUnityPath));
					
				}
				else if (absPath != String.Empty)
				{
					EditorUtility.DisplayDialog("Invalid Path", "Please select the subdirectory of '" + projectPath + "'", "Retry", "Cancel");
				}
			}
		}	
		public static IEnumerator CreateNewMultiRampAsync(
			Action<Texture2D>       createCallback,
			string             		defaultFileName,
			int                		defaultWidth,
			int                		defaultHeight,
			List<GradientObject>    multiRampObject)
		{
			yield return null;
			try
			{
				CreateNewMultiRamp(
					createCallback,
					defaultFileName,
					defaultWidth,
					defaultHeight,
					multiRampObject);
			}
			catch (Exception e)
			{
				Debug.LogError(e);
			}
			finally
			{
				EditorCoroutineUtility.StopCoroutine(createNewMultiRamp);
				createNewMultiRamp = null;
			}
		}

		public static bool HasGradient(AssetImporter assetImporter, int defaultRampCount)
		{
			
			var rampJson = assetImporter.userData.Split('#');
			var isMultiRamp = rampJson.Length == 2 && rampJson[1].Equals("MULTI@RAMP");
			if (!isMultiRamp) return false;
			if (defaultRampCount < 999)
			{
				if (rampJson[0] != " ")
				{
					var rampJsons = rampJson[0].Split('@');
					return rampJsons.Length == defaultRampCount;
				}
				return false;
			}
			return true;
		}
		
		public static List<GradientObject> GetMultiRampFromTexture(TextureImporter assetImporter, int defaultRampCount)
		{
			if (assetImporter != null && HasGradient(assetImporter, defaultRampCount))
			{
				DecodeMultiRampFromJSON(assetImporter.userData, out var multiRampObject);
				return multiRampObject;
			}
			else
			{
				// Debug.LogError("Can not find texture: "
				// 			 + texture.name
				// 			 + " or it's userData on disk! \n"
				// 			 + "If you are moving or copying the Ramp Map, make sure your .meta file is not lost!");
				return null;
			}
		}

		public static TextureImporter undoImporter;
		public static int undoDefaultRampCount;
		public static int undoDefaultWidth;
		public static int undoDefaultHeight;
		public static void SetMultiRampToTexture(Texture texture, List<GradientObject> multiRampObject, 
		int                defaultWidth,
		int                defaultHeight)
		{
			if (texture == null || multiRampObject == null || multiRampObject.Count <= 0) return;

			var ramp = (Texture2D)texture;
			// Save to texture
			var path = AssetDatabase.GetAssetPath(texture);
			var assetImporter = AssetImporter.GetAtPath(path) as TextureImporter;
			if (assetImporter)
			{
				// Save gradient JSON to userData
				Undo.RegisterCompleteObjectUndo(assetImporter, "Encode MultiRamp To JSON");
				var linear = !assetImporter.sRGBTexture && PlayerSettings.colorSpace == ColorSpace.Linear;
				// isLiner ? "gradientLiner" : "gradientSrgb"
				foreach (var gradientObject in multiRampObject)
				{
					if (linear)
						gradientObject.gradientSrgb = LinearToSrgb(gradientObject.gradientLiner);
					else
						gradientObject.gradientLiner = SrgbToLinear(gradientObject.gradientSrgb);
				}
				
				assetImporter.userData = EncodeMultiRampToJSON(multiRampObject);
				undoImporter = assetImporter;
				undoDefaultWidth =		defaultWidth;
				undoDefaultHeight =		defaultHeight;
				ramp = CreateMultiRamp(ramp, multiRampObject, defaultWidth, defaultHeight);
				// Save texture to disk
				if (delaySaveToDisk == null)
				{
					delaySaveToDisk = EditorCoroutineUtility.StartCoroutine(DelaySaveToDisk(path, ramp), "delaySaveToDisk");
				}
			}
		}

		public static IEnumerator DelaySaveToDisk(string path, Texture2D ramp)
		{
			yield return new WaitForSeconds(1.0f); //最频繁一秒保存一次
			var systemPath = projectPath + path;
			VersionControlHelper.Checkout(path);
			File.WriteAllBytes(systemPath, ramp.EncodeToPNG());
			EditorCoroutineUtility.StopCoroutine(delaySaveToDisk);
			delaySaveToDisk = null;
		}

		private static string EncodeMultiRampToJSON(List<GradientObject> multiRampObject)
		{
			string savedJSON = " ";
			if (multiRampObject != null && multiRampObject.Count > 0)
			{
				savedJSON = "";
				foreach (var gradientObject in multiRampObject)
				{
					savedJSON += EditorJsonUtility.ToJson(gradientObject) + "@";
				}
				savedJSON = savedJSON.Substring(0, savedJSON.Length - 1);

			}
			return savedJSON + "#MULTI@RAMP";
		}
		private static void DecodeMultiRampFromJSON(string json, out List<GradientObject> multiRampObject)
		{
			multiRampObject = new List<GradientObject>();
			var subJSONs = json.Split('#');
			string subJSON = subJSONs[0];
			if (subJSON != " " )
			{
				var rampJsons = subJSON.Split('@');
				foreach (var rampJson in rampJsons)
				{
					var gradientObject = ScriptableObject.CreateInstance<GradientObject>();
					EditorJsonUtility.FromJsonOverwrite(rampJson, gradientObject);
					multiRampObject.Add(gradientObject);
				}
			}
		}

		public static Gradient SrgbToLinear(Gradient gradient)
		{
			var colorKeys = gradient.colorKeys;
			var alphaKeys = gradient.alphaKeys;
			for (var i = 0; i < colorKeys.Length; i++)
			{
				colorKeys[i] = new GradientColorKey(
					colorKeys[i].color.linear, colorKeys[i].time);
			}
			for (var i = 0; i < alphaKeys.Length; i++)
			{
				alphaKeys[i] = new GradientAlphaKey(
					Mathf.GammaToLinearSpace(alphaKeys[i].alpha),
					alphaKeys[i].time);
			}
			return new Gradient()
			{
				colorKeys = colorKeys,
				alphaKeys = alphaKeys,
			};
		}
		public static Gradient LinearToSrgb(Gradient gradient)
		{
			var colorKeys = gradient.colorKeys;
			var alphaKeys = gradient.alphaKeys;
			for (var i = 0; i < colorKeys.Length; i++)
			{
				colorKeys[i] = new GradientColorKey(
					colorKeys[i].color.gamma, colorKeys[i].time);
			}
			for (var i = 0; i < alphaKeys.Length; i++)
			{
				alphaKeys[i] = new GradientAlphaKey(
					Mathf.LinearToGammaSpace(alphaKeys[i].alpha),
					alphaKeys[i].time);
			}
			return new Gradient()
			{
				colorKeys = colorKeys,
				alphaKeys = alphaKeys,
			};
		}


		public static GradientObject CreateGradientObject(GradientObject o = null)
		{
			if (o)
			{
				var instantiate = Object.Instantiate(o);
				return instantiate;
			}
			var gradientObject = ScriptableObject.CreateInstance<GradientObject>();
			gradientObject.gradientSrgb.colorKeys = new[] { new GradientColorKey(Color.black, 0.0f), new GradientColorKey(Color.white, 1.0f) };
			gradientObject.gradientSrgb.alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) };
			gradientObject.gradientLiner.colorKeys = new[] { new GradientColorKey(Color.black, 0.0f), new GradientColorKey(Color.white, 1.0f) };
			gradientObject.gradientLiner.alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) };
			return gradientObject;
		}
		public static bool CreateAndSaveNewMultiRamp(int width, int height, string unityPath, List<GradientObject> multiRampObject)
		{
			var ramp = CreateMultiRamp(null, multiRampObject, width, height);
			var png = ramp.EncodeToPNG();
			Object.DestroyImmediate(ramp);

			var systemPath = projectPath + unityPath;
			File.WriteAllBytes(systemPath, png);
			AssetDatabase.ImportAsset(unityPath);
			var textureImporter = AssetImporter.GetAtPath(unityPath) as TextureImporter;
			textureImporter.npotScale = TextureImporterNPOTScale.None;
			textureImporter.wrapMode = TextureWrapMode.Clamp;
			textureImporter.sRGBTexture = false;
			textureImporter.isReadable = true;
			textureImporter.textureCompression = TextureImporterCompression.Uncompressed;
			textureImporter.alphaSource = TextureImporterAlphaSource.FromInput;
			textureImporter.mipmapEnabled = false;
			
			var platformTextureSettings = textureImporter.GetDefaultPlatformTextureSettings();
			platformTextureSettings.format = TextureImporterFormat.RGBA32;
			platformTextureSettings.textureCompression = TextureImporterCompression.Uncompressed;
			textureImporter.SetPlatformTextureSettings(platformTextureSettings);

			//Gradient data embedded in userData
			textureImporter.userData = EncodeMultiRampToJSON(multiRampObject);
			textureImporter.SaveAndReimport();

			return true;
		}

		private static Texture2D CreateMultiRamp(Texture2D ramp, List<GradientObject> gradients, int width, int height)
		{
			if (ramp == null || ramp.height != height * gradients.Count)
				ramp = new Texture2D(width, height * gradients.Count, TextureFormat.RGBA32, true, true);
			var colors = GetPixelsFromMultiRamp(gradients, width, height);
			ramp.SetPixels(colors);
			ramp.Apply();
			return ramp;
		}

		private static Color[] GetPixelsFromMultiRamp(List<GradientObject> gradients, int width, int height)
		{
			var pixels = new Color[width * height * gradients.Count];
			for (var x = 0; x < width; x++)
			{
				var delta = x / ((float)width - 1);
				if (delta < 0) delta = 0;
				if (delta > 1) delta = 1;
				for (int k = 0; k < gradients.Count; k++)
				{
					var col = gradients[gradients.Count - 1 - k].gradientSrgb.Evaluate(delta);
					for (int i = 0; i < height; i++)
					{
						pixels[x + k * height * width + i * width] = col;
					}
				}
			}
			return pixels;
		}
		#endregion


		#region RampSelector
		public delegate void SwitchRampMapEvent(Texture2D selectedRamp);
		#endregion
	}
    
    public class MultiRampSelectorWindow : EditorWindow
    {
	    private static List<Texture2D>        _rampMaps = new List<Texture2D>();
	    private Vector2                       _scrollPosition;
	    private MultiRampHelper.SwitchRampMapEvent _switchRampMapEvent;
	    
	    

	    // public static void RampSelector(Rect rect, MultiRampHelper.SwitchRampMapEvent switchRampMapEvent, int defaultRampCount)
	    // {
		   //  var e = Event.current;
		   //  if (e.type != EventType.MouseDown || !rect.Contains(e.mousePosition)) return;
		   //  e.Use();
		   //  SearchUtils.Search(
			  //   AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" }).ToList(), 
			  //   _rampMaps, guid =>
			  //   {
				 //    var path = AssetDatabase.GUIDToAssetPath(guid);
				 //    var assetImporter = AssetImporter.GetAtPath(path);
				 //    return MultiRampHelper.HasGradient(assetImporter, defaultRampCount) ? AssetDatabase.LoadAssetAtPath<Texture2D>(path) : null;
			  //   }, 5);
		   //  ShowWindow(switchRampMapEvent);
	    // }
	    

	    public static void ShowWindow(MultiRampHelper.SwitchRampMapEvent switchRampMapEvent)
	    {
		    MultiRampSelectorWindow window = CreateInstance<MultiRampSelectorWindow>();
		    window.titleContent = new GUIContent("Ramp Selector");
		    window.minSize = new Vector2(400, 500);
		    window._switchRampMapEvent = switchRampMapEvent;
		    window.ShowAuxWindow();
	    }
		
	    private void OnGUI()
	    {
		    // ScrollViewGUI.OnGUI(_rampMaps.Count, ref _scrollPosition, (rect, i) =>
		    // {
			   //  var rampMap = _rampMaps[i];
			   //  if (rampMap)
			   //  {
				  //   var guiContent = new GUIContent(rampMap.name);
				  //   var buttonWidth = Mathf.Min(300f, Mathf.Max(GUI.skin.button.CalcSize(guiContent).x, rect.width * 0.35f));
				  //   var buttonRect = new Rect(rect.x + rect.width - buttonWidth, rect.y, buttonWidth, rect.height);
				  //   var previewRect = new Rect(rect.x, rect.y, rect.width - buttonWidth - 3.0f, rect.height);
				  //   if (GUI.Button(buttonRect, guiContent) && _switchRampMapEvent != null)
				  //   {
					 //    _switchRampMapEvent(rampMap);
					 //    Close();
				  //   }
				  //   EditorGUI.DrawPreviewTexture(previewRect, rampMap);
			   //  }
		    // });
	    }
    }
    
    public class ConvertTex2MultiRamp : EditorWindow
    {
	    private Texture2D ramp;
	    private int rampHeight = 4;
	    private static int precisionBias = 8;
	    private static int biasOffset = 0;
	    private static float minClamp = 0;
	    private static float maxClamp = 1;
	    private static EditorCoroutine createNewMultiRamp;
	    
	    [MenuItem(MenuItemGroup.ToolsExperimental + "MultiRamp/ConvertTex2MultiRamp")]
	    public static void ShowWindow()
	    {
		    GetWindow(typeof(ConvertTex2MultiRamp));
	    }
		
	    private void OnGUI()
	    {
		    ramp = EditorGUILayout.ObjectField(ramp, typeof(Texture2D), false) as Texture2D;
		    if (ramp)
		    {
			    rampHeight = EditorGUILayout.IntField("单条Ramp高", rampHeight);
			    EditorGUIHelper.DrawMinMaxSlider(EditorGUILayout.GetControlRect(), new GUIContent("clamp"), ref minClamp, ref maxClamp);
			    EditorGUI.BeginDisabledGroup(createNewMultiRamp != null);
			    if (GUILayout.Button("DoConvertTex2MultiRamp"))
			    {
				    createNewMultiRamp = EditorCoroutineUtility.StartCoroutine(CreateNewMultiRampAsync(null,
					    ramp.name,
					    128,
					    4, DoConvertTex2MultiRamp(ramp, rampHeight)), "Create Multi Ramp");
			    }
			    EditorGUI.EndDisabledGroup();
		    }
	    }

	    
	    public static IEnumerator CreateNewMultiRampAsync(Action<Texture2D>       createCallback,
		    string             		defaultFileName,
		    int                		defaultWidth,
		    int                		defaultHeight,
		    List<GradientObject>    multiRampObject)
	    {
		    yield return null;
		    try
		    {
			    MultiRampHelper.CreateNewMultiRamp(
				    createCallback,
				    defaultFileName,
				    defaultWidth,
				    defaultHeight,
				    multiRampObject);
		    }
		    catch (Exception e)
		    {
			    Debug.LogError(e);
		    }
		    finally
		    {
			    EditorCoroutineUtility.StopCoroutine(createNewMultiRamp);
			    createNewMultiRamp = null;
		    }
	    }
	    
	    private bool ColorEqual(Color c1, Color c2)
	    {
		    uint bias = 1u << precisionBias;
		    uint biasMinusOne = bias - 1;
		    
		    uint c1v = 0;
		    {
			    uint r = (uint)(c1.r * biasMinusOne);
			    uint g = (uint)(c1.g * biasMinusOne);
			    uint b = (uint)(c1.b * biasMinusOne);
			    uint a = (uint)(c1.a * biasMinusOne);
			    c1v = r * bias * bias * bias + g * bias * bias + b * bias + a;
		    }
		    uint c2v = 0;
		    {
			    uint r = (uint)(c2.r * biasMinusOne);
			    uint g = (uint)(c2.g * biasMinusOne);
			    uint b = (uint)(c2.b * biasMinusOne);
			    uint a = (uint)(c2.a * biasMinusOne);
			    c2v = r * bias * bias * bias + g * bias * bias + b * bias + a;
		    }
		    return c1v == c2v;
	    }
	    private static bool ColorEqualRGB(Color c1, Color c2)
	    {
		    int bias = 1 << precisionBias;
		    int biasMinusOne = bias - 1;
		    int offset = 0;
		    {
			    offset += Mathf.Abs((int)(c1.r * biasMinusOne) - (int)(c2.r * biasMinusOne));
			    offset += Mathf.Abs((int)(c1.g * biasMinusOne) - (int)(c2.g * biasMinusOne));
			    offset += Mathf.Abs((int)(c1.b * biasMinusOne) - (int)(c2.b * biasMinusOne));
		    }
		    return offset <= biasOffset * 3;
	    }
	    private static bool ColorEqualA(Color c1, Color c2)
	    {
		    int bias = 1 << precisionBias;
		    int biasMinusOne = bias - 1;
		    int offset = 0;
		    {
			    offset += Mathf.Abs((int)(c1.a * biasMinusOne) - (int)(c2.a * biasMinusOne));
		    }
		    return offset <= biasOffset;
	    }

	    private static List<GradientAlphaKey> CreateGradientAlphaKeys(int width, int height, int k, Color[] colors)
	    {
		    var alphaKeys = new List<GradientAlphaKey>();
		    var allColors = new List<Color>();
		    for (var x = 0; x < width; x++)
		    {
			    var delta = x / ((float)width - 1);
			    if (delta < 0) delta = 0;
			    if (delta > 1) delta = 1;
			    var color = colors[x + (k * height + height / 2) * width];
			    if (allColors.Count > 1)
			    {
				    // var centerColor = colorKeys[colorAllKeys.Count - 1].color;
				    // var calCenterColor = Color.Lerp(colorKeys[colorAllKeys.Count - 2].color, color, 0.5f);
				    // if (centerColor == calCenterColor)
				    // {
				    //  colorKeysIndex.RemoveAt(colorKeysIndex.Count - 1);
				    // }
				    var centerColor = allColors[allColors.Count - 1];
				    var calCenterColor = Color.Lerp(allColors[allColors.Count - 2], color, 0.5f);
				    if (ColorEqualA(centerColor, calCenterColor))
				    {
					    alphaKeys.RemoveAt(alphaKeys.Count - 1);
				    }
			    }
			    allColors.Add(color);
			    alphaKeys.Add(new GradientAlphaKey(color.a, delta));
		    }
		    return alphaKeys;
	    }
	    private static List<GradientColorKey> CreateGradientColorKeys(int width, int height, int k, Color[] colors)
	    {
		    
		    var colorKeys = new List<GradientColorKey>();
		    var allColors = new List<Color>();
		    for (var x = 0; x < width; x++)
		    {
			    var delta = x / ((float)width - 1);
			    if (delta < 0) delta = 0;
			    if (delta > 1) delta = 1;
			    var color = colors[x + (k * height + height / 2) * width];
			    if (allColors.Count > 1)
			    {
				    // var centerColor = colorKeys[colorAllKeys.Count - 1].color;
				    // var calCenterColor = Color.Lerp(colorKeys[colorAllKeys.Count - 2].color, color, 0.5f);
				    // if (centerColor == calCenterColor)
				    // {
				    //  colorKeysIndex.RemoveAt(colorKeysIndex.Count - 1);
				    // }

				    var centerColor = allColors[allColors.Count - 1];
				    var calCenterColor = Color.Lerp(allColors[allColors.Count - 2], color, 0.5f);
				    if (ColorEqualRGB(centerColor, calCenterColor))
				    {
					    colorKeys.RemoveAt(colorKeys.Count - 1);
				    }
			    }
			    allColors.Add(color);
			    colorKeys.Add(new GradientColorKey(color, delta));
		    }
		    return colorKeys;
	    }
	    private static GradientObject CreateGradientObject(int width, int height, int k, Color[] colors)
	    {
		    var multiRampObject = CreateInstance<GradientObject>();
		    
		    List<GradientColorKey> oldColorKeys;
		    List<GradientColorKey> colorKeys = null;
		    biasOffset = 0;
		    do
		    {
			    oldColorKeys = colorKeys;
			    colorKeys = CreateGradientColorKeys(width, height, k, colors);
			    biasOffset++;
		    } while (colorKeys.Count > 8);
		    if (oldColorKeys != null)
		    {
			    colorKeys.Clear();
			    var scale = (oldColorKeys.Count - 1) / 6.99f;
			    for (int i = 0; i < 8; i++)
			    {
				    colorKeys.Add(new GradientColorKey(oldColorKeys[(int)(i * scale)].color, oldColorKeys[(int)(i * scale)].time));
			    }
		    }
		    
		    List<GradientAlphaKey> oldAlphaKeys;
		    List<GradientAlphaKey> alphaKeys = null;
		    biasOffset = 0;
		    do
		    {
			    oldAlphaKeys = alphaKeys;
			    alphaKeys = CreateGradientAlphaKeys(width, height, k, colors);
			    biasOffset++;
		    } while (alphaKeys.Count > 8);

		    if (oldAlphaKeys != null)
		    {
			    alphaKeys.Clear();
			    var scale = (oldAlphaKeys.Count - 1) / 7f;
			    for (int i = 0; i < 8; i++)
			    {
				    alphaKeys.Add(new GradientAlphaKey(oldAlphaKeys[(int)(i * scale)].alpha, oldAlphaKeys[(int)(i * scale)].time));
			    }
		    }
		    
		    
		    multiRampObject.gradientSrgb.colorKeys = colorKeys.ToArray();
		    multiRampObject.gradientSrgb.alphaKeys = alphaKeys.ToArray();
		    multiRampObject.gradientLiner = MultiRampHelper.SrgbToLinear(multiRampObject.gradientSrgb);
		    return multiRampObject;
	    }
	    public static List<GradientObject> DoConvertTex2MultiRamp(Texture2D ramp, int rampHeight = 4)
	    {
		    var path = AssetDatabase.GetAssetPath(ramp);
		    var textureImporter = AssetImporter.GetAtPath(path) as TextureImporter;
		    if (textureImporter)
		    {
			    if (!textureImporter.isReadable)
			    {
				    textureImporter.isReadable = true;
				    textureImporter.sRGBTexture = false;
				    textureImporter.SaveAndReimport();
			    }
			    ramp = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
			    
			    var width = (int)((maxClamp - minClamp) * ramp.width + 0.001f);
			    var colors = ramp.GetPixels((int)(minClamp * ramp.width + 0.001f), 0, width, ramp.height);
			    var gradientsCount = ramp.height / rampHeight;

			    var multiRampObject = new List<GradientObject>();
			    for (int k = 0; k < gradientsCount; k++)
			    {
				    multiRampObject.Add(CreateGradientObject(width, rampHeight, k, colors));
			    }

			    multiRampObject.Reverse();
			    return multiRampObject;

		    }

		    return null;
	    }
    }
    
}


#endif