using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GeoSandbox
{
    /// <summary>CPU rectangle clipping because Spatial does not execute the Cesium clipping shader.</summary>
    public static class GeoSandboxMeshClipper
    {
        public struct Vertex
        {
            public Vector3 position;
            public Vector2 uv;
            public static Vertex Lerp(Vertex a, Vertex b, float t) => new Vertex
            { position = Vector3.LerpUnclamped(a.position, b.position, t), uv = Vector2.LerpUnclamped(a.uv, b.uv, t) };
        }

        public static void ClipPolygon(List<Vertex> polygon, List<Vertex> scratch, float halfWidth)
        {
            for (int plane = 0; plane < 4 && polygon.Count > 0; plane++)
            {
                scratch.Clear();
                var previous = polygon[polygon.Count - 1];
                float previousDistance = Distance(previous.position, plane, halfWidth);
                foreach (var current in polygon)
                {
                    float distance = Distance(current.position, plane, halfWidth);
                    if ((distance >= 0) != (previousDistance >= 0))
                        scratch.Add(Vertex.Lerp(previous, current, previousDistance / (previousDistance - distance)));
                    if (distance >= 0) scratch.Add(current);
                    previous = current; previousDistance = distance;
                }
                polygon.Clear();
                polygon.AddRange(scratch);
            }
        }

        static float Distance(Vector3 position, int plane, float h)
        {
            switch (plane)
            {
                case 0: return h - position.x;
                case 1: return h + position.x;
                case 2: return h - position.z;
                default: return h + position.z;
            }
        }

        public static IEnumerator Build(Mesh source, Matrix4x4 toSandbox, float halfWidth,
            Material sourceMaterial, Mesh output)
        {
            // Cesium creates one renderer/material per glTF primitive.
            var positions = source.vertices;
            var uvs = new List<Vector2>();
            int channel = sourceMaterial != null && sourceMaterial.HasProperty("_baseColorTextureCoordinateIndex")
                ? Mathf.RoundToInt(sourceMaterial.GetFloat("_baseColorTextureCoordinateIndex")) : 0;
            source.GetUVs(Mathf.Clamp(channel, 0, 7), uvs);
            Vector4 st = sourceMaterial != null && sourceMaterial.HasProperty("_baseColorTexture_ST")
                ? sourceMaterial.GetVector("_baseColorTexture_ST") : new Vector4(1, 1, 0, 0);
            Vector4 rotation = sourceMaterial != null && sourceMaterial.HasProperty("_baseColorTextureRotation")
                ? sourceMaterial.GetVector("_baseColorTextureRotation") : new Vector4(0, 1, 0, 0);
            var outputPositions = new List<Vector3>();
            var outputUvs = new List<Vector2>();
            var indices = new List<int>();
            var polygon = new List<Vertex>(8);
            var scratch = new List<Vertex>(8);
            // Baking a reflection into vertex positions also reverses face orientation.
            bool mirrored = toSandbox.determinant < 0;
            float frameStart = Time.realtimeSinceStartup;
            for (int submesh = 0; submesh < source.subMeshCount; submesh++)
            {
                if (source.GetTopology(submesh) != MeshTopology.Triangles) continue;
                var triangles = source.GetTriangles(submesh);
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    polygon.Clear();
                    for (int j = 0; j < 3; j++)
                    {
                        int index = triangles[i + j];
                        Vector2 uv = index < uvs.Count ? uvs[index] : Vector2.zero;
                        uv = Vector2.Scale(uv, new Vector2(st.x, st.y));
                        uv = new Vector2(rotation.y * uv.x - rotation.x * uv.y + st.z,
                            rotation.x * uv.x + rotation.y * uv.y + st.w);
                        polygon.Add(new Vertex { position = toSandbox.MultiplyPoint3x4(positions[index]), uv = uv });
                    }
                    ClipPolygon(polygon, scratch, halfWidth);
                    int offset = outputPositions.Count;
                    foreach (var vertex in polygon)
                    { outputPositions.Add(vertex.position); outputUvs.Add(vertex.uv); }
                    for (int j = 1; j + 1 < polygon.Count; j++)
                    {
                        indices.Add(offset);
                        indices.Add(offset + (mirrored ? j + 1 : j));
                        indices.Add(offset + (mirrored ? j : j + 1));
                    }
                    if ((i % 768) == 0 && Time.realtimeSinceStartup - frameStart > .004f)
                    {
                        yield return null;
                        if (source == null || output == null) yield break;
                        frameStart = Time.realtimeSinceStartup;
                    }
                }
            }
            if (output == null) yield break;
            output.Clear();
            output.indexFormat = IndexFormat.UInt32;
            output.SetVertices(outputPositions);
            output.SetUVs(0, outputUvs);
            output.SetTriangles(indices, 0);
            output.RecalculateNormals();
            output.RecalculateBounds();
        }
    }
}
