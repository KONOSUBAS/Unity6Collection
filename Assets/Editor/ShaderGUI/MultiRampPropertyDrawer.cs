#if USE_LWGUI
using UnityEditor;
using UnityEngine;

namespace Yongshi.Rendering.M03
{
    [CustomPropertyDrawer(typeof(MultiRampAttribute), true)]
    public class MultiRampPropertyDrawer : PropertyDrawer
    {
        protected string _defaultFileName;
        protected int _defaultWidth = 256;
        protected int _defaultHeight = 4;
        protected int _defaultRampCount;
        protected int rampCount = 1;

        private static readonly GUIContent _iconMixImage = EditorGUIUtility.IconContent("darkviewbackground");

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return 2 * EditorGUIUtility.singleLineHeight +
                   EditorGUIUtility.singleLineHeight * Mathf.Max(0, rampCount + (_defaultRampCount >= 999 ? 0 : -1));
        }

        // TODO: undo
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            MultiRampAttribute multiRampAttribute = (MultiRampAttribute)attribute;
            _defaultRampCount = (int)multiRampAttribute.count;

            // When switch ramp map
            MultiRampHelper.SwitchRampMapEvent OnSwitchRampMapEvent = newRampMap =>
            {
                property.objectReferenceValue = newRampMap;
            };

            // Ramp buttons Rect
            var labelWidth = EditorGUIUtility.labelWidth;
            var indentLevel = EditorGUI.indentLevel;

            EditorGUIUtility.labelWidth = 0;
            EditorGUI.indentLevel = 0;

            var rampFieldRect = MaterialEditor.GetRectAfterLabelWidth(position);
            var referenceValue = property.objectReferenceValue as Texture2D;
            var width = referenceValue ? referenceValue.width : _defaultWidth;
            var height = referenceValue ? referenceValue.height / _defaultRampCount : _defaultHeight;

            rampFieldRect.y += 20;
            // Texture object field, handle switch texture event
            MultiRampHelper.RampEditor(rampFieldRect, referenceValue, _defaultFileName, width, height,
                _defaultRampCount, out rampCount,
                (ramp =>
                {
                    property.serializedObject.Update();
                    property.objectReferenceValue = ramp;
                    property.serializedObject.ApplyModifiedProperties();
                })
            );

            EditorGUIUtility.labelWidth = labelWidth;
            EditorGUI.indentLevel = indentLevel;

            // Manual replace ramp map
            EditorGUI.showMixedValue = property.serializedObject.targetObjects.Length > 1;
            Rect texRect = position;
            texRect.height = EditorGUIUtility.singleLineHeight;
            {
                // var selectButtonRect = new Rect(texRect.x + texRect.width - 20, texRect.y - 1, 20, 20);
                // MultiRampSelectorWindow.RampSelector(selectButtonRect, OnSwitchRampMapEvent, _defaultRampCount);
                // EditorGUI.DrawRect(selectButtonRect, Color.cyan);
            }

            // Manual replace ramp map
            EditorGUI.BeginChangeCheck();
            var newManualSelectedTexture = (Texture2D)EditorGUI.ObjectField(texRect, label,
                property.objectReferenceValue, typeof(Texture2D), false);
            if (EditorGUI.EndChangeCheck())
            {
                property.objectReferenceValue = newManualSelectedTexture;
            }

            EditorGUI.showMixedValue = false;
        }
    }
}
#endif