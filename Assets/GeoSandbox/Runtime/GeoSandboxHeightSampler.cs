using System;
using System.Collections;
using System.Collections.Generic;
using CesiumForUnity;
using UnityEngine;

namespace GeoSandbox
{
    /// <summary>Intersects the loaded map with the vertical line at the selected coordinate.</summary>
    public sealed class GeoSandboxHeightSampler
    {
        readonly List<MeshFilter> filters = new List<MeshFilter>();
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<int> indices = new List<int>();

        public IEnumerator Sample(Cesium3DTileset tileset, Transform container, Action<float?> complete)
        {
            tileset.GetComponentsInChildren(false, filters);
            float highest = float.NegativeInfinity;
            float frameStarted = Time.realtimeSinceStartup;
            foreach (var filter in filters)
            {
                if (filter == null) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = filter.sharedMesh;
                if (renderer == null || !renderer.enabled || mesh == null || !mesh.isReadable ||
                    mesh.vertexCount == 0 || !filter.gameObject.activeInHierarchy) continue;
                var matrix = container.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var bounds = mesh.bounds;
                var center = matrix.MultiplyPoint3x4(bounds.center);
                var x = matrix.MultiplyVector(new Vector3(bounds.extents.x, 0, 0));
                var y = matrix.MultiplyVector(new Vector3(0, bounds.extents.y, 0));
                var z = matrix.MultiplyVector(new Vector3(0, 0, bounds.extents.z));
                if (!BoundsCoverOrigin(center, x, y, z)) continue;
                mesh.GetVertices(vertices);
                for (int i = 0; i < vertices.Count; ++i)
                {
                    vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                    if ((i & 1023) == 0 && Time.realtimeSinceStartup - frameStarted > .003f)
                    { yield return null; frameStarted = Time.realtimeSinceStartup; }
                }
                if (mesh == null) continue;
                int submeshCount = mesh.subMeshCount;
                for (int submesh = 0; submesh < submeshCount; ++submesh)
                {
                    if (mesh == null) break;
                    if (mesh.GetTopology(submesh) != MeshTopology.Triangles) continue;
                    mesh.GetTriangles(indices, submesh);
                    for (int i = 0; i + 2 < indices.Count; i += 3)
                    {
                        if (TryTriangleHeight(vertices[indices[i]], vertices[indices[i + 1]],
                            vertices[indices[i + 2]], out float height)) highest = Mathf.Max(highest, height);
                        if ((i & 1023) == 0 && Time.realtimeSinceStartup - frameStarted > .003f)
                        { yield return null; frameStarted = Time.realtimeSinceStartup; }
                    }
                }
            }
            complete(float.IsNegativeInfinity(highest) ? (float?)null : highest);
        }

        public static bool BoundsCoverOrigin(Vector3 center, Vector3 x, Vector3 y, Vector3 z) =>
            Mathf.Abs(center.x) <= Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x) &&
            Mathf.Abs(center.z) <= Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z);

        public static bool TryTriangleHeight(Vector3 a, Vector3 b, Vector3 c, out float height)
        {
            height = 0;
            // Double precision avoids losing a small triangle inside large local tile coordinates.
            double denominator = ((double)b.z - c.z) * ((double)a.x - c.x) +
                ((double)c.x - b.x) * ((double)a.z - c.z);
            if (Math.Abs(denominator) < 1e-12) return false;
            double wa = (((double)b.z - c.z) * -c.x + ((double)c.x - b.x) * -c.z) / denominator;
            double wb = (((double)c.z - a.z) * -c.x + ((double)a.x - c.x) * -c.z) / denominator;
            double wc = 1 - wa - wb;
            if (wa < -1e-7 || wb < -1e-7 || wc < -1e-7) return false;
            height = (float)(wa * a.y + wb * b.y + wc * c.y);
            return !float.IsNaN(height) && !float.IsInfinity(height);
        }
    }
}
