using UnityEngine;

namespace ProbeGI
{
    /// <summary>
    /// Marks a MeshRenderer as an Interior Volume for ProbeGI baking.
    /// Artists create a simple closed mesh that fits inside a building/room.
    /// During baking, the system renders this volume with stencil operations
    /// against the scene depth to determine which probe texels are indoors.
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    [AddComponentMenu("Rendering/ProbeGI Interior Volume")]
    public class ProbeGIInteriorVolume : MonoBehaviour
    {
        public Mesh VolumeMesh
        {
            get
            {
                var mf = GetComponent<MeshFilter>();
                return mf != null ? mf.sharedMesh : null;
            }
        }

        public Matrix4x4 VolumeTransform => transform.localToWorldMatrix;

        void OnDrawGizmosSelected()
        {
            var mesh = VolumeMesh;
            if (mesh == null) return;

            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.15f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawMesh(mesh);

            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.5f);
            Gizmos.DrawWireMesh(mesh);
        }
    }
}
