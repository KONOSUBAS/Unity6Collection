using UnityEngine;
using UnityEditor;
using SVTXPainter;

namespace SVTXPainterEditor
{
    [CustomEditor(typeof(SVTXObject))]
    public class SVTXObjectEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            SVTXObject obj = (SVTXObject)target;

            this.DrawDefaultInspector();

            if (GUILayout.Button("Launch Mesh Painter", GUILayout.Height(30)))
                SVTXPainterWindow.LaunchMeshPainter();

            if (GUILayout.Button("还原顶点色", GUILayout.Height(26)))
            {
                if (EditorUtility.DisplayDialog("确认还原", "清除 paintMeshAsset 上的顶点色数据？", "确定", "取消"))
                {
                    obj.RevertVertexColors();
                    EditorUtility.SetDirty(obj);
                }
            }
            if (GUILayout.Button("删除附加 Stream Asset", GUILayout.Height(26)))
            {
                if (EditorUtility.DisplayDialog("确认删除",
                    "将清除 MeshRenderer 的 additionalVertexStreams 引用，并删除独立 Stream Mesh 资产文件。", "确定", "取消"))
                {
                    DeleteStreamMeshAsset(obj);
                }
            }
        }

        private static void DeleteStreamMeshAsset(SVTXObject obj)
        {
            var mr = obj.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.additionalVertexStreams = null;
                EditorUtility.SetDirty(mr);
                if (PrefabUtility.IsPartOfPrefabInstance(mr.gameObject))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
            }

            if (obj.paintStreamMesh != null)
            {
                var path = AssetDatabase.GetAssetPath(obj.paintStreamMesh);
                if (!string.IsNullOrEmpty(path))
                    AssetDatabase.DeleteAsset(path);
            }

            obj.paintStreamMesh = null;
            EditorUtility.SetDirty(obj);
        }
    }
}
