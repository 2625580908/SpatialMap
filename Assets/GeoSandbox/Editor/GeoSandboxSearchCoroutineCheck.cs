using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using CesiumForUnity;
using GeoSandbox;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;

// Runs the production geocoding iterator on the editor update loop without starting
// the SpatialAdapter USB preview. This checks the same request/parse/MoveTo path as Search.
public static class GeoSandboxSearchCoroutineCheck
{
    static readonly string[] queries = { "Tokyo Station", "Eiffel Tower Paris" };
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static GeoSandboxController app;
    static GeoSandboxPicoConfig config;
    static IEnumerator routine;
    static UnityWebRequestAsyncOperation pending;
    static int city;
    static bool locating = true, sampled;
    static Task<CesiumSampleHeightResult> sample;
    static double started;
    static string report = "";

    public static void Run()
    {
        try
        {
            if (!GeoSandboxPicoConfig.TryLoad(out config, out string error)) throw new Exception(error);
            EditorSceneManager.OpenScene(GeoSandboxSearchSceneBuilder.ScenePath);
            app = UnityEngine.Object.FindFirstObjectByType<GeoSandboxController>();
            app.settings.autoSampleHeight = false;
            app.georeference.Initialize();
            app.SetAreaWidth(app.settings.areaWidthMeters);
            app.Connect(config.cesiumIonToken, "");
            app.tileset.updateInEditor = true;
            StartQuery();
            EditorApplication.update += Tick;
        }
        catch { Finish(false); }
    }

    static void StartQuery()
    {
        app.CancelSearch();
        int version = (int)typeof(GeoSandboxController).GetField("searchVersion", Flags).GetValue(app);
        routine = (IEnumerator)typeof(GeoSandboxController).GetMethod("Geocode", Flags).Invoke(app,
            new object[] { queries[city], config.cesiumIonToken, true, version });
        pending = null;
        locating = true; sampled = false;
        started = EditorApplication.timeSinceStartup;
    }

    static void Tick()
    {
        try
        {
            double elapsed = EditorApplication.timeSinceStartup - started;
            if (elapsed > (locating ? 40 : 120)) { Finish(false); return; }
            EditorApplication.QueuePlayerLoopUpdate();
            typeof(GeoSandboxController).GetMethod("LateUpdate", Flags).Invoke(app, null);
            if (locating)
            {
                if (pending != null && !pending.isDone) return;
                if (routine.MoveNext())
                { pending = routine.Current as UnityWebRequestAsyncOperation; return; }
                locating = false;
                started = EditorApplication.timeSinceStartup;
                sample = app.tileset.SampleHeightMostDetailed(new double3(app.georeference.longitude,
                    app.georeference.latitude, 40));
                return;
            }
            if (!sampled && sample.IsCompleted)
            {
                sampled = true;
                if (!sample.IsFaulted && !sample.IsCanceled && sample.Result.sampleSuccess.Length > 0 &&
                    sample.Result.sampleSuccess[0])
                    app.AdjustHeight((float)(sample.Result.longitudeLatitudeHeightPositions[0].z - 40));
            }
            app.viewCamera.Render();
            var meshes = app.tileset.GetComponentsInChildren<MeshFilter>()
                .Where(m => m.sharedMesh != null && m.sharedMesh.vertexCount > 0).ToArray();
            var visible = meshes.Where(m => m.GetComponent<MeshRenderer>()?.enabled == true).ToArray();
            if (elapsed < 15 || visible.Length == 0) return;
            int clippedVertices = 0;
            var output = new Mesh();
            try
            {
                foreach (var mesh in visible)
                {
                    var clip = GeoSandboxMeshClipper.Build(mesh.sharedMesh,
                        app.sandboxContainer.worldToLocalMatrix * mesh.transform.localToWorldMatrix,
                        app.AreaWidth / 2, mesh.GetComponent<MeshRenderer>().sharedMaterial, output);
                    while (clip.MoveNext()) { }
                    clippedVertices += output.vertexCount;
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(output); }
            if (clippedVertices == 0) return;
            report += "PASS: visible meshes=" + visible.Length + "; native clipped vertices=" + clippedVertices + "\n";
            GeoSandboxPreviewCheck.RenderPreview(app, false, "Logs/GeoSandbox-search-visible-city-" + city + ".png");
            double lat = app.georeference.latitude, lon = app.georeference.longitude;
            if (city == 0 && (Math.Abs(lat - 35.68) > .1 || Math.Abs(lon - 139.76) > .1) ||
                city == 1 && (Math.Abs(lat - 48.85) > .1 || Math.Abs(lon - 2.29) > .1))
            { Finish(false); return; }
            report += "PASS: production Geocode coroutine city=" + city + " lat=" +
                lat.ToString("F6", CultureInfo.InvariantCulture) + " lon=" +
                lon.ToString("F6", CultureInfo.InvariantCulture) + "\n";
            (routine as IDisposable)?.Dispose();
            routine = null;
            if (++city < queries.Length) { StartQuery(); return; }
            app.Search("");
            string status = app.Status;
            typeof(GeoSandboxController).GetField("lastProgressTime", Flags).SetValue(app, -100f);
            typeof(GeoSandboxController).GetMethod("LateUpdate", Flags).Invoke(app, null);
            if (app.Status != status) { Finish(false); return; }
            report += "PASS: invalid search status survives the periodic progress update.\n";
            // A canceled in-flight request must never move the new target.
            city = 0;
            StartQuery();
            routine.MoveNext();
            app.CancelSearch();
            app.Search("48.8584,2.2945");
            while (routine.MoveNext()) { }
            if (Math.Abs(app.georeference.latitude - 48.8584) > 1e-8 ||
                Math.Abs(app.georeference.longitude - 2.2945) > 1e-8)
            { Finish(false); return; }
            report += "PASS: canceled old address request cannot overwrite the new coordinates.\n";
            Finish(true);
        }
        catch { Finish(false); }
    }

    static void Finish(bool success)
    {
        EditorApplication.update -= Tick;
        (routine as IDisposable)?.Dispose();
        File.WriteAllText("Logs/GeoSandbox-search-coroutine-check.txt", (success ? "PASS\n" : "FAIL\n") + report);
        Debug.Log("[GeoSandboxSearchCoroutineCheck] " + (success ? "PASS" : "FAIL"));
        EditorApplication.Exit(success ? 0 : 1);
    }
}
