using UnityEditor;
using UnityEngine;

namespace GPUScreenSpaceParticles
{
    [CustomEditor(typeof(PrecipitationManager))]
    public class PrecipitationManagerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();

            if (GUILayout.Button("Rebuild Precipitation Mesh"))
            {
                (target as PrecipitationManager)?.RebuildPrecipitationMesh();
                EditorUtility.SetDirty(target);
            }
        }
    }
}