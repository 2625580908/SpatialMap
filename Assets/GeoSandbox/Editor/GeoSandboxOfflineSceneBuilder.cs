using System;
using System.IO;
using System.Linq;
using GeoSandbox;
using TripoUnity;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class GeoSandboxOfflineSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/GeoSandboxOffline.unity";
    public const string ApkPath = "Builds/GeoSandbox-PICO-Spatial-Offline.apk";
    const string ConfigPath = "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json";
    const string HiddenConfig = "Assets/GeoSandbox/Editor/GeoSandboxPicoConfig.json";

    [MenuItem("Tools/3D Map Sandbox/Offline/Configure Scene")]
    public static void Create()
    {
        if (!File.Exists(ScenePath) && !AssetDatabase.CopyAsset(GeoSandboxSceneBuilder.ScenePath, ScenePath))
            throw new InvalidOperationException("无法复制现有空间场景。");
        var previous = SceneManager.GetActiveScene();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            SceneManager.SetActiveScene(scene);
            var app = scene.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<GeoSandboxController>(true)).Single();
            app.name = "Offline 3D Sandbox";
            const string settingsPath = "Assets/GeoSandbox/GeoSandboxOfflineSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<GeoSandboxSettings>(settingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<GeoSandboxSettings>();
                AssetDatabase.CreateAsset(settings, settingsPath);
            }
            settings.googleMapsKey = settings.googleGeocodingKey = settings.cesiumIonToken = "";
            settings.initialPlace = "示例沙盘";
            settings.autoSampleHeight = false;
            app.settings = settings;
            EditorUtility.SetDirty(settings);
            var bridge = app.GetComponent<GeoSandboxSpatialTiles>();
            if (bridge != null)
            {
                if (bridge.exportedSeed != null) UnityEngine.Object.DestroyImmediate(bridge.exportedSeed.gameObject);
                UnityEngine.Object.DestroyImmediate(bridge);
            }
            var credits = app.GetComponent<GeoSandboxSpatialCredits>();
            if (credits != null) UnityEngine.Object.DestroyImmediate(credits);
            if (app.georeference != null) UnityEngine.Object.DestroyImmediate(app.georeference.gameObject);
            app.georeference = null; app.tileset = null; app.clippedTileMaterial = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var component in root.GetComponentsInChildren<Component>(true))
                    if (component != null && component.GetType().Name == "CesiumCreditSystem")
                        UnityEngine.Object.DestroyImmediate(component.gameObject);
            var picker = app.GetComponent<TripoFilePicker>();
            if (picker != null) UnityEngine.Object.DestroyImmediate(picker);
            var offline = app.GetComponent<GeoSandboxOfflineModels>();
            if (offline == null) offline = app.gameObject.AddComponent<GeoSandboxOfflineModels>();
            app.offline = offline; offline.sandbox = app;
            if (offline.modelRoot == null) offline.modelRoot = Child(app.sandboxContainer, "Local Models");
            if (offline.example != null) UnityEngine.Object.DestroyImmediate(offline.example);
            offline.example = Child(offline.modelRoot, "示例沙盘（非真实地图）").gameObject;
            var ground = Material("Ground", new Color(.12f, .23f, .21f));
            var road = Material("Road", new Color(.23f, .3f, .35f));
            var building = Material("Buildings", new Color(.55f, .75f, .78f));
            var landmark = Material("Landmark", new Color(.95f, .65f, .26f));
            float width = settings.areaWidthMeters * .82f;
            Cube(offline.example.transform, "Ground", new Vector3(0, -4, 0), new Vector3(width, 8, width), ground);
            for (int i = -1; i <= 1; i++)
            {
                Cube(offline.example.transform, "Street X", new Vector3(i * width / 3, 1, 0), new Vector3(55, 2, width), road);
                Cube(offline.example.transform, "Street Z", new Vector3(0, 1, i * width / 3), new Vector3(width, 2, 55), road);
            }
            float[] centers = { -.42f, -.17f, .17f, .42f };
            for (int x = 0; x < 4; x++)
                for (int z = 0; z < 4; z++)
                {
                    float h = 65 + ((x * 7 + z * 3) % 5) * 42;
                    Cube(offline.example.transform, "Example Building " + x + "-" + z,
                        new Vector3(centers[x] * width, h / 2, centers[z] * width),
                        new Vector3(180, h, 150), x == 2 && z == 2 ? landmark : building);
                }
            var spatial = app.GetComponent<TripoSpatialModel>();
            if (spatial == null) spatial = app.gameObject.AddComponent<TripoSpatialModel>();
            offline.spatialModel = spatial;
            spatial.piecePrefab = GeoSandboxSceneBuilder.CreateSpatialPiece();
            if (app.transform.Find("Exported Local Model Seed") == null)
            {
                var seed = (GameObject)PrefabUtility.InstantiatePrefab(spatial.piecePrefab, scene);
                seed.name = "Exported Local Model Seed";
                seed.transform.SetParent(app.transform, false);
                seed.transform.position = app.placementRoot.position + Vector3.down * .032f;
                seed.transform.localScale = new Vector3(.02f, .002f, .02f);
            }
            app.SetLocalState("本地示例已就绪 · 无需联网", "示例沙盘（非真实地图）");
            var page = app.GetComponent<GeoSandboxPage>();
            page.googleMapsLogo = null; page.spatialMode = true; page.Rebuild();
            var canvas = page.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = app.viewCamera;
            var rect = canvas.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(720, 1020);
            rect.localScale = Vector3.one * .0012f; rect.localPosition = new Vector3(-.62f, .2f, .9f);
            var footer = new GameObject("Offline Notice", typeof(RectTransform), typeof(Text));
            footer.transform.SetParent(canvas.transform, false);
            var footerRect = footer.GetComponent<RectTransform>();
            footerRect.anchorMin = footerRect.anchorMax = footerRect.pivot = new Vector2(0, 1);
            footerRect.anchoredPosition = new Vector2(24, -884); footerRect.sizeDelta = new Vector2(672, 110);
            var text = footer.GetComponent<Text>();
            text.font = page.font; text.fontSize = 20; text.color = new Color(.7f, .8f, .85f);
            text.text = "示例为虚构场景，非真实地图。\n本地 GLB 放入应用 OfflineModels 文件夹，\n输入文件名后搜索。全部操作无需外网。";
            text.raycastTarget = false;
            Canvas.ForceUpdateCanvases();
            int index = 0;
            foreach (var label in canvas.GetComponentsInChildren<Text>(true))
                GeoSandboxSceneBuilder.CreateRasterText(label, index++, "Assets/GeoSandbox/Resources/OfflineRasterText");
            Verify(scene, app);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            RenderPreview(scene, app.viewCamera);
            File.WriteAllText("Logs/GeoSandbox-offline-scene-check.txt",
                "PASS: distinct offline scene, no Cesium components, no credentials, local example geometry, raster labels.\n");
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(scene, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }

    static void RenderPreview(Scene scene, Camera camera)
    {
        var hidden = new System.Collections.Generic.List<GameObject>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i) != scene)
                foreach (var root in SceneManager.GetSceneAt(i).GetRootGameObjects())
                    if (root.activeSelf) { hidden.Add(root); root.SetActive(false); }
        var output = RenderTexture.GetTemporary(1440, 960, 24, RenderTextureFormat.ARGB32);
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        Texture2D image = null;
        try
        {
            Canvas.ForceUpdateCanvases();
            camera.targetTexture = output;
            camera.Render();
            RenderTexture.active = output;
            image = new Texture2D(1440, 960, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, 1440, 960), 0, 0);
            image.Apply();
            File.WriteAllBytes("Logs/GeoSandbox-offline-preview.png", image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            if (image != null) UnityEngine.Object.DestroyImmediate(image);
            RenderTexture.ReleaseTemporary(output);
            foreach (var root in hidden) if (root != null) root.SetActive(true);
        }
    }

    static void Verify(Scene scene, GeoSandboxController app)
    {
        if (!app.IsOffline || app.offline.modelRoot == null || app.offline.example == null ||
            app.offline.spatialModel.piecePrefab == null || app.georeference != null || app.tileset != null ||
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Component>(true))
                .Any(component => component != null && component.GetType().Namespace == "CesiumForUnity") ||
            app.GetComponentInChildren<Canvas>().GetComponentsInChildren<Text>(true)
                .Any(label => label.GetComponent<GeoSandboxRasterText>()?.display == null))
            throw new InvalidOperationException("离线场景引用或文字校验失败。");
    }

    [MenuItem("Tools/3D Map Sandbox/Offline/Build APK")]
    public static void BuildApk()
    {
        Create();
        GeoSandboxOfflineCheck.Run();
        string previousProduct = PlayerSettings.productName;
        string previousId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        var previousScenes = EditorBuildSettings.scenes;
        var runtime = new SerializedObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
            "Assets/Settings/SpatialAdapterRuntimeSettings.asset"));
        var previousDefault = runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue;
        bool previousEnabled = runtime.FindProperty("m_enableSpatialAdapter").boolValue;
        bool moved = false;
        try
        {
            if (File.Exists(ConfigPath))
            {
                string error = AssetDatabase.MoveAsset(ConfigPath, HiddenConfig);
                if (error.Length > 0) throw new IOException("无法排除联网配置：" + error);
                moved = true;
            }
            PlayerSettings.productName = "GeoSandbox Offline";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.picoxr.geosandbox.offline");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                    "Packages/com.bytedance.pico.spatialadapter/Resources/Default Unconstrained Spatial Camera Configuration.asset");
            runtime.FindProperty("m_enableSpatialAdapter").boolValue = true;
            runtime.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { ScenePath }, locationPathName = ApkPath,
                target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development | BuildOptions.CleanBuildCache
            });
            File.WriteAllText("Logs/GeoSandbox-offline-build-check.txt",
                report.summary.result + "; errors=" + report.summary.totalErrors + "; bytes=" + report.summary.totalSize);
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("离线 APK 构建失败。");
        }
        finally
        {
            PlayerSettings.productName = previousProduct;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, previousId);
            EditorBuildSettings.scenes = previousScenes;
            runtime.Update();
            runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue = previousDefault;
            runtime.FindProperty("m_enableSpatialAdapter").boolValue = previousEnabled;
            runtime.ApplyModifiedPropertiesWithoutUndo();
            if (moved)
            {
                string error = AssetDatabase.MoveAsset(HiddenConfig, ConfigPath);
                if (error.Length > 0) Debug.LogError("联网配置恢复失败：" + error);
            }
            AssetDatabase.SaveAssets();
        }
    }
    static Transform Child(Transform parent, string name)
    { var obj = new GameObject(name).transform; obj.SetParent(parent, false); return obj; }
    static Material Material(string name, Color color)
    {
        string path = "Assets/GeoSandbox/GeoSandboxOffline" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", color); AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }
    static void Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name; obj.transform.SetParent(parent, false);
        obj.transform.localPosition = position; obj.transform.localScale = size;
        obj.GetComponent<MeshRenderer>().sharedMaterial = material;
        UnityEngine.Object.DestroyImmediate(obj.GetComponent<Collider>());
    }
}
