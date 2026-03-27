using UnityEngine;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace SVTXPainter
{
    public enum PaintType
    {
        All = 0,
        R,
        G,
        B,
        A,
        AddenB,
    }
    
    public class KDTree
    {
        private class Node
        {
            public Vector3 point;
            public int index;
            public Node left, right;
        }

        private Node root;

        public KDTree(Vector3[] points)
        {
            List<int> indices = new List<int>();
            for (int i = 0; i < points.Length; i++)
                indices.Add(i);

            root = Build(points, indices, 0);
        }

        private Node Build(Vector3[] points, List<int> indices, int depth)
        {
            if (indices.Count == 0)
                return null;

            int axis = depth % 3;
            indices.Sort((a, b) =>
            {
                if (axis == 0) return points[a].x.CompareTo(points[b].x);
                if (axis == 1) return points[a].y.CompareTo(points[b].y);
                return points[a].z.CompareTo(points[b].z);
            });

            int mid = indices.Count / 2;
            Node node = new Node
            {
                point = points[indices[mid]],
                index = indices[mid]
            };

            node.left = Build(points, indices.GetRange(0, mid), depth + 1);
            node.right = Build(points, indices.GetRange(mid + 1, indices.Count - mid - 1), depth + 1);

            return node;
        }

        private (int, float) FindNearest(Node node, Vector3 target, int depth, int bestIndex, float bestDist)
        {
            if (node == null) return (bestIndex, bestDist);

            float dist = (target - node.point).sqrMagnitude;
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIndex = node.index;
            }

            int axis = depth % 3;
            float diff = axis == 0 ? target.x - node.point.x : (axis == 1 ? target.y - node.point.y : target.z - node.point.z);

            Node first = diff < 0 ? node.left : node.right;
            Node second = diff < 0 ? node.right : node.left;

            (bestIndex, bestDist) = FindNearest(first, target, depth + 1, bestIndex, bestDist);

            if (diff * diff < bestDist)
            {
                (bestIndex, bestDist) = FindNearest(second, target, depth + 1, bestIndex, bestDist);
            }

            return (bestIndex, bestDist);
        }

        public int FindNearest(Vector3 target)
        {
            return FindNearest(root, target, 0, root.index, float.MaxValue).Item1;
        }
    }

    public static class SVTXPainterUtils
    {
        public static Mesh GetMesh(GameObject aGO)
        {
            Mesh curMesh = null;
            if (aGO)
            {
                MeshFilter curFilter = aGO.GetComponent<MeshFilter>();
                SkinnedMeshRenderer curSkinnned = aGO.GetComponent<SkinnedMeshRenderer>();

                if (curFilter && !curSkinnned)
                {
                    curMesh = curFilter.sharedMesh;
                    curMesh.subMeshCount = curFilter.sharedMesh.subMeshCount;
                    for (int i = 0; i < curFilter.sharedMesh.subMeshCount; i++)
                    {
                        curMesh.SetTriangles(curFilter.sharedMesh.GetTriangles(i), i);
                    }
                }
                if (!curFilter && curSkinnned)
                {
                    curMesh = curSkinnned.sharedMesh;
                    curMesh.subMeshCount = curSkinnned.sharedMesh.subMeshCount;
                    for (int i = 0; i < curSkinnned.sharedMesh.subMeshCount; i++)
                    {
                        curMesh.SetTriangles(curSkinnned.sharedMesh.GetTriangles(i), i);
                    }
                }
            }
            return curMesh;
        }

        //Falloff 
        public static float LinearFalloff(float distance, float brushRadius)
        {
            return Mathf.Clamp01(1 - distance / brushRadius);
        }

        // Lerp
        public static Color VTXColorLerp(Color colorA, Color colorB, float value)
        {
            if (value > 1f)
            {
                return colorB;
            }
            if (value < 0f)
            {
                return colorA;
            }
            return new Color(colorA.r + (colorB.r - colorA.r) * value,
                colorA.g + (colorB.g - colorA.g) * value,
                colorA.b + (colorB.b - colorA.b) * value,
                colorA.a + (colorB.a - colorA.a) * value);
        }

        static Vector4 VectorClamp(Vector4 value)
        {
            return new Vector4(Mathf.Clamp01(value.x),
                Mathf.Clamp01(value.y),
                Mathf.Clamp01(value.z),
                Mathf.Clamp01(value.w));
        }
        public static Color VTXColorRGBLerp(Color colorA, Color colorB, float value)
        {
            if (value > 1f)
            {
                return colorB;
            }
            if (value < 0f)
            {
                return colorA;
            }
            
            var colorA_a = Mathf.Clamp01(1 - (colorA.r + colorA.g + colorA.b)) ;
            var colorB_a = Mathf.Clamp01(1 - (colorB.r + colorB.g + colorB.b));
            var srcColA = new Vector4(colorA.r, colorA.g, colorA.b, colorA_a);
            var srcColB = new Vector4(colorB.r, colorB.g, colorB.b, colorB_a);
                
            var oldAlpha = Vector4.Dot(srcColA , srcColB);
            var brushCol = srcColB.normalized;
            var currentAlpha = (brushCol.x + brushCol.y + brushCol.z + brushCol.w) * value;
            var newTargetAlpha = Mathf.Max(oldAlpha, currentAlpha);
            var otherAlpha = 1 - oldAlpha;
            if (otherAlpha > 0.001f)
            {
                var nonTargetRenormalizeScale = Mathf.Clamp01((1.0f - newTargetAlpha) / otherAlpha);
                Vector4 othersNormalized = VectorClamp(Vector4.one - srcColB) ;
                othersNormalized = Vector4.Scale(othersNormalized, srcColA) * nonTargetRenormalizeScale;
                var ouputAlpha = othersNormalized + newTargetAlpha * srcColB;
                return new Color(ouputAlpha.x, ouputAlpha.y , ouputAlpha.z , colorA.a);
            }
            srcColB = srcColB.normalized;
            return new Color(srcColB.x,
                srcColB.y,
                srcColB.z,
                colorA.a );
        }
        public static Color VTXColorAlphaLerp(Color colorA, Color colorB, float value)
        {
            if (value > 1f)
            {
                return colorB;
            }
            if (value < 0f)
            {
                return colorA;
            }
            return new Color(colorA.r,
                colorA.g,
                colorA.b,
                colorA.a + (colorB.a - colorA.a) * value);
        }
        
        public static float VTXSingleChannelLerp(float valueA, float intensity, float value)
        {
            if (value > 1f)
            {
                return intensity;
            }
            if (value < 0f)
            {
                return valueA;
            }
            return valueA + (intensity - valueA) * value;
        }
        
        public static Color VTXOneChannelLerp(Color colorA, float intensity, float value, PaintType channel)
        {
            switch (channel)
            {
                case PaintType.R:
                    if (value > 1f)
                    {
                        return new Color(intensity, colorA.g, colorA.b, colorA.a);
                    }
                    if (value < 0f)
                    {
                        return colorA;
                    }
                    return new Color(colorA.r + (intensity - colorA.r) * value, 
                        colorA.g,
                        colorA.b,
                        colorA.a);
                case PaintType.G:
                    if (value > 1f)
                    {
                        return new Color(colorA.r, intensity, colorA.b, colorA.a);
                    }
                    if (value < 0f)
                    {
                        return colorA;
                    }
                    return new Color(colorA.r,
                        colorA.g +  value,
                        colorA.b,
                        colorA.a);
                case PaintType.B:
                    if (value > 1f)
                    {
                        return new Color(colorA.r, colorA.g, intensity, colorA.a);
                    }
                    if (value < 0f)
                    {
                        return colorA;
                    }
                    return new Color(colorA.r,
                        colorA.g,
                        colorA.b + (intensity - colorA.b) * value,
                        colorA.a);
                case PaintType.A:
                    if (value > 1f)
                    {
                        return new Color(colorA.r, colorA.g, colorA.b, intensity);
                    }
                    if (value < 0f)
                    {
                        return colorA;
                    }
                    return new Color(colorA.r,
                        colorA.g,
                        colorA.b,
                        colorA.a + (intensity - colorA.a) * value);
            }

            //error
            return Color.cyan;
        }
        
        public static string SanitizeForFileName(string name)
        {
            var reg = new Regex("[\\/:\\*\\?<>\\|\\\"]");
            return reg.Replace(name, "_");
        }
        
        /// <summary>将源 Mesh 的顶点色通过最近顶点匹配映射到目标 Mesh 顶点数（不写回任何 Mesh）。用于 Additional Vertex Stream。</summary>
        /// <param name="sourceMesh">源 Mesh，用于顶点位置构建 KD-Tree</param>
        /// <param name="targetMesh">目标 LOD Mesh</param>
        /// <param name="colorSourceMesh">可选，顶点色来源。若为 null 则使用 sourceMesh；若 sourceMesh 无顶点色则用白色填充</param>
        public static Color[] RemapVertexColorsByNearestPosition(Mesh sourceMesh, Mesh targetMesh, Mesh colorSourceMesh = null)
        {
            if (sourceMesh == null || targetMesh == null) return null;

            Mesh colorSrc = colorSourceMesh != null && colorSourceMesh.vertexCount == sourceMesh.vertexCount ? colorSourceMesh : sourceMesh;
            Vector3[] srcVerts = sourceMesh.vertices;
            Color[] srcColors = colorSrc.colors;
            Color32[] srcColors32 = colorSrc.colors32;

            if (srcColors == null || srcColors.Length == 0)
            {
                if (srcColors32 != null && srcColors32.Length == srcVerts.Length)
                {
                    srcColors = new Color[srcColors32.Length];
                    for (int i = 0; i < srcColors32.Length; i++)
                        srcColors[i] = srcColors32[i];
                }
                else
                {
                    srcColors = new Color[srcVerts.Length];
                    for (int i = 0; i < srcVerts.Length; i++)
                        srcColors[i] = Color.white;
                }
            }

            Vector3[] dstVerts = targetMesh.vertices;
            KDTree tree = new KDTree(srcVerts);
            Color[] dstColors = new Color[dstVerts.Length];

            for (int i = 0; i < dstVerts.Length; i++)
            {
                int nearest = tree.FindNearest(dstVerts[i]);
                dstColors[i] = srcColors[nearest];
            }

            return dstColors;
        }

        /// <summary>将源 Mesh 的顶点色通过最近顶点匹配传递到目标 Mesh。当源无顶点色时使用白色填充，避免报错。</summary>
        /// <param name="sourceMesh">源 Mesh，用于顶点位置构建 KD-Tree</param>
        /// <param name="targetMesh">目标 LOD Mesh，将写入顶点色</param>
        /// <param name="colorSourceMesh">可选，顶点色来源。若为 null 则使用 sourceMesh；若 sourceMesh 无顶点色则用白色填充</param>
        public static void TransferColors(Mesh sourceMesh, Mesh targetMesh, Mesh colorSourceMesh = null)
        {
            Color[] dstColors = RemapVertexColorsByNearestPosition(sourceMesh, targetMesh, colorSourceMesh);
            if (dstColors != null)
                targetMesh.colors = dstColors;
        }
    }
}