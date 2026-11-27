using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using TripoUnity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Explicit local integration checks; never contacts Tripo or uses a real key.</summary>
[InitializeOnLoad]
public static class TripoIntegrationCheck
{
    static IEnumerator runner;
    static string report;
    static bool batch;
    static TripoIntegrationCheck() { EditorApplication.update += Tick; }
    static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (runner == null && File.Exists("Logs/Tripo-check.request"))
        {
            if (File.GetLastWriteTimeUtc("Library/ScriptAssemblies/Assembly-CSharp.dll") <
                Directory.GetFiles("Assets/Tripo/Runtime", "*.cs").Max(File.GetLastWriteTimeUtc)) return;
            File.Delete("Logs/Tripo-check.request");
            StartChecks();
        }
        if (runner == null) return;
        try
        {
            if (!runner.MoveNext())
            {
                (runner as IDisposable)?.Dispose(); runner = null;
                File.WriteAllText("Logs/Tripo-check.txt", report);
                if (batch) EditorApplication.Exit(report.Contains("ALL CHECKS PASSED") ? 0 : 1);
            }
        }
        catch (Exception e)
        {
            report += "\nFAIL " + e; runner = null; File.WriteAllText("Logs/Tripo-check.txt", report);
            if (batch) EditorApplication.Exit(1);
        }
    }
    [MenuItem("Tools/Tripo/Run Local Integration Checks")]
    public static void StartChecks()
    {
        if (runner != null) return;
        report = "Local mocked integration checks " + DateTime.UtcNow.ToString("o") + "\n";
        runner = CoroutineGuard.Run(Checks(), e => report += "\nFAIL " + e);
    }
    public static void RunBatch() { batch = true; StartChecks(); }
    static void Assert(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        report += "PASS " + label + "\n";
    }
    static IEnumerator Checks()
    {
        string dir = Path.GetFullPath("Temp/TripoIntegration");
        Directory.CreateDirectory(dir);
        byte[] glb = Fixture();
        File.WriteAllBytes(Path.Combine(dir, "fixture.glb"), glb);
        GameObject parent = new GameObject("Tripo Check");
        try
        {
            var importer = new TripoGlbImporter();
            yield return importer.Import(Path.Combine(dir, "fixture.glb"), parent.transform, null, p => { });
            var mesh = importer.Root.GetComponentInChildren<MeshFilter>().sharedMesh;
            Assert(mesh.vertexCount == 3 && mesh.triangles[0] == 2, "GLB mesh + handedness + absent optional attributes");
            var renderer = importer.Root.GetComponentInChildren<MeshRenderer>();
            Assert(renderer.sharedMaterial.mainTexture != null, "embedded texture decoded and bound");
            var packedMetal = renderer.sharedMaterial.GetTexture("_MetallicGlossMap") as Texture2D;
            Assert(packedMetal != null && packedMetal.GetPixels32()[0].r == 255 &&
                packedMetal.GetPixels32()[0].a == 255, "glTF B metallic / G roughness maps to Unity R metallic / A smoothness");
            var packedAO = renderer.sharedMaterial.GetTexture("_OcclusionMap") as Texture2D;
            Assert(packedAO != null && packedAO.GetPixels32()[0].g == packedAO.GetPixels32()[0].r &&
                renderer.sharedMaterial.IsKeywordEnabled("_NORMALMAP"), "AO channel and normal material keyword applied");
            Assert(File.Exists(Path.Combine(dir, "texture_0.png")) && File.Exists(Path.Combine(dir, "model.gltf")) &&
                File.Exists(Path.Combine(dir, "material_0.json")), "all local model / texture / material files saved");
            var page = parent.AddComponent<TripoPage>();
            page.Build();
            Assert(parent.GetComponentsInChildren<InputField>().Length >= 6 &&
                parent.GetComponentsInChildren<Button>().Length >= 8, "UGUI page controls created");
            yield return null;
            CapturePage(parent);
            // Fixture is intentionally generated test data. Production calls below go only to loopback.
            using (var server = new MockServer(glb))
            {
                var options = new TripoOptions { apiBase = server.Url, pollInterval = 0.5f, taskTimeout = 10, requestTimeout = 5 };
                var service = new TripoService(options, "local-test-only");
                yield return service.Generate("test wooden object", "", dir);
                Assert(File.Exists(service.Result.modelPath) && server.posts == 2 && server.gets >= 3,
                    "text submission -> GET retry -> geometry polling -> bake polling -> disk download");
                Assert(server.bake && server.geometryWithoutTexture, "real request JSON includes bake=true, pbr=true; geometry skips duplicate texturing");
                var downloaded = new TripoGlbImporter();
                yield return downloaded.Import(service.Result.modelPath, parent.transform, null, p => { });
                Assert(downloaded.Root.GetComponentInChildren<MeshRenderer>() != null, "end-to-end downloaded model displayed with material");
                var resume = new TripoService(options, "local-test-only");
                yield return resume.Resume(service.Result);
                Assert(File.Exists(resume.Result.modelPath) && server.posts == 2, "resume downloads without creating another paid task");
                var image = new Texture2D(2, 2);
                byte[] png = image.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(image);
                string input = Path.Combine(dir, "input.png"); File.WriteAllBytes(input, png);
                var imageService = new TripoService(options, "local-test-only");
                yield return imageService.Generate("change material to wood", input, dir);
                Assert(server.uploads == 1 && server.edits == 1 && File.Exists(Path.Combine(imageService.Result.directory, "edited-reference.png")),
                    "image + prompt upload -> edit image -> model -> bake -> save");
                server.failTasks = true;
                Exception taskFailure = null;
                yield return CoroutineGuard.Run(new TripoService(options, "local-test-only").Resume(service.Result), e => taskFailure = e);
                Assert(taskFailure != null && taskFailure.Message.Contains("test-failure"), "failed API task reports cloud error");
                server.failTasks = false; server.runForever = true;
                var shortOptions = new TripoOptions { apiBase = server.Url, pollInterval = 0.5f, taskTimeout = 1, requestTimeout = 5 };
                Exception timeout = null;
                yield return CoroutineGuard.Run(new TripoService(shortOptions, "local-test-only").Resume(service.Result), e => timeout = e);
                Assert(timeout is TimeoutException, "poll deadline stops endless running task");
                var cancelled = new TripoService(options, "local-test-only");
                cancelled.Cancel();
                Exception cancellation = null;
                yield return CoroutineGuard.Run(cancelled.Resume(service.Result), e => cancellation = e);
                Assert(cancellation is OperationCanceledException, "cancellation propagates through guarded nested coroutines");
            }
            Exception malformed = null;
            string bad = Path.Combine(dir, "bad.glb"); File.WriteAllText(bad, "not a glb");
            yield return CoroutineGuard.Run(new TripoGlbImporter().Import(bad, parent.transform, null, p => { }), e => malformed = e);
            Assert(malformed is InvalidDataException, "corrupt GLB rejected with useful error");
            // Guarded runner must run all finally blocks during failure.
            bool disposed = false;
            Exception guarded = null;
            yield return CoroutineGuard.Run(Fails(() => disposed = true), e => guarded = e);
            Assert(disposed && guarded != null, "nested failure disposes coroutine resource scopes");
        }
        finally { UnityEngine.Object.DestroyImmediate(parent); }
        report += "ALL CHECKS PASSED\n";
    }
    static IEnumerator Fails(Action disposed)
    {
        try { yield return null; throw new IOException("expected"); }
        finally { disposed(); }
    }
    static byte[] Fixture()
    {
        var texture = new Texture2D(2, 2);
        texture.SetPixels(new[] { Color.red, Color.green, Color.blue, Color.white }); texture.Apply();
        byte[] png = texture.EncodeToPNG(); UnityEngine.Object.DestroyImmediate(texture);
        byte[] binary = new byte[60 + png.Length];
        float[] positions = { 0, 0, 0, 1, 0, 0, 0, 1, 0 };
        float[] uv = { 0, 0, 1, 0, 0, 1 };
        Buffer.BlockCopy(positions, 0, binary, 0, 36); Buffer.BlockCopy(uv, 0, binary, 36, 24);
        Buffer.BlockCopy(png, 0, binary, 60, png.Length);
        string json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}]," +
            "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0,\"TEXCOORD_0\":1},\"material\":0}]}]," +
            "\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\"}," +
            "{\"bufferView\":1,\"componentType\":5126,\"count\":3,\"type\":\"VEC2\"}]," +
            "\"bufferViews\":[{\"buffer\":0,\"byteLength\":36},{\"buffer\":0,\"byteOffset\":36,\"byteLength\":24}," +
            "{\"buffer\":0,\"byteOffset\":60,\"byteLength\":" + png.Length + "}]," +
            "\"buffers\":[{\"byteLength\":" + binary.Length + "}],\"images\":[{\"bufferView\":2,\"mimeType\":\"image/png\"}]," +
            "\"textures\":[{\"source\":0}],\"materials\":[{\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0}," +
            "\"metallicRoughnessTexture\":{\"index\":0}},\"normalTexture\":{\"index\":0},\"occlusionTexture\":{\"index\":0}}]}";
        byte[] text = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        int binLength = (binary.Length + 3) / 4 * 4;
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(0x46546c67u); writer.Write(2u); writer.Write((uint)(12 + 8 + text.Length + 8 + binLength));
            writer.Write(text.Length); writer.Write(0x4e4f534au); writer.Write(text);
            writer.Write(binLength); writer.Write(0x004e4942u); writer.Write(binary);
            writer.Write(new byte[binLength - binary.Length]);
            return stream.ToArray();
        }
    }
    static void CapturePage(GameObject parent)
    {
        var cameraObject = new GameObject("UI Capture Camera");
        var camera = cameraObject.AddComponent<Camera>();
        var canvas = parent.GetComponentInChildren<Canvas>();
        var rt = new RenderTexture(1280, 800, 24);
        var previous = RenderTexture.active;
        try
        {
            camera.transform.position = new Vector3(0, 0, -10);
            camera.targetTexture = rt;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.nearClipPlane = 0.1f;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = rt;
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            image.Apply();
            File.WriteAllBytes("Logs/Tripo-page.png", image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
        }
        finally
        {
            RenderTexture.active = previous;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = null;
            UnityEngine.Object.DestroyImmediate(cameraObject);
            rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        }
    }
    sealed class MockServer : IDisposable
    {
        readonly HttpListener listener = new HttpListener();
        readonly Thread thread; readonly byte[] glb;
        public readonly string Url;
        public int posts, gets, uploads, edits;
        public bool bake, geometryWithoutTexture, failTasks, runForever;
        public MockServer(byte[] glb)
        {
            this.glb = glb;
            var socket = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            socket.Start(); int port = ((IPEndPoint)socket.LocalEndpoint).Port; socket.Stop();
            Url = "http://127.0.0.1:" + port;
            listener.Prefixes.Add(Url + "/"); listener.Start();
            thread = new Thread(Serve) { IsBackground = true }; thread.Start();
        }
        void Serve()
        {
            while (listener.IsListening)
            {
                try
                {
                    var context = listener.GetContext();
                    string path = context.Request.Url.AbsolutePath;
                    string body = new StreamReader(context.Request.InputStream).ReadToEnd();
                    string reply;
                    if (path == "/model.glb")
                    {
                        context.Response.ContentType = "model/gltf-binary"; context.Response.ContentLength64 = glb.Length;
                        context.Response.OutputStream.Write(glb, 0, glb.Length); context.Response.Close(); continue;
                    }
                    if (context.Request.HttpMethod == "POST")
                    {
                        posts++;
                        if (path == "/files") { uploads++; reply = "{\"code\":0,\"data\":{\"file_token\":\"file_test\"}}"; }
                        else
                        {
                            if (path.Contains("image-to-image")) edits++;
                            if (path.Contains("to-model")) geometryWithoutTexture = body.Contains("\"texture\":false") && body.Contains("\"pbr\":false");
                            if (path == "/models/texture") bake = body.Contains("\"bake\":true") && body.Contains("\"pbr\":true");
                            string id = path == "/models/texture" ? "task_texture" : path.Contains("image-to-image") ? "task_image" : "task_geometry";
                            reply = "{\"code\":0,\"data\":{\"task_id\":\"" + id + "\"}}";
                        }
                    }
                    else if (++gets == 1) { context.Response.StatusCode = 429; reply = "{\"code\":2000}"; }
                    else if (failTasks) reply = "{\"code\":0,\"data\":{\"status\":\"failed\",\"error_code\":99,\"error_message\":\"test-failure\"}}";
                    else if (runForever) reply = "{\"code\":0,\"data\":{\"status\":\"running\",\"progress\":10}}";
                    else reply = "{\"code\":0,\"data\":{\"status\":\"success\",\"progress\":100,\"output\":{\"model_url\":\"" +
                        Url + "/model.glb\",\"generated_image_url\":\"" + Url + "/model.glb\"}}}";
                    byte[] bytes = Encoding.UTF8.GetBytes(reply);
                    context.Response.ContentType = "application/json"; context.Response.ContentLength64 = bytes.Length;
                    context.Response.OutputStream.Write(bytes, 0, bytes.Length); context.Response.Close();
                }
                catch (Exception) { if (!listener.IsListening) return; }
            }
        }
        public void Dispose() { listener.Stop(); listener.Close(); thread.Join(1000); }
    }
}
