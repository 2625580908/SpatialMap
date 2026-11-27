using System;
using System.IO;
using GeoSandbox;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Offline Play Mode smoke check; does not request paid map content.</summary>
public static class GeoSandboxPreviewCheck
{
    static int frames;
    static double started;

    public static void Run()
    {
        GeoSandboxSceneBuilder.CreateAndVerify();
        EditorSceneManager.OpenScene(GeoSandboxSceneBuilder.ScenePath);
        frames = 0;
        started = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        if (EditorApplication.timeSinceStartup - started > 90)
        { Finish("FAIL: Play Mode timed out.", 1); return; }
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || ++frames < 15) return;
        EditorApplication.update -= Tick;
        try
        {
            var app = UnityEngine.Object.FindFirstObjectByType<GeoSandboxController>();
            if (app == null) throw new Exception("Controller missing in Play Mode.");
            app.Search("48.8584,2.2945");
            if (Math.Abs(app.georeference.latitude - 48.8584) > 1e-9 ||
                Math.Abs(app.georeference.longitude - 2.2945) > 1e-9)
                throw new Exception("Coordinate navigation failed.");
            app.SetZoom(20);
            if (app.Zoom != 2.5f) throw new Exception("Maximum zoom clamp failed.");
            app.SetZoom(.01f);
            if (app.Zoom != .5f) throw new Exception("Minimum zoom clamp failed.");
            var before = app.placementRoot.position;
            app.SetPlacementLocked(true);
            if (app.PlaceOnPlane(new Pose(Vector3.zero, Quaternion.identity)) || app.placementRoot.position != before)
                throw new Exception("Placement lock failed.");
            app.SetPlacementLocked(false);
            if (!app.PlaceOnPlane(new Pose(before, Quaternion.identity)))
                throw new Exception("Plane pose placement failed.");
            app.ResetView();
            RenderPreview(app);
            Finish("PASS: offline Play Mode, coordinate navigation, zoom limits, placement lock, rendered UI.\n" +
                "Live tiles / geocoding not verified: no API credentials supplied.", 0);
        }
        catch (Exception e) { Finish("FAIL: " + e, 1); }
    }
    public static void RenderPreview(GeoSandboxController app, bool rasterText = false, string outputPath = "Logs/GeoSandbox-preview.png")
    {
        var page = app.GetComponent<GeoSandboxPage>();
        page.Build();
        var canvas = page.GetComponentInChildren<Canvas>();
        var output = new RenderTexture(1440, 960, 24, RenderTextureFormat.ARGB32);
        output.Create();
        var prior = RenderTexture.active;
        var originalMode = canvas.renderMode;
        var originalUiCamera = canvas.worldCamera;
        var originalPlaneDistance = canvas.planeDistance;
        var transforms = canvas.GetComponentsInChildren<Transform>(true);
        var layers = new int[transforms.Length];
        for (int i = 0; i < layers.Length; i++) layers[i] = transforms[i].gameObject.layer;
        RenderTexture.active = output;
        GL.Clear(true, true, new Color(.018f, .031f, .05f));
        var camera = app.viewCamera;
        var originalTarget = camera.targetTexture;
        int originalMask = camera.cullingMask;
        camera.targetTexture = output;
        // Exclude the world-space UI from the map pass; the overlay pass draws it once.
        SetLayer(canvas.gameObject, 29);
        camera.cullingMask &= ~(1 << 29);
        camera.Render();
        var image = new Texture2D(1440, 960, TextureFormat.RGBA32, false);
        RenderTexture.active = output;
        image.ReadPixels(new Rect(0, 0, 1440, 960), 0, 0);
        image.Apply();
        var mapPixels = image.GetPixels();
        var overlay = new GameObject("Preview UI Camera").AddComponent<Camera>();
        overlay.enabled = false; overlay.clearFlags = CameraClearFlags.SolidColor;
        overlay.backgroundColor = Color.clear;
        overlay.cullingMask = 1 << 29; overlay.targetTexture = output;
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = overlay; canvas.planeDistance = 1;
        var logos = canvas.GetComponentsInChildren<RawImage>(true);
        var logoMaterials = new Material[logos.Length];
        for (int i = 0; i < logos.Length; i++)
        {
            logoMaterials[i] = logos[i].material;
            logos[i].material = null; // Preview uses UGUI's textured shader, not the exported native shader.
        }
        Canvas.ForceUpdateCanvases();
        var rasterLabels = canvas.GetComponentsInChildren<GeoSandboxRasterText>(true);
        var originalTextEnabled = new bool[rasterLabels.Length];
        var originalRasterEnabled = new bool[rasterLabels.Length];
        for (int i = 0; i < rasterLabels.Length; i++)
        {
            var text = rasterLabels[i].GetComponent<Text>();
            originalTextEnabled[i] = text.enabled;
            originalRasterEnabled[i] = rasterLabels[i].display.enabled;
            if (rasterText)
            {
                text.enabled = false;
                rasterLabels[i].display.enabled = true;
                rasterLabels[i].display.gameObject.layer = 30;
            }
        }
        overlay.Render();
        if (rasterText)
        {
            // UGUI uses an always-pass depth test; draw glyph meshes after the UGUI backgrounds.
            overlay.clearFlags = CameraClearFlags.Depth;
            overlay.cullingMask = 1 << 30;
            overlay.Render();
        }
        RenderTexture.active = output;
        image.ReadPixels(new Rect(0, 0, 1440, 960), 0, 0);
        image.Apply();
        var uiPixels = image.GetPixels();
        for (int i = 0; i < mapPixels.Length; i++)
            mapPixels[i] = Color.Lerp(mapPixels[i], uiPixels[i], uiPixels[i].a);
        image.SetPixels(mapPixels);
        image.Apply();
        File.WriteAllBytes(outputPath, image.EncodeToPNG());
        RenderTexture.active = prior;
        camera.targetTexture = originalTarget;
        camera.cullingMask = originalMask;
        canvas.renderMode = originalMode;
        canvas.worldCamera = originalUiCamera;
        canvas.planeDistance = originalPlaneDistance;
        for (int i = 0; i < logos.Length; i++) logos[i].material = logoMaterials[i];
        for (int i = 0; i < rasterLabels.Length; i++)
        {
            rasterLabels[i].GetComponent<Text>().enabled = originalTextEnabled[i];
            rasterLabels[i].display.enabled = originalRasterEnabled[i];
        }
        for (int i = 0; i < layers.Length; i++) transforms[i].gameObject.layer = layers[i];
        output.Release();
        UnityEngine.Object.DestroyImmediate(image);
        UnityEngine.Object.DestroyImmediate(output);
        UnityEngine.Object.DestroyImmediate(overlay.gameObject);
    }
    static void SetLayer(GameObject obj, int layer)
    { obj.layer = layer; foreach (Transform child in obj.transform) SetLayer(child.gameObject, layer); }
    static void Finish(string message, int code)
    {
        EditorApplication.update -= Tick;
        File.WriteAllText("Logs/GeoSandbox-play-check.txt", message);
        Debug.Log(message);
        EditorApplication.Exit(code);
    }
}
