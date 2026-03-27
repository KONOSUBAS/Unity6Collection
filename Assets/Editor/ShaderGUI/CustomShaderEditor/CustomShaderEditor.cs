using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace UnityEditor
{
    public class CustomShaderEditor : ShaderGUI
    {
        static bool isShowDisplayName = true;

        MaterialProperty[] m_materialProperties;

        MaterialEditor m_materialEditor;

        List<MaterialProperty> texOptions = new List<MaterialProperty>();

        static readonly Color headerheaderBackground = new Color(0.1f, 0.1f, 0.1f, 0.2f);
        static readonly Color headerBackgroundLight = new Color(1f, 1f, 1f, 0.2f);
        public static Color headerBackground { get { return EditorGUIUtility.isProSkin ? headerheaderBackground : headerBackgroundLight; } }

        string[] surfaceType = new string[]
        {
            "Opaque",
            "Transparents",
            "Translucent"
        };

        string[] blendType = new string[]
        {
            "Alpha",
            "Premultiply",
            "Additive",
            "Multiply"
        };

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] props)
        {
            m_materialProperties = props;
            m_materialEditor = materialEditor;

            ShaderPropertiesGUI(materialEditor, props);
        }

        public virtual void ShaderPropertiesGUI(MaterialEditor materialEditor, MaterialProperty[] props)
        {
            Shader shader = (materialEditor.target as Material).shader;
            Material material = materialEditor.target as Material;
            materialEditor.SetDefaultGUIWidths();

            isShowDisplayName = EditorGUILayout.Toggle("显示名字(变量名)", isShowDisplayName);

            int InFoldIndex = -1;
            int InDisableIndex = -1;
            int texOptionCount = -10;
            int verticalIndex = 0;

            for (int i = 0; i < props.Length; i++)
            {
                if (texOptions.Count < texOptionCount + 1)
                {
                    texOptions.Add(props[i]);

                    if (texOptions.Count == texOptionCount + 1)
                    {
                        switch (texOptionCount)
                        {
                            case 1:
                                m_materialEditor.TexturePropertySingleLine(new GUIContent(PropName(texOptions[0])), texOptions[0], texOptions[1]);
                                break;
                            case 2:
                                m_materialEditor.TexturePropertySingleLine(new GUIContent(PropName(texOptions[0])), texOptions[0], texOptions[1], texOptions[2]);
                                break;
                        }

                        texOptionCount = -10;
                    }

                    continue;
                }

                //遍历每个字段的标签
                bool isSpecial = false;
                bool isCheckedShow = false;
                bool isMaterialNotEditable = material.hideFlags == HideFlags.NotEditable || material.hideFlags == HideFlags.HideAndDontSave;

                if (InDisableIndex > 0 || isMaterialNotEditable)
                {
                    --InDisableIndex;
                    GUI.enabled = false;
                }
                else
                {
                    GUI.enabled = true;
                }

                //折叠
                if (InFoldIndex > 0)
                {
                    --InFoldIndex;
                    isSpecial = true;
                }
                else if (InFoldIndex == 0)
                {
                    --InFoldIndex;
                }

                string[] attributes = shader.GetPropertyAttributes(i);

                if (attributes.Length == 0)
                {
                    if (InFoldIndex <= -1)
                    {
                        materialEditor.ShaderProperty(props[i], PropName(props[i]));
                    }
                    
                    continue;
                }

                foreach (var flag in attributes)
                {
                    
                    bool prev = EditorGUI.showMixedValue;
                    EditorGUI.showMixedValue = props[i].hasMixedValue;
                    
                    //前进后退
                    Indent(flag);

                    //分隔符
                    Separator(flag);

                    //关键字
                    Keyword(flag, props[i], material);

                    if (InFoldIndex > -1) continue;

                    //框
                    Vertical(flag, ref verticalIndex);

                    //折叠组
                    Flod(flag, props[i], isMaterialNotEditable, ref isSpecial, ref InFoldIndex, ref InDisableIndex);

                    //开关
                    HideBy(flag, props[i], ref isSpecial, ref isCheckedShow);

                    //下拉框
                    Popup(flag, props[i], ref isSpecial);

                    //透明通道
                    AlphaChannel(flag, props[i], ref isSpecial);

                    //
                    MinMaxSlider(flag, props[i], ref isSpecial, materialEditor);

                    //简单贴图
                    Tex(flag, props[i], ref isSpecial, ref texOptionCount);

                    //贴图缩放和偏移
                    TexTilingAndOffset(flag);

                    //开关无需字段
                    ToggleNoProp(flag, material);

                    //隐藏
                    Hide(flag, ref isSpecial);

                    //开关Pass
                    Pass(flag, props[i], material);

                    ExtraFunction(flag, props[i], material, m_materialProperties, ref isSpecial);
                    
                    EditorGUI.showMixedValue = prev;
                }

                if (!isSpecial)
                {
                    materialEditor.ShaderProperty(props[i], PropName(props[i]));
                }
            }

            if (verticalIndex > 0)
            {
                for (var i = 0; i < verticalIndex; ++i)
                {
                    EditorGUILayout.EndVertical();
                }
            }

            EditorGUI.indentLevel = 0;
            GUI.enabled = true;

            // EditorGUILayout.LabelField("Other", EditorStyles.miniButton);
            materialEditor.EnableInstancingField();
            materialEditor.RenderQueueField();
        }

        #region 功能
        //前进后退
        void Indent(string flag)
        {
            if (flag == "Indent_add")
            {
                EditorGUI.indentLevel++;
            }
            else if (flag == "Indent_sub")
            {
                EditorGUI.indentLevel--;
            }
        }

        //标签
        void Label(string[] flags)
        {
            if (flags.Length > 0)
            {
                string labelTag = flags[0];

                if (labelTag.StartsWith("Label"))
                {
                    Match match = Regex.Match(labelTag, @"\w+\((.+)\)");

                    if (match.Success)
                    {
                        GUILayout.Label(match.Groups[1].Value);
                    }
                }
            }

        }

        //分隔符
        void Separator(string flag)
        {
            if (flag.StartsWith("Separator"))
            {
                Match match = Regex.Match(flag, @"\w+\((.+)\)");//提取括号内的全部
                EditorGUILayout.LabelField(match.Groups[1].Value, EditorStyles.miniButton);
            }
        }

        //框
        void Vertical(string flag, ref int verticalIndex)
        {
            if (flag == "BeginVertical")
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                verticalIndex++;
            }
            else if (flag == "EndVertical" && verticalIndex > 0)
            {
                EditorGUILayout.EndVertical();
                verticalIndex--;
            }
        }

        //折叠组
        void Flod(string flag, MaterialProperty prop, bool isMaterialNotEditable, ref bool isSpecial, ref int InFoldIndex, ref int InDisableIndex)
        {
            if (flag.StartsWith("Flod"))
            {
                Match match = Regex.Match(flag, @"\w+\((.+)\)");//提取括号内的全部

                if (match.Success)
                {
                    isSpecial = true;

                    List<string> strs = new List<string>();
                    GetStrsAndNums(match.Groups[1].Value, strs, null, false);

                    if (strs.Count > 0)
                    {
                        int texOptionCount = int.Parse(strs[0]);
                        bool isFlodOut = prop.floatValue == 1;
                        bool activeField = true;

                        if (strs.Count == 2)
                        {
                            MaterialProperty materialProperty = FindProperty(strs[1], m_materialProperties, false);
                            activeField = materialProperty.floatValue == 1;

                            if (!GUI.enabled && !isMaterialNotEditable)
                            {
                                activeField = false;
                            }

                            bool prev = EditorGUI.showMixedValue;
                            EditorGUI.showMixedValue = materialProperty.hasMixedValue;
                            
                            EditorGUI.BeginChangeCheck();
                            prop.floatValue = DrawHeader(new GUIContent(PropName(prop)), isFlodOut, ref activeField) ? 1 : 0;
                            if (EditorGUI.EndChangeCheck())
                            {
                                m_materialEditor.RegisterPropertyChangeUndo(prop.displayName);
                                materialProperty.floatValue = activeField ? 1 : 0;
                            }
                            
                            EditorGUI.showMixedValue = prev;
                        }
                        else
                        {
                            prop.floatValue = DrawHeader(new GUIContent(PropName(prop)), isFlodOut) ? 1 : 0;
                        }

                        if (!isFlodOut)
                        {
                            InFoldIndex = texOptionCount;
                        }
                        else if (!activeField)
                        {
                            InDisableIndex = texOptionCount;
                        }

                    }
                }
                else
                {
                    Debug.LogError("CustomShaderEditor:Flod:请书写正确的格式 Flod(2)");
                }
            }
        }

        //关键字
        void Keyword(string flag, MaterialProperty prop, Material material)
        {
            if (!flag.StartsWith("KeywordEnum") && flag.StartsWith("Keyword"))
            {
                Match match = Regex.Match(flag, @"\w+\((.+)\)");//提取括号内的全部

                string str = match.Groups[1].Value;
                List<string> strs = new List<string>();
                List<int> nums = new List<int>();

                GetStrsAndNums(str, strs, nums);

                if (strs.Count != 0 && strs.Count == nums.Count)
                {
                    for (int j = 0; j < strs.Count; j++)
                    {
                        SetKeyword(material, strs[j], nums[j] == prop.floatValue);
                    }
                }
                else
                {
                    Debug.LogError("CustomShaderEditor:Keyword:请在括号中写点东西 比如：Keyword(USE_MASK,1,USE_DOUBLE_MASK,2)");
                }
            }
        }

        //下拉框
        void Popup(string flag, MaterialProperty prop, ref bool isSpecial)
        {
            if (flag.StartsWith("Popup"))
            {
                isSpecial = true;

                //获取括号中的内容
                Match match = Regex.Match(flag, @"\w+\((.+)\)");

                string str = match.Groups[1].Value;
                List<string> strs = new List<string>();
                List<int> nums = new List<int>();

                GetStrsAndNums(str, strs, nums);

                if (strs.Count != 0 && strs.Count == nums.Count)
                {
                    int mode = (int)prop.floatValue;

                    if (nums.Contains(mode))
                    {

                        mode = nums.IndexOf(mode);
                    }
                    else
                    {
                        Debug.LogError("CustomShaderEditor:Popup:索引数不匹配");
                    }
                    
                    EditorGUI.BeginChangeCheck();
                    int newMode = EditorGUILayout.Popup(PropName(prop), mode, strs.ToArray());
                    if (EditorGUI.EndChangeCheck())
                    {
                        m_materialEditor.RegisterPropertyChangeUndo(prop.displayName);
                        prop.floatValue = nums[newMode];
                    }
                    
                }
                else
                {
                    Debug.LogError("CustomShaderEditor:Popup:请在括号中写点东西 比如：Popup(AlphaBlend,10,Additive,1)");
                }
            }
        }

        void HideBy(string flag, MaterialProperty prop, ref bool isSpecial, ref bool isCheckedShow)
        {
            //判断过满足显示则跳过这段检测
            if (isCheckedShow)
                return;

            //开关
            if (flag.StartsWith("HideBy"))
            {
                isSpecial = HideFuction(flag,
                    null,
                    () => Debug.LogError("CustomShaderEditor:HideBy:请书写正确的格式 比如：HideBy(_Test02, 1)"),
                    () => Debug.LogError("CustomShaderEditor:HideBy:没有找到"));

                isCheckedShow = !isSpecial;
            }
        }

        //透明通道
        void AlphaChannel(string flag, MaterialProperty prop, ref bool isSpecial)
        {
            if (flag.StartsWith("AlphaChannel"))
            {
                isSpecial = true;
                bool isHide = true;

                HideFuction(flag,
                    () => isHide = false,//满足提交显示
                    () => isHide = false,//没有括号默认显示
                    () => Debug.LogError("CustomShaderEditor:AphlaChannel:没有找到"));


                if (isHide) return;


                int mode = 0;
                string[] names = new string[4] { "R", "G", "B", "A" };

                MaterialProperty alphaChannelProperty = prop;
                if (alphaChannelProperty.vectorValue.x == 1) mode = 0;
                else if (alphaChannelProperty.vectorValue.y == 1) mode = 1;
                else if (alphaChannelProperty.vectorValue.z == 1) mode = 2;
                else if (alphaChannelProperty.vectorValue.w == 1) mode = 3;

                //检测变化
                EditorGUI.BeginChangeCheck();
                mode = EditorGUILayout.Popup(PropName(prop), mode, names);
                if (EditorGUI.EndChangeCheck())
                {
                    m_materialEditor.RegisterPropertyChangeUndo(prop.displayName);

                    switch (mode)
                    {
                        case 0:
                            alphaChannelProperty.vectorValue = new Vector4(1, 0, 0, 0);
                            break;
                        case 1:
                            alphaChannelProperty.vectorValue = new Vector4(0, 1, 0, 0);
                            break;
                        case 2:
                            alphaChannelProperty.vectorValue = new Vector4(0, 0, 1, 0);
                            break;
                        case 3:
                            alphaChannelProperty.vectorValue = new Vector4(0, 0, 0, 1);
                            break;
                    }
                }
            }
        }

        //隐藏
        void Hide(string flag, ref bool isSpecial)
        {
            if (flag == "Hide")
            {
                isSpecial = true;
            }
        }

        //
        void MinMaxSlider(string flag, MaterialProperty prop, ref bool isSpecial, MaterialEditor materialEditor)
        {
            if (isSpecial) return;

            if (flag.StartsWith("MinMaxSlider"))
            {
                Match match = Regex.Match(flag, @"\w+\((.+)\)");//提取括号内的全部

                string str = match.Groups[1].Value;
                List<string> strs = new List<string>();

                GetStrsAndNums(str, strs, null, false);

                if (strs == null || strs.Count != 2)
                {
                    Debug.LogError("CustomShaderEditor:MinMaxSlider:请书写正确的格式 MinMaxSlider(0, 1)");

                    return;
                }

                EditorGUIUtility.labelWidth = 120;

                isSpecial = true;

                float min = int.Parse(strs[0]);
                float max = int.Parse(strs[1]);

                Vector4 vector = prop.vectorValue;

                EditorGUI.BeginChangeCheck();
                EditorGUILayout.MinMaxSlider(new GUIContent(PropName(prop)), ref vector.x, ref vector.y, min, max);
                if (EditorGUI.EndChangeCheck())
                {
                    prop.vectorValue = vector;
                }

                materialEditor.SetDefaultGUIWidths();
            }
        }

        //贴图简单显示
        void Tex(string flag, MaterialProperty prop, ref bool isSpecial, ref int texOptionCounts)
        {
            if (isSpecial || flag.StartsWith("Tex_ST"))
                return;

            if (flag.StartsWith("Tex"))
            {
                isSpecial = true;

                if (flag == "Tex")
                    m_materialEditor.TexturePropertySingleLine(new GUIContent(PropName(prop)), prop);
                else
                {
                    Match match = Regex.Match(flag, @"\w+\s*\(\s*([0-9])\s*\)");

                    if (match.Success)
                    {
                        isSpecial = true;
                        texOptionCounts = int.Parse(match.Groups[1].Value);
                        texOptions = new List<MaterialProperty>();
                        texOptions.Add(prop);
                    }
                    else
                    {
                        Debug.LogError("CustomShaderEditor:Tex:请书写正确的格式 Tex(2)");
                    }
                }
            }
        }

        //贴图缩放和偏移
        void TexTilingAndOffset(string flag)
        {
            if (flag.StartsWith("Tex_ST"))
            {
                Match match = Regex.Match(flag, @"\w+\((.+)\)");//提取括号内的全部
                string str = match.Groups[1].Value;
                MaterialProperty materialProperty = FindProperty(str, m_materialProperties, false);
                m_materialEditor.TextureScaleOffsetProperty(materialProperty);
            }

        }

        //开关Pass
        void Pass(string flag, MaterialProperty prop, Material material)
        {
            if (flag.StartsWith("Pass"))
            {
                Match match = Regex.Match(flag, @"\w+\((.+)\)");//提取括号内的全部
                material.SetShaderPassEnabled(match.Groups[1].Value, prop.floatValue == 1);
            }
        }

        //变体开关 无需字段 无法写中文(恼)
        void ToggleNoProp(string flag, Material material)
        {
            if (flag.StartsWith("ToggleNoProp"))
            {
                Match match = Regex.Match(flag, @"\w+\((.+)\)");//提取括号内的全部

                List<string> strs = new List<string>();
                GetStrsAndNums(match.Groups[1].Value, strs, null, false);

                if (strs.Count == 2)
                {
                    EditorGUI.BeginChangeCheck();
                    bool isTure = EditorGUILayout.Toggle(strs[0], material.IsKeywordEnabled(strs[1]));
                    if (EditorGUI.EndChangeCheck())
                    {
                        SetKeyword(material, strs[1], isTure);
                    }
                }
            }
        }

        bool HideFuction(string flag, Action SuccessBack, Action errorBack = null, Action failBack = null)
        {
            Match match = Regex.Match(flag, @"\w+\((.+)\)");//提取括号内的全部

            string str = match.Groups[1].Value;
            List<string> strs = new List<string>();
            List<int> nums = new List<int>();

            GetStrsAndNums(str, strs, nums);

            if (strs.Count != 0 && strs.Count == nums.Count)
            {
                for (var i = 0; i < strs.Count; ++i)
                {
                    MaterialProperty materialProperty = FindProperty(strs[i], m_materialProperties, false);
                    if (materialProperty == null)
                    {
                        failBack?.Invoke();
                        return true;
                    }

                    if (materialProperty.floatValue < nums[i])
                    {
                        return true;
                    }
                }

                SuccessBack?.Invoke();

                return false;
            }
            else
            {
                errorBack?.Invoke();
            }

            return true;
        }
        
        public virtual void ExtraFunction(string flag, MaterialProperty prop, Material material, MaterialProperty[] materialProperties, ref bool isSpecial)
        {
            
        }
        
        #endregion

        #region 通用方法
        //按','提取字符
        void GetStrsAndNums(string str, List<string> strs, List<int> nums, bool isIncludeNum = true)
        {
            string temp = null;

            for (int j = 0; j < str.Length; j++)
            {
                //跳过空格
                if (str[j] != ',' && str[j] != ' ')
                {
                    temp += str[j];
                }
                else if (str[j] == ',')
                {
                    if (!isIncludeNum || strs.Count <= nums.Count)
                    {
                        strs.Add(temp);
                    }
                    else
                    {
                        if (int.TryParse(temp, out int num))
                        {
                            nums.Add(num);
                        }
                    }

                    temp = null;
                    continue;
                }
            }

            //防止漏掉最后一个字符
            if (temp != null)
            {
                if (!isIncludeNum || strs.Count <= nums.Count)
                {
                    strs.Add(temp);
                }
                else
                {
                    if (int.TryParse(temp, out int num))
                    {
                        nums.Add(num);
                    }
                }
            }
        }

        string PropName(MaterialProperty materialProperty)
        {
            return isShowDisplayName ? materialProperty.displayName : materialProperty.name;
        }

        protected void SetKeyword(Material m, string keyword, bool state)
        {
            if (state)
                m.EnableKeyword(keyword);
            else
                m.DisableKeyword(keyword);
        }

        #endregion


        
        internal static bool DrawHeader(GUIContent title, bool state)
        {
            var backgroundRect = GUILayoutUtility.GetRect(1f, 17f);

            var labelRect = backgroundRect;
            labelRect.xMin += 16f;
            labelRect.xMax -= 20f;

            var foldoutRect = backgroundRect;
            foldoutRect.y += 1f;
            foldoutRect.width = 13f;
            foldoutRect.height = 13f;

            // backgroundRect.xMin = 18f;
            // backgroundRect.width += 4f;

            EditorGUI.DrawRect(backgroundRect, headerBackground);

            EditorGUI.LabelField(labelRect, title, EditorStyles.boldLabel);

            state = GUI.Toggle(foldoutRect, state, GUIContent.none, EditorStyles.foldout);

            var e = Event.current;
            if (EventType.MouseDown == e.type && backgroundRect.Contains(e.mousePosition) && 0 == e.button)
            {
                state = !state;
                e.Use();
            }

            return state;
        }

        internal static bool DrawHeader(GUIContent title, bool state, ref bool activeField)
        {
            var backgroundRect = GUILayoutUtility.GetRect(1f, 17f);

            var labelRect = backgroundRect;
            labelRect.xMin += 32f;
            labelRect.xMax -= 20f;

            var foldoutRect = backgroundRect;
            foldoutRect.y += 1f;
            foldoutRect.width = 13f;
            foldoutRect.height = 13f;

            var toggleRect = backgroundRect;
            toggleRect.x += 16f;
            toggleRect.width = 13f;
            toggleRect.height = 13f;

            // backgroundRect.xMin = 18f;
            // backgroundRect.width += 4f;

            EditorGUI.DrawRect(backgroundRect, headerBackground);

            state = GUI.Toggle(foldoutRect, state, GUIContent.none, EditorStyles.foldout);

            activeField = GUI.Toggle(toggleRect, activeField, GUIContent.none, EditorStyles.toggle);
            using (new EditorGUI.DisabledScope(!activeField))

                EditorGUI.LabelField(labelRect, title, EditorStyles.boldLabel);

            var e = Event.current;
            if (EventType.MouseDown == e.type && backgroundRect.Contains(e.mousePosition) && 0 == e.button)
            {
                state = !state;
                e.Use();
            }

            return state;
        }

    }

}


