#if USE_LWGUI
using System;
using System.Collections.Generic;
using System.Linq;
using LWGUI;

using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Profiling;
using Yongshi.Rendering;
using Object = UnityEngine.Object;
#if UNITY_6000_0_OR_NEWER
using PropType = UnityEngine.Rendering.ShaderPropertyType;
#else
using PropType = UnityEditor.PropType;
#endif

namespace Yongshi.Rendering.M03
{
	enum ZWriteControl
	{
		Auto = 0,
		ForceEnabled = 1,
		ForceDisabled = 2
	}
	
	#region RenderTypeDrawer
	public class RenderTypeDrawer : PresetDrawer
	{
		public RenderTypeDrawer() : this("_") {}
		public RenderTypeDrawer(string group) : base(group, "character_surface"){}
		
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			EditorGUI.BeginChangeCheck();
			base.DrawProp(position, prop, label, editor);
			if (Helper.EndChangeCheck(metaDatas, prop))
			{
				var newIndex = (int)prop.floatValue;
				switch (newIndex)
				{
					case 0:
						metaDatas?.ApplyToEditingMaterial("cutout", "_AlphaClip");
						break;
					case 1:
						metaDatas?.ApplyToEditingMaterial("blend_mode", "_Blend");
						break;
				}
				metaDatas?.ApplyToEditingMaterial("zwrite_control", "_ZWriteControl");

				var extraProp = metaDatas?.GetProperty("_ZWrite");
				if (extraProp != null)
					Helper.SetShaderPassEnabled(prop.targets, new []{"DepthOnly"}, extraProp.floatValue > 0);
				ApplyRenderTypeToMaterials(prop);
			}
		}

		public override void Apply(MaterialProperty prop)
		{
			base.Apply(prop);
			var newIndex = (int)prop.floatValue;
			switch (newIndex)
			{
				case 0:
					metaDatas?.ApplyKeywordsAndPassesToMaterials("cutout", "_AlphaClip");
					break;
				case 1:
					metaDatas?.ApplyKeywordsAndPassesToMaterials("blend_mode", "_Blend");
					break;
			}
			metaDatas?.ApplyKeywordsAndPassesToMaterials("zwrite_control", "_ZWriteControl");

			var extraProp = metaDatas?.GetProperty("_ZWrite");
			if (extraProp != null)
				Helper.SetShaderPassEnabled(prop.targets, new []{"DepthOnly"}, extraProp.floatValue > 0);
			ApplyRenderTypeToMaterials(prop);
		}
		
		public static void ApplyRenderTypeToMaterials(MaterialProperty prop)
		{
			foreach (Material material in prop.targets)
			{
				if (material.HasProperty("_Surface"))
				{
					var surface = material.GetFloat("_Surface");
					if (surface > 0)
					{
						material.SetOverrideTag("RenderType", "Transparent");
						material.renderQueue = 3000 + (int)material.GetFloat("_QueueOffset");
					}
					else if (material.HasProperty("_AlphaClip"))
					{
						var alphaClip = material.GetFloat("_AlphaClip");
						if (alphaClip > 0)
						{
							material.SetOverrideTag("RenderType", "TransparentCutout");
							material.renderQueue = 2450 + (int)material.GetFloat("_QueueOffset");
						}
						else
						{
							material.SetOverrideTag("RenderType", "Opaque");
							material.renderQueue = 2000 + (int)material.GetFloat("_QueueOffset");
						}
					}
				}
			}
		}
	}
	
	
	#endregion
	
	#region BlendModeDrawer
	public class BlendModeDrawer : PresetDrawer
	{
		public BlendModeDrawer() : this("_") {}
		public BlendModeDrawer(string group) : base(group, "blend_mode"){}
	}
	
	
	#endregion
	
	#region CutoutDrawer
	public class CutoutDrawer : PresetDrawer
	{
		public CutoutDrawer() : this("_") {}
		public CutoutDrawer(string group) : base(group, "cutout"){}
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			EditorGUI.BeginChangeCheck();
			base.DrawProp(position, prop, label, editor);
			if (Helper.EndChangeCheck(metaDatas, prop))
			{
				RenderTypeDrawer.ApplyRenderTypeToMaterials(prop);
			}
		}

		public override void Apply(MaterialProperty prop)
		{
			base.Apply(prop);
			RenderTypeDrawer.ApplyRenderTypeToMaterials(prop);
		}

	}
	
	
	#endregion
	
	#region ZWriteControlDrawer
	public class ZWriteControlDrawer : PresetDrawer
	{
		public ZWriteControlDrawer() : this("_") {}
		public ZWriteControlDrawer(string group) : base(group, "zwrite_control"){}
		
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			EditorGUI.BeginChangeCheck();
			base.DrawProp(position, prop, label, editor);
			if (Helper.EndChangeCheck(metaDatas, prop))
			{
				var newIndex = (int)prop.floatValue;
				
				if (newIndex == (int)ZWriteControl.Auto)
					metaDatas?.ApplyToEditingMaterial("character_surface", "_Surface");
				
				var extraProp = metaDatas?.GetProperty("_ZWrite");
				if (extraProp != null)
					Helper.SetShaderPassEnabled(prop.targets, new []{"DepthOnly"}, extraProp.floatValue > 0);
			}
		}

		public override void Apply(MaterialProperty prop)
		{
			base.Apply(prop);
			var newIndex = (int)prop.floatValue;
				
			if (newIndex == (int)ZWriteControl.Auto)
				metaDatas?.ApplyKeywordsAndPassesToMaterials("character_surface", "_Surface");
			var extraProp = metaDatas?.GetProperty("_ZWrite");
			if (extraProp != null)
				Helper.SetShaderPassEnabled(prop.targets, new []{"DepthOnly"}, extraProp.floatValue > 0);
		}
	}
	
	
	#endregion
	
	#region EnvironmentRenderTypeDrawer
	public class EnvironmentRenderTypeDrawer : PresetDrawer
	{
		public EnvironmentRenderTypeDrawer() : this("_") {}
		public EnvironmentRenderTypeDrawer(string group) : base(group, "scene_surface"){}
		
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			EditorGUI.BeginChangeCheck();
			base.DrawProp(position, prop, label, editor);
			if (Helper.EndChangeCheck(metaDatas, prop))
			{
				ApplyRenderTypeToMaterials(prop.targets);
			}
		}

		public static void ApplyRenderTypeToMaterials(Object[] targets)
		{
			foreach (Material material in targets)
			{
				if (material.HasProperty("_SurfaceType") || material.HasProperty("_Surface"))
				{
					var surface = material.HasProperty("_SurfaceType") 
						? material.GetFloat("_SurfaceType") : material.GetFloat("_Surface");
					
					int queueOffset = material.HasProperty("_QueueOffset")
						? (int)material.GetFloat("_QueueOffset")
						: 0;
					switch (surface)
					{
						case 4:
							material.SetOverrideTag("RenderType", "Opaque");
							material.renderQueue = 2000 + queueOffset;
							break;
						case 3:
							material.SetOverrideTag("RenderType", "Transparent");
							material.renderQueue = 3000 + queueOffset;
							break;
						case 2:
							material.SetOverrideTag("RenderType", "Transparent");
							material.renderQueue = 3000 + queueOffset;
							break;
						case 1:
							material.SetOverrideTag("RenderType", "TransparentCutout");
							material.renderQueue = 2450 + queueOffset;
							break;
						case 0:
							material.SetOverrideTag("RenderType", "Opaque");
							material.renderQueue = 2000 + queueOffset;
							break;
					}
				}
			}
		}
		
		public override void Apply(MaterialProperty prop)
		{
			base.Apply(prop);
				ApplyRenderTypeToMaterials(prop.targets);
		}
	}

	#endregion
	
	
	#region UberMultiRampDrawer
	public class UberMultiRampDrawer : SubDrawer
	{
		protected string _defaultFileName;
		protected float  _defaultWidth;
		protected float  _defaultHeight = 4;
		protected int    _defaultRampCount;
		protected int    rampCount = 1;
		
		private static readonly GUIContent _iconMixImage = EditorGUIUtility.IconContent("darkviewbackground");

		protected override float GetVisibleHeight(MaterialProperty prop) => EditorGUIUtility.singleLineHeight;

		public UberMultiRampDrawer() : this(String.Empty) { }
		public UberMultiRampDrawer(string group) : this(group, 999) { }
		public UberMultiRampDrawer(string group, float defaultRampCount) : this(group, defaultRampCount, "RampMap") { }
		public UberMultiRampDrawer(string group, float defaultRampCount, string defaultFileName) : this(group, defaultRampCount, defaultFileName, 256) { }
		public UberMultiRampDrawer(string group, float defaultRampCount, string defaultFileName, float defaultWidth)
		{
			this.group = group;
			this._defaultFileName = defaultFileName;
			this._defaultWidth = Mathf.Max(2.0f, defaultWidth);
			this._defaultRampCount = (int)defaultRampCount;
		}

		protected override bool IsMatchPropType(MaterialProperty property) { return property.GetMatPropType() == PropType.Texture; }
		
		// TODO: undo
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			MaterialProperty rampCountProperty = metaDatas?.GetProperty("_RampCount");
			if (rampCountProperty != null) _defaultRampCount = (int)rampCountProperty.floatValue;
			
			// When switch ramp map
			MultiRampHelper.SwitchRampMapEvent OnSwitchRampMapEvent = newRampMap =>
			{
				prop.textureValue = newRampMap;
			};
			
			// Ramp buttons Rect
			var labelWidth = EditorGUIUtility.labelWidth;
			var indentLevel = EditorGUI.indentLevel;
			
			EditorGUIUtility.labelWidth = 0;
			EditorGUI.indentLevel = 0;
			
			var rampFieldRect = MaterialEditor.GetRectAfterLabelWidth(position);
			// Texture object field, handle switch texture event
			
			MultiRampHelper.RampEditor(rampFieldRect, 
				prop.textureValue as Texture2D, 
				_defaultFileName, 
				(int)_defaultWidth, 
				(int)_defaultHeight, 
				_defaultRampCount, 
				out rampCount,
				(ramp =>
				{
					prop.textureValue = ramp;
				})
				);
			EditorGUILayout.Space(EditorGUIUtility.singleLineHeight * Mathf.Max(0, rampCount + (_defaultRampCount >= 999 ? 0 : -1)));

			EditorGUIUtility.labelWidth = labelWidth;
			EditorGUI.indentLevel = indentLevel;
			
			// Manual replace ramp map
			EditorGUI.showMixedValue = prop.hasMixedValue;
			Rect texRect = position;
			texRect.height = EditorGUIUtility.singleLineHeight;
			{
				// var selectButtonRect = new Rect(texRect.x + 32, texRect.y - 1, 16, 20);
				// MultiRampSelectorWindow.RampSelector(selectButtonRect, OnSwitchRampMapEvent, _defaultRampCount);
			}
			editor.TexturePropertyMiniThumbnail(texRect, prop, label.text, label.tooltip);
			EditorGUI.showMixedValue = false;
		}
	}
	#endregion
	
	#region CheckDepth
	public class CheckDepthDecorator : SubDrawer
	{
		protected override float GetVisibleHeight(MaterialProperty prop)
		{
			return 0;
		}

		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			CheckRenderValid.CheckDepth();
		}
	}
	#endregion
	
	#region WikiHyperLinkDecorator

	public class WikiHyperLinkDecorator : SubDrawer
	{
		protected int pageId;
		protected string name;
		protected bool isLan;

		private string GetWikiLink()
		{
			if (isLan)
				return $"https://wiki.in.ys4fun.com/pages/viewpage.action?pageId={pageId}";
			else 
				return $"https://wiki.ys4fun.com/pages/viewpage.action?pageId={pageId}";
		}

		public WikiHyperLinkDecorator() : base(String.Empty)
		{
			
		}
		
		public WikiHyperLinkDecorator(string group, string name, string pageId) : base(group)
		{
			this.name = name;
			pageId = pageId.ToLower();
			isLan = !pageId[0].Equals('e');
			this.pageId = int.Parse(pageId.Substring(1));
		}
		
		protected override float GetVisibleHeight(MaterialProperty prop)
		{
			return EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
		}

		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			if (EditorGUI.LinkButton(position, name))
			{
				Application.OpenURL(GetWikiLink());
			}
		}
	}

	#endregion
	
	#region IDColorDrawer
	public class IDColorDrawer : SubDrawer
	{
		protected string defaultFileName;

		protected IDColorMaterialPropertyEditor  propertyEditor;
		protected override float GetVisibleHeight(MaterialProperty prop) { return EditorGUIUtility.singleLineHeight; }
	
		public IDColorDrawer() : this(String.Empty) { }
		public IDColorDrawer(string group) : this(group, "New IDColor") { }

		public IDColorDrawer(string group, string defaultFileName)
		{
			this.group = group;
			this.defaultFileName = defaultFileName;
		}
		protected override bool IsMatchPropType(MaterialProperty property) { return property.GetMatPropType() == PropType.Texture; }
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			if (!propertyEditor)
				propertyEditor = ScriptableObject.CreateInstance<IDColorMaterialPropertyEditor>();
			propertyEditor.OnInspectorGUI(position, prop, label, metaDatas?.GetMaterialEditor(), defaultFileName);
		}
	}
	#endregion
	
	#region Ramp2DDrawer
	public class Ramp2DDrawer : SubDrawer
	{
		protected string defaultFileName;
		protected RampDesc  desc;
		protected Ramp2DMaterialPropertyEditor  Ramp2DMaterialPropertyEditor;
		protected override float GetVisibleHeight(MaterialProperty prop) { return EditorGUIUtility.singleLineHeight; }
	
		public Ramp2DDrawer() : this(String.Empty) { }
		public Ramp2DDrawer(string group) : this(group, "New RampMap") { }
		public Ramp2DDrawer(string group, string defaultFileName) : this(group, defaultFileName, 256) { }
	
		public Ramp2DDrawer(string group, string defaultFileName, float defaultWidth) : this(group, defaultFileName, 256, 4) { }

		public Ramp2DDrawer(string group, string defaultFileName, float defaultWidth, float defaultHeight) : this(group, defaultFileName, 256, 4, 1) { }
		public Ramp2DDrawer(string group, string defaultFileName, float defaultWidth, float defaultHeight, float defaultCount)
		{
			this.group = group;
			this.defaultFileName = defaultFileName;
			this.desc = new RampDesc()
			{
				width = Mathf.Max(2, (int)defaultWidth),
				height = Mathf.Max(2, (int)defaultHeight),
				count = Mathf.Max(1, (int)defaultCount),
			};
		}
	
		protected override bool IsMatchPropType(MaterialProperty property) { return property.GetMatPropType() == PropType.Texture; }
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			if (!Ramp2DMaterialPropertyEditor)
				Ramp2DMaterialPropertyEditor = ScriptableObject.CreateInstance<Ramp2DMaterialPropertyEditor>();
			Ramp2DMaterialPropertyEditor.OnInspectorGUI(position, prop, label, metaDatas?.GetMaterialEditor(), desc, defaultFileName);
		}
	}
	#endregion
	
	#region SubSSSDrawer
	internal class SubSSSDrawer : SubDrawer
	{
		protected static readonly string DefaultRootPath = "Assets";

		protected string _rootPath;
		protected string _defaultFileName;
		protected float  _defaultResolution;
		
		private static readonly GUIContent _iconMixImage = EditorGUIUtility.IconContent("darkviewbackground");

		protected override float GetVisibleHeight(MaterialProperty prop) { return EditorGUIUtility.singleLineHeight * 2f; }

		public SubSSSDrawer() : this(String.Empty) { }
		public SubSSSDrawer(string group) : this(group, "_sss_lut") { }
		public SubSSSDrawer(string group, string defaultFileName) : this(group, defaultFileName, DefaultRootPath, 512) { }
		
		public SubSSSDrawer(string group, string defaultFileName, float defaultResolution) : this(group, defaultFileName, DefaultRootPath, defaultResolution) { }

		public SubSSSDrawer(string group, string defaultFileName, string rootPath, float defaultResolution)
		{
			if (!rootPath.StartsWith(DefaultRootPath))
			{
				Debug.LogError("SSSLut Root Path: '" + rootPath + "' must start with 'Assets'!");
				rootPath = DefaultRootPath;
			}
			this.group = group;
			this._defaultFileName = defaultFileName;
			this._defaultResolution = defaultResolution;
			this._rootPath = rootPath.Replace('.', '/');
		}
		protected override bool IsMatchPropType(MaterialProperty property) { return property.GetMatPropType() == PropType.Texture; }
		protected virtual void OnCreateNewSSSLutMap(Texture newTexture)
		{
			CheckSSSLutPlatformSettings(newTexture);
		}
		protected virtual void OnSSSLutPropUpdate(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor) { }
		
		protected virtual void OnSwitchSSSLutMap(Texture newTexture) { }
		protected virtual void OnEditSSSLutMap() { }

		public void CheckSSSLutPlatformSettings(Texture texture)
		{
			
		}

		public void OnSwitchSSSLutMapEvent(MaterialProperty prop, Texture2D newSSSLutMap)
		{
			if (!newSSSLutMap)
			{
				prop.textureValue = null;
				OnSwitchSSSLutMap(prop.textureValue);
			}
			var assetImporter = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(newSSSLutMap));
			if (assetImporter && SSSLutHelper.HasSSSLut(assetImporter))
			{
				prop.textureValue = newSSSLutMap;
				OnSwitchSSSLutMap(prop.textureValue);
			}
		}

		public void OnCreateNewSSSLutMapEvent(MaterialProperty prop, Texture2D newSSSLutMap)
		{
			prop.textureValue = newSSSLutMap;
			OnCreateNewSSSLutMap(prop.textureValue);
		}
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			bool isDirty;
			// Tex > SSSSettingsObject
			
			var settingsContainer = new SSSSettingsContainer(SSSLutHelper.GetSSSSettingsFromTexture(prop.textureValue, out isDirty));
			// SSSSettingsObject > SerializedObject
			settingsContainer.serializedObject?.Update();
			
			
			OnSSSLutPropUpdate(position, prop, label, editor);

			
			// Draw Label
			var labelRect = new Rect(position);//EditorGUILayout.GetControlRect();
			labelRect.yMax -= position.height * 0.5f;
			EditorGUI.PrefixLabel(labelRect, label);

			// SSSLut buttons Rect
			var labelWidth = EditorGUIUtility.labelWidth;
			var indentLevel = EditorGUI.indentLevel;
			var buttonRect = new Rect(position);//EditorGUILayout.GetControlRect();
			{
				EditorGUIUtility.labelWidth = 0;
				EditorGUI.indentLevel = 0;
				buttonRect.yMin += position.height * 0.5f;
				buttonRect = MaterialEditor.GetRectAfterLabelWidth(buttonRect);
				if (buttonRect.width < 50f) return;
			}
			
			
			// Draw SSSLut Editor
			bool hasSSSSettingsChanges = false, doSaveSSSSettings, doDiscardSSSSettings;
			Texture2D newCreatedTexture;
			SSSLutHelper.SSSLutEditor(buttonRect, prop, isDirty,
											  _defaultFileName, _rootPath, (int)_defaultResolution,
											  out newCreatedTexture, out doSaveSSSSettings, out doDiscardSSSSettings);
			if (newCreatedTexture != null)
				OnCreateNewSSSLutMapEvent(prop, newCreatedTexture);

            
			// Texture object field, handle switch texture event
			var sssLutFieldRect = MaterialEditor.GetRectAfterLabelWidth(labelRect);
			// sssSettings
			// SSSLut Editor
			if (settingsContainer.sssColor != null)
			{
				var sssLutPropertyRect = new Rect(sssLutFieldRect.x, sssLutFieldRect.y, sssLutFieldRect.width - 46, sssLutFieldRect.height);
				EditorGUI.BeginChangeCheck();
				EditorGUI.PropertyField(sssLutPropertyRect, settingsContainer.sssColor, GUIContent.none);
				if (EditorGUI.EndChangeCheck())
				{
					hasSSSSettingsChanges = true;
				}
			}
			// Save SSSSettings changes
			if (hasSSSSettingsChanges || doSaveSSSSettings)
			{
				// SerializedObject > SSSSettingsObject
				settingsContainer.serializedObject?.ApplyModifiedProperties();
				// SSSSettingsObject > Tex
				SSSLutHelper.SetSSSSettingsToTexture(prop.textureValue, settingsContainer.sssSettings, doSaveSSSSettings);
				OnEditSSSLutMap();
			}
			
			// Discard SSSSettings changes
			if (doDiscardSSSSettings)
			{
				// Tex > SSSSettingsObject
				settingsContainer.sssSettings = SSSLutHelper.GetSSSSettingsFromTexture(prop.textureValue, out isDirty, true);
				// SSSSettingsObject > SerializedObject
				settingsContainer.serializedObject?.Update();
				SSSLutHelper.SetSSSSettingsToTexture(prop.textureValue, settingsContainer.sssSettings, true);
				OnEditSSSLutMap();
			}
			
			var sssLutRect = new Rect(sssLutFieldRect.x, sssLutFieldRect.y, sssLutFieldRect.width, sssLutFieldRect.height);

			var width = sssLutRect.width;
			sssLutRect.width = 44;
			sssLutRect.x += width - 44;
			var previewRect = new Rect(sssLutRect.x + 1, sssLutRect.y + 1, sssLutRect.width - 19, sssLutRect.height - 2);
			{
				var selectButtonRect = new Rect(previewRect.xMax, sssLutRect.y, sssLutRect.width - previewRect.width, sssLutRect.height);
				
				// var e = Event.current;
				// if (e.type == EventType.MouseDown && selectButtonRect.Contains(e.mousePosition))
				// {
				// 	e.Use();
				// 	EditorGUIUtility.ShowObjectPicker<Texture2D>(null, false, $"t:{nameof(Texture2D)} SSSLut", 1001);
				//
				// }
				// if (EditorGUIUtility.GetObjectPickerControlID() == 1001)
				// {
				// 	OnSwitchSSSLutMapEvent(EditorGUIUtility.GetObjectPickerObject() as Texture2D);
				//
				// }
					
				var e = Event.current;
				if (e.type == UnityEngine.EventType.MouseDown && selectButtonRect.Contains(e.mousePosition))
				{
					e.Use();
					var textureGUIDs = AssetDatabase.FindAssets("t:Texture2D _sss_lut", new []{DefaultRootPath});
					var SSSLutMaps = textureGUIDs.Select((GUID) =>
					{
						var path = AssetDatabase.GUIDToAssetPath(GUID);
						var assetImporter = AssetImporter.GetAtPath(path);
						if (SSSLutHelper.HasSSSLut(assetImporter))
						{
							return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
						}
						else
							return null;
					}).ToArray();
					SSSLutSelectorWindow.ShowWindow(selectButtonRect, SSSLutMaps, newSssLutMap => OnSwitchSSSLutMapEvent(prop, newSssLutMap));
				}
				// SSSLutHelper.SSSLutSelector(selectButtonRect, _rootPath, OnSwitchSSSLutMapEvent);
				//
				// Manual replace SSSLut map
				EditorGUI.BeginChangeCheck();
				var newManualSelectedTexture = (Texture2D)EditorGUI.ObjectField(sssLutRect, prop.textureValue, typeof(Texture2D), false);
				if (Helper.EndChangeCheck(metaDatas, prop))
				{
					OnSwitchSSSLutMapEvent(prop, newManualSelectedTexture);
				}
			}
			

			// Preview texture override (larger preview, hides texture name)
			if (prop.hasMixedValue)
			{
				EditorGUI.DrawPreviewTexture(previewRect, _iconMixImage.image);
				GUI.Label(new Rect(previewRect.x + previewRect.width * 0.5f - 10, previewRect.y, previewRect.width * 0.5f, previewRect.height), "―");
			}
			else if (prop.textureValue != null)
				EditorGUI.DrawPreviewTexture(previewRect, prop.textureValue);
			
			EditorGUIUtility.labelWidth = labelWidth;
			EditorGUI.indentLevel = indentLevel;
		}
	
	}
	#endregion
	
	
	#region PreCalculateDrawer
	
	internal class SubLinkLinerStep2Drawer : SubDrawer
	{
		private string _extraPropName;
		private string _useLimit;
		public SubLinkLinerStep2Drawer(string group, string extraPropName): this(group, extraPropName, "true"){}
		public SubLinkLinerStep2Drawer(string group, string extraPropName, string useLimit)
		{
			this.group = group;
			this._extraPropName = extraPropName;
			this._useLimit = useLimit;
		}

		public override void BuildStaticMetaData(Shader inShader, MaterialProperty inProp, MaterialProperty[] inProps, PropertyStaticData inoutPropertyStaticData)
		{
			base.BuildStaticMetaData(inShader, inProp, inProps, inoutPropertyStaticData);
			inoutPropertyStaticData.AddExtraProperty(_extraPropName);;
		}

		public override void GetDefaultValueDescription(Shader           inShader,
			MaterialProperty inProp,
			MaterialProperty inDefaultProp,
			PerShaderData    inPerShaderData,
			PerMaterialData     inoutPerMaterialData)
		{
			if (string.IsNullOrEmpty(_extraPropName)
			    || !inoutPerMaterialData.propDynamicDatas.ContainsKey(_extraPropName)
			   )
			{
				Debug.LogError(inProp.name + " has no available min/max properties!");
				return;
			}

			inoutPerMaterialData.propDynamicDatas[inProp.name].defaultValueDescription =
				inoutPerMaterialData.propDynamicDatas[_extraPropName].defaultProperty.vectorValue.ToString();
		}

		protected override bool IsMatchPropType(MaterialProperty property) { return property.GetMatPropType() == PropType.Float || property.GetMatPropType() == PropType.Range; }

		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			EditorGUI.BeginChangeCheck();
			base.DrawProp(position, prop, label, editor);
			if (Helper.EndChangeCheck(metaDatas, prop))
			{
				ApplyProperty(prop);
			}
		}
		
		private void ApplyProperty(MaterialProperty prop)
		{
			if (!string.IsNullOrEmpty(_extraPropName))
			{
				var extraProp = metaDatas?.GetProperty(_extraPropName);
				if (extraProp != null && (extraProp.GetMatPropType() == PropType.Vector))
				{
					float minf = extraProp.vectorValue.x;
					float maxf = extraProp.vectorValue.y;
					ShaderPreComputationUtil.ConvertLinearStep2(minf, maxf, out float z, out float w);
					extraProp.vectorValue = new Vector4(minf, maxf, z * prop.floatValue, w * (_useLimit == "true" ? 1 : prop.floatValue));
				}
			}
		}
	}
	internal class SubLinerStep2Drawer : SubDrawer
	{
		private string _extraPropName;
		private string _useLimit;
		private SubDrawer subDrawer = new SubDrawer();
		public SubLinerStep2Drawer(string group) : this(group, string.Empty)
		{
			
		}
		public override void BuildStaticMetaData(Shader inShader, MaterialProperty inProp, MaterialProperty[] inProps, PropertyStaticData inoutPropertyStaticData)
		{
			base.BuildStaticMetaData(inShader, inProp, inProps, inoutPropertyStaticData);
			inoutPropertyStaticData.AddExtraProperty(_extraPropName);
		}

		public override void GetDefaultValueDescription(Shader           inShader,
			MaterialProperty inProp,
			MaterialProperty inDefaultProp,
			PerShaderData    inPerShaderData,
			PerMaterialData     inoutPerMaterialData)
		{
			if (string.IsNullOrEmpty(_extraPropName)
			    || !inoutPerMaterialData.propDynamicDatas.ContainsKey(_extraPropName)
			   )
			{
				Debug.LogError(inProp.name + " has no available min/max properties!");
				return;
			}

			inoutPerMaterialData.propDynamicDatas[inProp.name].defaultValueDescription =
				inoutPerMaterialData.propDynamicDatas[_extraPropName].defaultProperty.vectorValue.ToString();
		}
		public SubLinerStep2Drawer(string group, string extraPropName): this(group, extraPropName, "true"){}
		public SubLinerStep2Drawer(string group, string extraPropName, string useLimit)
		{
			this.group = group;
			this._extraPropName = extraPropName;
			this._useLimit = useLimit;
		}
		
		protected override bool IsMatchPropType(MaterialProperty property) { return property.GetMatPropType() == PropType.Vector; }

		public void ApplyProperty(MaterialProperty prop)
		{
			
		}

		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			float minf = prop.vectorValue.x;
			float maxf = prop.vectorValue.y;
			// define draw area
			Rect controlRect = position; // this is the full length rect area
			var labelWidth = EditorGUIUtility.labelWidth;
			EditorGUIUtility.labelWidth = 0;
			Rect inputRect = MaterialEditor.GetRectAfterLabelWidth(controlRect); // this is the remaining rect area after label's area

			// draw label
			EditorGUI.PrefixLabel(controlRect, label);

			// draw min max slider
			var indentLevel = EditorGUI.indentLevel;
			EditorGUI.indentLevel = 0;
			Rect[] splittedRect = Helper.SplitRect(inputRect, 3);

			EditorGUI.BeginChangeCheck();
			EditorGUI.showMixedValue = prop.hasMixedValue;
			var newMinf = EditorGUI.FloatField(splittedRect[0], minf);
			if (Helper.EndChangeCheck(metaDatas, prop))
			{
				ApplyProperty(prop, ref newMinf, ref maxf);
			}

			EditorGUI.BeginChangeCheck();
			EditorGUI.showMixedValue = prop.hasMixedValue;
			var newMaxf = EditorGUI.FloatField(splittedRect[2], maxf);
			if (Helper.EndChangeCheck(metaDatas, prop))
			{
				ApplyProperty(prop, ref minf, ref newMaxf);
			}

			EditorGUI.BeginChangeCheck();
			EditorGUI.showMixedValue = prop.hasMixedValue;
			if (splittedRect[1].width > 50f)
				EditorGUI.MinMaxSlider(splittedRect[1], ref minf, ref maxf, 0, 1);
			EditorGUI.showMixedValue = false;

			// write back min max if changed
			if (EditorGUI.EndChangeCheck())
			{
				ApplyProperty(prop, ref minf, ref maxf);
			}

			EditorGUI.indentLevel = indentLevel;
			EditorGUIUtility.labelWidth = labelWidth;
			
		}

		private void ApplyProperty(MaterialProperty materialProperty, ref float minf, ref float maxf)
		{
			minf = Mathf.Clamp(minf, 0, 1);
			maxf = Mathf.Clamp(maxf, 0, 1);
			ShaderPreComputationUtil.ConvertLinearStep2(minf, maxf, out float z, out float w);
			if (!string.IsNullOrEmpty(_extraPropName))
			{
				var extraProp = metaDatas?.GetProperty(_extraPropName);
				if (extraProp != null && (extraProp.GetMatPropType() == PropType.Float || 
				                          extraProp.GetMatPropType() == PropType.Range))
				{
					materialProperty.vectorValue = new Vector4(minf, maxf, z * extraProp.floatValue, w * (_useLimit == "true" ? 1 : extraProp.floatValue));
					return;
				}
			}
			materialProperty.vectorValue = new Vector4(minf, maxf, z, w);
		}
	}
	public class SubOcclusionRangeRemapDrawer : SubDrawer
	{

		public SubOcclusionRangeRemapDrawer(string group) : base(group)
		{
		}
		protected override float GetVisibleHeight(MaterialProperty prop) => 44;
		public override void DrawProp(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
		{
			var occlusionRange = prop.vectorValue.x;
			var occlusionStrength = prop.vectorValue.y;
			
			var oldLabelWidth = EditorGUIUtility.labelWidth;
			EditorGUIUtility.labelWidth = 0;
			EditorGUI.BeginChangeCheck();
			EditorGUI.showMixedValue = prop.hasMixedValue;
			position.height = 22;
			occlusionRange = EditorGUI.Slider(position, "Occlusion Range", occlusionRange, 0, 1);
			position.y += 22;
			occlusionStrength = EditorGUI.Slider(position, "Occlusion Strength", occlusionStrength, 0, 1);
			EditorGUI.showMixedValue = false;
			if (Helper.EndChangeCheck(metaDatas, prop))
			{
				prop.vectorValue = new Vector4(occlusionRange, occlusionStrength, 
					occlusionStrength/math.max(0.001f, occlusionRange),
					1 - occlusionStrength);
			}
			EditorGUIUtility.labelWidth = oldLabelWidth;
		}
	}
	
	#endregion
}


#endif