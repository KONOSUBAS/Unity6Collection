using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Scarecrow
{
    public class TwoSlider : MaterialPropertyDrawer
    {
        //该控件会在以下选项中显示
        private string[] _showList = new string[0];

        //是否总是显示
        private bool _isAlwaysShow = true;

        public TwoSlider()
        {
            _isAlwaysShow = true;
        }
        public TwoSlider(params string[] showList)
        {
            _showList = showList;
            _isAlwaysShow = showList == null || showList.Length == 0;
        }

        public override void OnGUI(Rect position, MaterialProperty prop, string label, MaterialEditor editor)
        {
            if (prop.propertyType != ShaderPropertyType.Vector)
            {
                GUILayout.Label(prop.displayName + " :   Property must be of type vector");
                return;
            }

            EditorGUI.BeginChangeCheck();
            EditorGUI.showMixedValue = prop.hasMixedValue;

            EditorGUIUtility.labelWidth = 120;

            Vector4 value = prop.vectorValue;
            //修正范围
            if (value.z == value.w)
                value += new Vector4(0, 0, 0, 0.1f);
            if (value.z > value.w)
            {
                float tem = value.z;
                value.z = value.w;
                value.w = value.z;
            }
            if (value.x > value.y)
            {
                float tem = value.x;
                value.x = value.y;
                value.y = value.x;
            }
            value.x = Mathf.Max(value.x, value.z);
            value.y = Mathf.Min(value.y, value.w);


            //滑动条
            Rect rangeRect = new Rect(position)
            {
                width = position.width - 90
            };

            //绘制最小属性
            Rect minRect = new Rect(position)
            {
                x = position.xMax - 85f,
                width = 40,
            };
            //绘制最大属性
            Rect maxRect = new Rect(position)
            {
                x = position.xMax - 40f,
                width = 40,
            };

            EditorGUI.MinMaxSlider(rangeRect, label, ref value.x, ref value.y, value.z, value.w);
            //绘制后面字符框，还原缩进等级
            int indentLevel = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            
            //保留三位小数
            value.x = Mathf.Round(value.x * 1000f) / 1000f;
            value.y = Mathf.Round(value.y * 1000f) / 1000f;
            
            value.x = EditorGUI.FloatField(minRect, value.x);
            value.y = EditorGUI.FloatField(maxRect,value.y);
            EditorGUI.indentLevel = indentLevel;

            EditorGUI.showMixedValue = false;
            if (EditorGUI.EndChangeCheck())
            {
                prop.vectorValue = value;
            }
        }
    }
}