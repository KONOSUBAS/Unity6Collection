using UnityEngine;
using UnityEditor;

namespace ProbeGI.Editor
{
    [CustomEditor(typeof(ProbeGIOBBVolume))]
    public class ProbeGIOBBVolumeEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var volume = (ProbeGIOBBVolume)target;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);

            EditorGUILayout.HelpBox(
                $"Base Node: {volume.BaseNodeSize}m → Min Node: {volume.MinNodeSize}m\n" +
                $"Max Subdivision Levels: {volume.MaxSubdivisionLevels}\n" +
                $"Inflation: {volume.GeometryInflation}m",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Generate Preview", GUILayout.Height(28)))
            {
                volume.GeneratePreview();
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("Clear Preview", GUILayout.Height(28)))
            {
                volume.ClearPreview();
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();
        }
    }
}
