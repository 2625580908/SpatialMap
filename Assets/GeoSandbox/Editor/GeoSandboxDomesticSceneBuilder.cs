using System;
using System.IO;
using System.Linq;
using CesiumForUnity;
using GeoSandbox;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class GeoSandboxDomesticSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/GeoSandboxDomestic.unity";
    public const string ApkPath = "Builds/GeoSandbox-PICO-Spatial-Domestic.apk";
    static GeoSandboxController checking;
    static double started;
    static double lastRetry;
    static int retries;

    [MenuItem("Tools/3D Map Sandbox/Domestic Online/Configure Scene")]
    public static void Create()
    {
        Directory.CreateDirectory("Logs");
        if (!File.Exists(ScenePath) && !AssetDatabase.CopyAsset(GeoSandboxSceneBuilder.ScenePath, ScenePath))
            throw new InvalidOperationException("无法复制空间场景。");
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var app = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GeoSandboxController>(true)).Single();
        GeoSandboxSceneBuilder.CreateSpatialPiece();
        const string path = "Assets/GeoSandbox/GeoSandboxDomesticSettings.asset";
        var settings = AssetDatabase.LoadAssetAtPath<GeoSandboxSettings>(path);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<GeoSandboxSettings>();
            settings.provider = GeoSandboxSettings.TileProvider.Domestic3DTiles;
            settings.initialPlace = "国内示例区域";
            settings.initialLatitude = 34.21961423603208;
            settings.initialLongitude = 108.95939982605672;
            settings.initialHeight = 402;
            settings.areaWidthMeters = 650;
            settings.autoSampleHeight = false;
            AssetDatabase.CreateAsset(settings, path);
        }
        settings.provider = GeoSandboxSettings.TileProvider.Domestic3DTiles;
        if (settings.domesticTilesetUrl.Contains("qx-shequ"))
        {
            settings.domesticTilesetUrl = "https://data.mars3d.cn/3dtiles/qx-dyt/tileset.json";
            settings.initialPlace = "国内示例区域";
            settings.initialLatitude = 34.21961423603208;
            settings.initialLongitude = 108.95939982605672;
            settings.initialHeight = 402;
            settings.areaWidthMeters = 650;
            settings.domesticCoverageRadiusMeters = 287;
            settings.domesticAttribution = "Mars3D 公开 3D 示例 · 仅覆盖示例区域";
        }
        if (settings.domesticTilesetUrl.Contains("/qx-dyt/") &&
            Math.Abs(settings.initialHeight - 445.0204317169264) < .01)
            settings.initialHeight = 402;
        settings.googleMapsKey = settings.googleGeocodingKey = settings.cesiumIonToken = "";
        app.settings = settings;
        app.offline = null;
        app.name = "Domestic Online 3D Sandbox";
        app.tileset.tilesetSource = CesiumDataSource.FromUrl;
        app.tileset.url = settings.domesticTilesetUrl;
        app.tileset.ionAccessToken = "";
        app.tileset.ionAssetID = 0;
        app.tileset.showCreditsOnScreen = false;
        app.tileset.updateInEditor = false;
        app.tileset.maximumScreenSpaceError = settings.screenSpaceError;
        app.georeference.SetOriginLongitudeLatitudeHeight(settings.initialLongitude, settings.initialLatitude, settings.initialHeight);
        app.sandboxContainer.localScale = Vector3.one * (settings.tabletopWidthMeters / settings.areaWidthMeters);
        var credits = app.GetComponent<GeoSandboxSpatialCredits>();
        if (credits != null) UnityEngine.Object.DestroyImmediate(credits);
        foreach (var root in scene.GetRootGameObjects())
            foreach (var credit in root.GetComponentsInChildren<CesiumCreditSystem>(true))
                UnityEngine.Object.DestroyImmediate(credit.gameObject);
        var page = app.GetComponent<GeoSandboxPage>();
        page.googleMapsLogo = null;
        page.Rebuild();
        var canvas = page.GetComponentInChildren<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = app.viewCamera;
        var rect = canvas.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(720, 1020);
        rect.localScale = Vector3.one * .0012f;
        rect.localPosition = new Vector3(-.62f, .2f, .9f);
        Canvas.ForceUpdateCanvases();
        int index = 0;
        foreach (var text in canvas.GetComponentsInChildren<Text>(true))
            GeoSandboxSceneBuilder.CreateRasterText(text, index++, "Assets/GeoSandbox/Resources/DomesticRasterText");
        if (app.GetComponent<GeoSandboxSpatialTiles>()?.piecePrefab == null || !app.IsDomestic)
            throw new InvalidOperationException("国内沙盘桥接或配置缺失。");
        EditorUtility.SetDirty(settings);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
    }

    // Asynchronous editor check keeps the Cesium worker and editor camera running.
    public static void BuildAndVerify()
    {
        try
        {
            VerifyMeshOrientation();
            Create();
            checking = UnityEngine.Object.FindFirstObjectByType<GeoSandboxController>();
            checking.Search("示例区域");
            double beforeLat = checking.georeference.latitude, beforeLon = checking.georeference.longitude;
            checking.Search("35.681236,139.767125");
            if (checking.georeference.latitude != beforeLat || checking.georeference.longitude != beforeLon)
                throw new Exception("超范围坐标没有被拒绝。");
            checking.Search("东京");
            if (!checking.Status.Contains("仅覆盖")) throw new Exception("国内搜索没有限制覆盖范围。");
            checking.SetAreaWidth(checking.settings.areaWidthMeters);
            checking.Search("示例区域");
            var cameras = CesiumCameraManager.GetOrCreate(checking.tileset.gameObject);
            cameras.useSceneViewCameraInEditor = false;
            if (!cameras.additionalCameras.Contains(checking.viewCamera))
                cameras.additionalCameras.Add(checking.viewCamera);
            Shader.SetGlobalMatrix("_GeoSandboxWorldToLocal", checking.sandboxContainer.worldToLocalMatrix);
            Shader.SetGlobalFloat("_GeoSandboxHalfWidth", checking.settings.areaWidthMeters / 2);
            checking.tileset.gameObject.SetActive(true);
            checking.tileset.updateInEditor = true;
            checking.tileset.RecreateTileset();
            started = EditorApplication.timeSinceStartup;
            lastRetry = started;
            retries = 0;
            EditorApplication.update += Tick;
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    static void VerifyMeshOrientation()
    {
        var source = new Mesh
        {
            vertices = new[] { Vector3.zero, Vector3.forward, Vector3.right },
            uv = new[] { Vector2.zero, Vector2.up, Vector2.right },
            triangles = new[] { 0, 1, 2 }
        };
        var output = new Mesh();
        try
        {
            foreach (float z in new[] { 1f, -1f })
            {
                var build = GeoSandboxMeshClipper.Build(source, Matrix4x4.Scale(new Vector3(1, 1, z)), 2, null, output);
                while (build.MoveNext()) { }
                var vertices = output.vertices;
                var triangles = output.triangles;
                if (triangles.Length != 3 || Vector3.Dot(Vector3.Cross(
                    vertices[triangles[1]] - vertices[triangles[0]],
                    vertices[triangles[2]] - vertices[triangles[0]]), Vector3.up) <= 0)
                    throw new Exception("裁剪网格镜像变换后的三角面方向错误。");
            }
            Debug.Log("[GeoSandboxMeshCheck] PASS: normal and mirrored transforms preserve face orientation.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(output);
            UnityEngine.Object.DestroyImmediate(source);
        }
    }

    static void Tick()
    {
        try
        {
            EditorApplication.QueuePlayerLoopUpdate();
            checking.viewCamera.Render();
            var meshes = checking.tileset.GetComponentsInChildren<MeshFilter>()
                .Where(m => m.sharedMesh != null && m.sharedMesh.vertexCount > 0).ToArray();
            double elapsed = EditorApplication.timeSinceStartup - started;
            if (elapsed < 15 || meshes.Length == 0)
            {
                if (meshes.Length == 0 && EditorApplication.timeSinceStartup - lastRetry > 100 && retries < 3)
                {
                    checking.tileset.RecreateTileset();
                    lastRetry = EditorApplication.timeSinceStartup;
                    ++retries;
                    Debug.Log("国内数据网络重试 " + retries);
                }
                if (elapsed > 420) throw new Exception("国内瓦片实际网格加载超时。");
                return;
            }
            EditorApplication.update -= Tick;
            GeoSandboxPreviewCheck.RenderPreview(checking, true, "Logs/GeoSandbox-domestic-live-preview.png");
            File.WriteAllText("Logs/GeoSandbox-domestic-live-check.txt",
                "PASS: live domestic 3D Tiles decoded by Cesium Unity.\nMeshes=" + meshes.Length +
                "; vertices=" + meshes.Sum(m => m.sharedMesh.vertexCount) +
                "; progress=" + checking.tileset.ComputeLoadProgress() +
                "\nPASS: domestic aliases, out-of-coverage coordinates and unsupported place search.\n");
            checking.tileset.updateInEditor = false;
            // Do not serialize downloaded geometry or request it during native export.
            checking.tileset.gameObject.SetActive(false);
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
            BuildApk();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            EditorApplication.update -= Tick;
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    [MenuItem("Tools/3D Map Sandbox/Domestic Online/Build APK")]
    public static void BuildApk()
    {
        var previousScenes = EditorBuildSettings.scenes;
        string previousProduct = PlayerSettings.productName;
        string previousId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        var runtime = new SerializedObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
            "Assets/Settings/SpatialAdapterRuntimeSettings.asset"));
        var previousDefault = runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue;
        bool previousEnabled = runtime.FindProperty("m_enableSpatialAdapter").boolValue;
        const string config = "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json";
        const string hidden = "Assets/GeoSandbox/Editor/GeoSandboxPicoConfig.json";
        bool moved = false;
        try
        {
            if (File.Exists(config))
            {
                string error = AssetDatabase.MoveAsset(config, hidden);
                if (error.Length > 0) throw new IOException(error);
                moved = true;
            }
            PlayerSettings.productName = "GeoSandbox Domestic Online";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.picoxr.geosandbox.domestic");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            runtime.FindProperty("m_enableSpatialAdapter").boolValue = true;
            runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                    "Packages/com.bytedance.pico.spatialadapter/Resources/Default Unconstrained Spatial Camera Configuration.asset");
            runtime.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { ScenePath }, locationPathName = ApkPath,
                target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development | BuildOptions.CleanBuildCache
            });
            File.WriteAllText("Logs/GeoSandbox-domestic-build-check.txt",
                report.summary.result + "; errors=" + report.summary.totalErrors + "; bytes=" + report.summary.totalSize);
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("国内在线 APK 构建失败。");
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
            if (moved && AssetDatabase.MoveAsset(hidden, config).Length > 0)
                Debug.LogError("原版配置恢复失败。");
            AssetDatabase.SaveAssets();
        }
    }
}
