using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GeoSandbox;
using TripoUnity;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class GeoSandboxOfflineCheck
{
    public static void Run()
    {
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.OpenScene(GeoSandboxOfflineSceneBuilder.ScenePath, OpenSceneMode.Additive);
        string directory = Path.Combine("Temp", "GeoSandboxOfflineCheck");
        Directory.CreateDirectory(directory);
        try
        {
            SceneManager.SetActiveScene(scene);
            var app = scene.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<GeoSandboxController>(true)).Single();
            typeof(GeoSandboxController).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            app.Search("demo");
            if (app.Progress != 100 || !app.offline.example.activeSelf || !app.IsConnected)
                throw new Exception("Built-in example failed.");
            app.Search("missing-" + Guid.NewGuid().ToString("N"));
            if (!app.offline.example.activeSelf || !app.Status.Contains("未找到"))
                throw new Exception("Missing local file did not preserve the example.");
            app.SetZoom(20);
            if (app.Zoom != 2.5f) throw new Exception("Maximum zoom clamp failed.");
            app.SetZoom(.01f);
            if (app.Zoom != .5f) throw new Exception("Minimum zoom clamp failed.");
            app.ResetView();
            app.SetPlacementLocked(true);
            if (app.PlaceOnPlane(new Pose(Vector3.zero, Quaternion.identity)))
                throw new Exception("Placement lock failed.");
            app.SetPlacementLocked(false);
            app.Rotate(37);
            string fixture = Path.Combine(directory, "pyramid.glb");
            WriteGlb(fixture);
            GameObject imported = null;
            var load = (IEnumerator)typeof(GeoSandboxOfflineModels).GetMethod("Load",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app.offline,
                    new object[] { fixture, new Action<GameObject>(value => imported = value) });
            Drive(load);
            if (imported == null || app.Progress != 100 || app.offline.example.activeSelf)
                throw new Exception("Local GLB did not replace the example.");
            var points = imported.GetComponentsInChildren<MeshFilter>().SelectMany(filter =>
                filter.sharedMesh.vertices.Select(vertex =>
                    app.offline.modelRoot.InverseTransformPoint(filter.transform.TransformPoint(vertex)))).ToArray();
            float extent = Mathf.Max(points.Max(point => point.x) - points.Min(point => point.x),
                points.Max(point => point.z) - points.Min(point => point.z));
            if (Mathf.Abs(extent - app.AreaWidth * .82f) > .1f || Mathf.Abs(points.Min(point => point.y)) > .1f)
                throw new Exception("Rotated local GLB normalization failed.");
            string invalid = Path.Combine(directory, "invalid.glb");
            File.WriteAllBytes(invalid, new byte[] { 1, 2, 3 });
            bool rejected = false;
            try { Drive(new TripoGlbImporter().Import(invalid, app.offline.modelRoot, () => false, _ => { })); }
            catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("Invalid GLB was accepted.");
            var cancelled = new TripoGlbImporter();
            Drive(cancelled.Import(fixture, app.offline.modelRoot, () => true, _ => { }), true);
            if (cancelled.Root != null) throw new Exception("Cancelled import retained its model.");
            int resourcesBefore = app.offline.modelRoot.GetComponentsInChildren<TripoModelResources>(true).Length;
            var guarded = (IEnumerator)typeof(GeoSandboxOfflineModels).GetMethod("GuardedLoad",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app.offline, new object[] { fixture });
            try
            {
                if (!guarded.MoveNext()) throw new Exception("Guarded import did not start.");
            }
            finally { (guarded as IDisposable)?.Dispose(); }
            if (app.offline.modelRoot.GetComponentsInChildren<TripoModelResources>(true).Length != resourcesBefore ||
                typeof(GeoSandboxOfflineModels).GetField("workingDirectory",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(app.offline) != null)
                throw new Exception("Interrupted guarded import did not release its resources.");
            File.WriteAllText("Logs/GeoSandbox-offline-runtime-check.txt",
                "PASS: example startup; missing-file fallback; zoom limits; placement lock;\n" +
                "static GLB import and normalized bounds under 37-degree sandbox rotation;\n" +
                "invalid GLB rejection; cancelled importer and interrupted guarded-loader cleanup.\n" +
                "Unity editor execution, no map network calls.\n");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }
    static void Drive(IEnumerator routine, bool expectCancellation = false)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        try
        {
            while (stack.Count > 0)
            {
                var top = stack.Peek();
                if (!top.MoveNext()) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                if (top.Current is IEnumerator nested) stack.Push(nested);
            }
            if (expectCancellation) throw new Exception("Expected cancellation was not raised.");
        }
        catch (OperationCanceledException) { if (!expectCancellation) throw; }
        finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
    }
    static void WriteGlb(string path)
    {
        const string json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}]," +
            "\"nodes\":[{\"mesh\":0}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0},\"indices\":1,\"mode\":4}]}]," +
            "\"buffers\":[{\"byteLength\":72}],\"bufferViews\":[{\"buffer\":0,\"byteOffset\":0,\"byteLength\":48}," +
            "{\"buffer\":0,\"byteOffset\":48,\"byteLength\":24}],\"accessors\":[{\"bufferView\":0,\"componentType\":5126," +
            "\"count\":4,\"type\":\"VEC3\",\"min\":[-2,1,-3],\"max\":[2,4,3]},{\"bufferView\":1,\"componentType\":5123," +
            "\"count\":12,\"type\":\"SCALAR\"}]}";
        byte[] text = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write(0x46546c67u); writer.Write(2u); writer.Write((uint)(12 + 8 + text.Length + 8 + 72));
            writer.Write((uint)text.Length); writer.Write(0x4e4f534au); writer.Write(text);
            writer.Write(72u); writer.Write(0x004e4942u);
            foreach (float value in new float[] { -2, 1, -3, 2, 1, -3, 0, 1, 3, 0, 4, 0 }) writer.Write(value);
            foreach (ushort value in new ushort[] { 0, 1, 2, 0, 3, 1, 1, 3, 2, 2, 3, 0 }) writer.Write(value);
        }
    }
}
