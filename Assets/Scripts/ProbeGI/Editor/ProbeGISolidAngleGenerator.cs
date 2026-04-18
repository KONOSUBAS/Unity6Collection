using System;
using System.IO;
using UnityEngine;
using UnityEditor;

namespace ProbeGI.Editor
{
    /// <summary>
    /// Editor utility to generate pre-computed solid angle weights for the 16x16 octahedral map.
    ///
    /// Algorithm: For each texel, map the 4 corner UVs to unit sphere directions via octahedral
    /// decoding, split the resulting spherical quad into 2 spherical triangles, and compute
    /// each triangle's exact solid angle using the Van Oosterom-Strackee tetrahedron formula.
    ///
    /// Reference: en.wikipedia.org/wiki/Solid_angle (solid angle of a tetrahedron)
    /// </summary>
    public static class ProbeGISolidAngleGenerator
    {
        const string DefaultDir = "Assets/Scripts/ProbeGI";

        [MenuItem("ProbeGI/Generate Solid Angle Weights (8 + 16)")]
        static void GenerateBoth()
        {
            string folder = EditorUtility.OpenFolderPanel(
                "Select folder for solid_angle_weights_8.bytes / _16.bytes",
                DefaultDir, "");

            if (string.IsNullOrEmpty(folder))
                return;

            GenerateOne(folder, ProbeGIConstants.GlobalOctRes, "solid_angle_weights_8.bytes");
            GenerateOne(folder, ProbeGIConstants.LocalOctRes,  "solid_angle_weights_16.bytes");

            AssetDatabase.Refresh();
        }

        static void GenerateOne(string folder, int octRes, string fileName)
        {
            int totalTexels = octRes * octRes;
            float[] weights = ComputeWeights(octRes);

            byte[] data = new byte[totalTexels * sizeof(float)];
            Buffer.BlockCopy(weights, 0, data, 0, data.Length);

            string fullPath = System.IO.Path.Combine(folder, fileName).Replace('\\', '/');
            File.WriteAllBytes(fullPath, data);

            string assetPath = fullPath;
            if (fullPath.StartsWith(Application.dataPath))
                assetPath = "Assets" + fullPath.Substring(Application.dataPath.Length);

            AssetDatabase.ImportAsset(assetPath);

            double sum = 0;
            for (int i = 0; i < totalTexels; i++) sum += weights[i];
            Debug.Log($"ProbeGI: {fileName} → {assetPath} " +
                      $"({octRes}×{octRes}={totalTexels} floats, {data.Length} bytes, " +
                      $"weight sum = {sum:F6}, expected = {4.0 * Math.PI:F6})");
        }

        /// <summary>
        /// Compute solid angle weights for an octRes x octRes octahedral map.
        /// Each texel's weight = sum of solid angles of two spherical triangles
        /// formed by its four corner directions.
        /// </summary>
        public static float[] ComputeWeights(int octRes)
        {
            int totalTexels = octRes * octRes;
            float[] weights = new float[totalTexels];
            float invRes = 1f / octRes;

            for (int y = 0; y < octRes; y++)
            for (int x = 0; x < octRes; x++)
            {
                // 4 corner directions of this texel
                Vector3 n00 = NormalFromUV((float)x * invRes, (float)y * invRes);
                Vector3 n10 = NormalFromUV((float)(x + 1) * invRes, (float)y * invRes);
                Vector3 n01 = NormalFromUV((float)x * invRes, (float)(y + 1) * invRes);
                Vector3 n11 = NormalFromUV((float)(x + 1) * invRes, (float)(y + 1) * invRes);

                // Split quad into 2 triangles and sum their solid angles
                double w = SphericalTriangleSolidAngle(n00, n10, n01)
                         + SphericalTriangleSolidAngle(n11, n01, n10);

                weights[y * octRes + x] = (float)w;
            }

            return weights;
        }

        /// <summary>
        /// Solid angle of a tetrahedron defined by three unit vectors (Van Oosterom-Strackee).
        /// Ω = 2 * atan2(|a · (b × c)|, 1 + a·b + a·c + b·c)
        /// </summary>
        static double SphericalTriangleSolidAngle(Vector3 a, Vector3 b, Vector3 c)
        {
            double num = Math.Abs(Vector3.Dot(a, Vector3.Cross(b, c)));
            double denom = 1.0 + Vector3.Dot(a, b) + Vector3.Dot(a, c) + Vector3.Dot(b, c);

            double g = num / denom;
            // atan returns [-pi/2, pi/2]; if denom < 0, we are in the > pi/2 regime
            double angle = Math.Atan(g);
            if (denom < 0)
                angle += Math.PI;

            return angle * 2.0;
        }

        /// <summary>
        /// Octahedral UV [0,1]^2 → unit sphere direction.
        /// Matches UnpackNormalOctQuadEncode in SRP Core Packing.hlsl.
        /// </summary>
        static Vector3 NormalFromUV(float u, float v)
        {
            // Map [0,1] → [-1,1]
            float su = u * 2f - 1f;
            float sv = v * 2f - 1f;

            float absU = Mathf.Abs(su);
            float absV = Mathf.Abs(sv);
            float z = 1f - absU - absV;

            float x, y;
            if (z >= 0)
            {
                x = su;
                y = sv;
            }
            else
            {
                x = (1f - absV) * Mathf.Sign(su);
                y = (1f - absU) * Mathf.Sign(sv);
            }

            return new Vector3(x, y, z).normalized;
        }
    }
}
