using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using CesiumForUnity;
using GeoSandbox;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;

public static class GeoSandboxSearchSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/GeoSandboxSearch.unity";
    public const string ApkPath = "Builds/GeoSandbox-PICO-Spatial-Search.apk";
    static readonly string[] queries = { "Tokyo Station", "Eiffel Tower Paris" };
    static GeoSandboxController app;
    static GeoSandboxPicoConfig config;
    static UnityWebRequest web;
    static Task<CesiumSampleHeightResult> sample;
    static int city, phase;
    static double started;
    static bool hadSample;
    static string report = "";
    static bool verifyRelay;
    static double nextDiagnostic;

    public static void BuildAndVerify()
    {
        try
        {
            VerifyParser();
            if (!GeoSandboxPicoConfig.TryLoad(out config, out string error)) throw new Exception(error);
            GeoSandboxSceneBuilder.Create();
            GeoSandboxSceneBuilder.UpgradeSpatialScene();
            if (!AssetDatabase.CopyAsset(GeoSandboxSceneBuilder.ScenePath, ScenePath))
                throw new Exception("搜索版场景复制失败。");
            var scene = EditorSceneManager.OpenScene(ScenePath);
            app = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GeoSandboxController>(true)).Single();
            var settings = UnityEngine.Object.Instantiate(app.settings);
            settings.name = "GeoSandboxSearchSettings";
            settings.initialPlace = "Tokyo Station";
            settings.provider = GeoSandboxSettings.TileProvider.CesiumIon;
            settings.cesiumIonAssetId = config.cesiumIonAssetId;
            settings.cesiumIonToken = "";
            settings.initialHeight = 40;
            settings.autoSampleHeight = false;
            const string settingsPath = "Assets/GeoSandbox/GeoSandboxSearchSettings.asset";
            AssetDatabase.CreateAsset(settings, settingsPath);
            app.settings = settings;
            app.offline = null;
            app.name = "Searchable Online 3D Sandbox";
            app.GetComponent<GeoSandboxPage>().Rebuild();
            ConfigureCanvas();
            app.tileset.updateInEditor = true;
            app.georeference.Initialize();
            app.SetAreaWidth(settings.areaWidthMeters);
            app.Connect(config.cesiumIonToken, "");
            StartSearch();
            EditorApplication.update += Tick;
        }
        catch (Exception e)
        {
            Debug.LogError(e.GetType().Name + "\n" + e.StackTrace);
            Fail("搜索版初始化或解析校验失败。");
        }
    }

    static void ConfigureCanvas()
    {
        var page = app.GetComponent<GeoSandboxPage>();
        var canvas = page.GetComponentInChildren<UnityEngine.Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = app.viewCamera;
        var rect = canvas.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(720, 1020);
        rect.localScale = Vector3.one * .0012f;
        rect.localPosition = new Vector3(-.62f, .2f, .9f);
        var credit = new GameObject("Spatial Data Attribution", typeof(RectTransform), typeof(UnityEngine.UI.Text));
        credit.transform.SetParent(canvas.transform, false);
        var cr = credit.GetComponent<RectTransform>();
        cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0, 1);
        cr.anchoredPosition = new Vector2(24, -884);
        cr.sizeDelta = new Vector2(672, 76);
        var text = credit.GetComponent<UnityEngine.UI.Text>();
        text.font = page.font; text.fontSize = 18; text.raycastTarget = false;
        app.GetComponent<GeoSandboxSpatialCredits>().label = text;
        Canvas.ForceUpdateCanvases();
        int index = 0;
        foreach (var label in canvas.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            GeoSandboxSceneBuilder.CreateRasterText(label, index++, "Assets/GeoSandbox/Resources/SearchRasterText");
        var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/GeoSandbox/Resources/GeoSandboxSpatialLogo.mat");
        foreach (var image in canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>(true)) image.material = material;
    }

    static void StartSearch()
    {
        web = UnityWebRequest.Get("https://api.cesium.com/v1/geocode/search?text=" +
            UnityWebRequest.EscapeURL(queries[city]) + "&geocoder=google&access_token=" +
            UnityWebRequest.EscapeURL(config.cesiumIonToken));
        web.timeout = 30;
        web.SendWebRequest();
        phase = 0; started = EditorApplication.timeSinceStartup;
    }

    static void Tick()
    {
        try
        {
            EditorApplication.QueuePlayerLoopUpdate();
            double elapsed = EditorApplication.timeSinceStartup - started;
            if (phase == 0)
            {
                if (!web.isDone) return;
                if (web.result != UnityWebRequest.Result.Success)
                    throw new Exception("地点搜索 HTTP " + web.responseCode);
                if (!GeoSandboxController.TryIonLocation(web.downloadHandler.text, out double lat, out double lon,
                    out string label, out string error)) throw new Exception(error);
                if (city == 0 && (Math.Abs(lat - 35.68) > .1 || Math.Abs(lon - 139.76) > .1) ||
                    city == 1 && (Math.Abs(lat - 48.85) > .1 || Math.Abs(lon - 2.29) > .1))
                    throw new Exception("真实地址解析位置错误。");
                web.Dispose(); web = null;
                app.Search(lat.ToString("R", CultureInfo.InvariantCulture) + "," + lon.ToString("R", CultureInfo.InvariantCulture));
                if (Math.Abs(app.georeference.latitude - lat) > 1e-8 || Math.Abs(app.georeference.longitude - lon) > 1e-8)
                    throw new Exception("地址没有移动地图原点。");
                sample = app.tileset.SampleHeightMostDetailed(new double3(lon, lat, 40));
                started = EditorApplication.timeSinceStartup; phase = 1; hadSample = false;
                nextDiagnostic = started + 15;
                report += queries[city] + ": " + lat.ToString("F6", CultureInfo.InvariantCulture) + ", " +
                    lon.ToString("F6", CultureInfo.InvariantCulture) + "\n";
                Debug.Log("[GeoSandboxSearchCheck] Located city=" + city + " coordinates=" + lat + "," + lon);
                return;
            }
            if (!hadSample && sample.IsCompleted)
            {
                hadSample = true;
                if (!sample.IsFaulted && !sample.IsCanceled && sample.Result.sampleSuccess.Length > 0 &&
                    sample.Result.sampleSuccess[0])
                    app.AdjustHeight((float)(sample.Result.longitudeLatitudeHeightPositions[0].z - 40));
            }
            Shader.SetGlobalMatrix("_GeoSandboxWorldToLocal", app.sandboxContainer.worldToLocalMatrix);
            Shader.SetGlobalFloat("_GeoSandboxHalfWidth", app.AreaWidth / 2);
            app.viewCamera.Render();
            var meshes = app.tileset.GetComponentsInChildren<MeshFilter>()
                .Where(m => m.sharedMesh != null && m.sharedMesh.vertexCount > 0).ToArray();
            if (verifyRelay && EditorApplication.timeSinceStartup >= nextDiagnostic)
            {
                nextDiagnostic = EditorApplication.timeSinceStartup + 15;
                Debug.Log("[GeoSandboxRelayCheck] visible=" + meshes.Length +
                    " decoded=" + app.tileset.GetComponentsInChildren<MeshFilter>(true).Length +
                    " progress=" + app.tileset.ComputeLoadProgress().ToString("F1") +
                    " height=" + app.georeference.height.ToString("F2") +
                    " tileActive=" + app.tileset.gameObject.activeInHierarchy);
            }
            if (elapsed < 15 || meshes.Length == 0)
            {
                if (elapsed > 150) throw new Exception("地点真实 3D 网格加载超时。");
                return;
            }
            report += "Live meshes=" + meshes.Length + "; vertices=" + meshes.Sum(m => m.sharedMesh.vertexCount) + "\n";
            GeoSandboxPreviewCheck.RenderPreview(app, true, "Logs/GeoSandbox-search-city-" + city + ".png");
            Debug.Log("[GeoSandboxSearchCheck] PASS city=" + city + " meshes=" + meshes.Length);
            if (++city < queries.Length) { StartSearch(); return; }
            EditorApplication.update -= Tick;
            // Restore the startup city and keep downloaded tiles out of the exported scene.
            app.Search("35.681236,139.767125");
            app.settings.autoSampleHeight = true;
            app.tileset.updateInEditor = false;
            app.tileset.gameObject.SetActive(false);
            app.tileset.ionAccessToken = "";
            if (verifyRelay)
            {
                app.tileset.ionServer = CesiumIonServer.defaultServer;
                report += "Transport=USB relay; live Cesium loader and two different cities verified.\n";
            }
            EditorUtility.SetDirty(app.settings);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/GeoSandbox-search-live-check.txt", report);
            BuildApk();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError(e.GetType().Name + "\n" + e.StackTrace);
            Fail("搜索或真实瓦片校验失败，phase=" + phase + " city=" + city);
        }
    }

    static void VerifyParser()
    {
        VerifyHeightSampling();
        string[] valid = {
            "{\"features\":[{\"bbox\":[139.763222,35.67735,139.7691484,35.6835733]}]}",
            "{\"features\":[{\"geometry\":{\"type\":\"Point\",\"coordinates\":[2.2945,48.8584]}}]}",
            "{\"features\":[{\"bbox\":[170,-10,-170,10]}]}"
        };
        double[] expectedLat = { 35.68046165, 48.8584, 0 };
        double[] expectedLon = { 139.7661852, 2.2945, 180 };
        for (int i = 0; i < valid.Length; ++i)
            if (!GeoSandboxController.TryIonLocation(valid[i], out double lat, out double lon, out _, out _) ||
                Math.Abs(lat - expectedLat[i]) > 1e-8 || Math.Abs(lon - expectedLon[i]) > 1e-8)
                throw new Exception("地点解析校验失败。");
        foreach (string json in new[] { "{}", "{\"features\":[]}", "{\"features\":[null]}",
            "{\"features\":[{\"bbox\":[0,95,1,96]}]}", "{\"features\":[{\"bbox\":[0,10,1,-10]}]}" })
            if (GeoSandboxController.TryIonLocation(json, out _, out _, out _, out _))
                throw new Exception("无效地点未拒绝。");
        Debug.Log("[GeoSandboxSearchCheck] PASS bbox, Point, antimeridian and invalid responses.");
    }

    static void VerifyHeightSampling()
    {
        var a = new Vector3(-2, 8, -2);
        var b = new Vector3(2, 12, -2);
        var c = new Vector3(0, 10, 2);
        if (!GeoSandboxHeightSampler.TryTriangleHeight(a, b, c, out float normal) ||
            !GeoSandboxHeightSampler.TryTriangleHeight(c, b, a, out float reversed) ||
            Math.Abs(normal - 10) > 1e-5 || Math.Abs(reversed - 10) > 1e-5 ||
            GeoSandboxHeightSampler.TryTriangleHeight(a + Vector3.right * 20,
                b + Vector3.right * 20, c + Vector3.right * 20, out _) ||
            GeoSandboxHeightSampler.TryTriangleHeight(Vector3.zero, Vector3.up, Vector3.up * 2, out _))
            throw new Exception("本地地表高度交点校验失败。");
        if (!GeoSandboxHeightSampler.BoundsCoverOrigin(Vector3.zero, Vector3.left * 2,
            Vector3.up, Vector3.back * 2) || GeoSandboxHeightSampler.BoundsCoverOrigin(
                Vector3.right * 10, Vector3.left * 2, Vector3.up, Vector3.back * 2))
            throw new Exception("镜像网格高度采样边界校验失败。");
        Debug.Log("[GeoSandboxHeightCheck] PASS sloped surface, reversed triangles, outside and degenerate geometry, mirrored bounds.");
    }

    public static void VerifyHeightFixturesAndExit()
    {
        GameObject root = null;
        Mesh mesh = null;
        try
        {
            VerifyHeightSampling();
            root = new GameObject("Height Calibration Verification");
            root.transform.SetPositionAndRotation(new Vector3(8, -2, 5), Quaternion.Euler(0, 35, 0));
            root.transform.localScale = Vector3.one * .0006f;
            var tileRoot = new GameObject("Disabled Fixture Tileset");
            tileRoot.SetActive(false);
            tileRoot.transform.SetParent(root.transform, false);
            var fixture = tileRoot.AddComponent<Cesium3DTileset>();
            fixture.enabled = false;
            fixture.updateInEditor = false;
            tileRoot.SetActive(true);
            mesh = new Mesh {
                vertices = new[] { new Vector3(-2, 12, -2), new Vector3(2, 12, -2), new Vector3(0, 12, 2) },
                triangles = new[] { 0, 1, 2 }
            };
            mesh.RecalculateBounds();
            foreach (var position in new[] { Vector3.zero, Vector3.up * 8, new Vector3(20, 100, 0) })
            {
                var surface = new GameObject("Real Mesh Fixture", typeof(MeshFilter), typeof(MeshRenderer));
                surface.transform.SetParent(tileRoot.transform, false);
                surface.transform.localPosition = position;
                surface.transform.localScale = new Vector3(1, 1, -1);
                surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            }
            float? height = null;
            var sampler = new GeoSandboxHeightSampler();
            var scan = sampler.Sample(fixture, root.transform, value => height = value);
            while (scan.MoveNext()) { }
            if (!height.HasValue || Math.Abs(height.Value - 20) > .01f)
                throw new Exception("本地采样没有正确处理重叠、镜像、缩放网格与范围外表面。");
            foreach (var renderer in tileRoot.GetComponentsInChildren<MeshRenderer>()) renderer.enabled = false;
            scan = sampler.Sample(fixture, root.transform, value => height = value);
            while (scan.MoveNext()) { }
            if (height.HasValue) throw new Exception("未显示的瓦片不应被用于校准。");
            File.WriteAllText("Logs/GeoSandbox-height-fixture-check.txt",
                "PASS: transformed and mirrored decoded meshes, highest surface=20m, outside geometry ignored, no visible surface returns no height.\n");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError(e.GetType().Name + "\n" + e.StackTrace);
            EditorApplication.Exit(1);
        }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
        }
    }

    public static void RebuildSearchApk()
    {
        try
        {
            VerifyParser();
            if (!GeoSandboxPicoConfig.TryLoad(out _, out string error)) throw new Exception(error);
            var scene = EditorSceneManager.OpenScene(ScenePath);
            app = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GeoSandboxController>(true)).Single();
            if (app.settings.provider != GeoSandboxSettings.TileProvider.CesiumIon)
                throw new Exception("搜索版数据源错误。");
            var page = app.GetComponent<GeoSandboxPage>();
            page.font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Tripo/Resources/TripoSpatialFont.ttf");
            if (page.font == null) throw new Exception("中文显示字体缺失。");
            foreach (var text in page.GetComponentsInChildren<UnityEngine.UI.Text>(true)) text.font = page.font;
            app.settings.autoSampleHeight = true;
            app.tileset.gameObject.SetActive(false);
            app.tileset.updateInEditor = false;
            app.tileset.ionAccessToken = "";
            app.georeference.SetOriginLongitudeLatitudeHeight(app.settings.initialLongitude,
                app.settings.initialLatitude, app.settings.initialHeight);
            EditorUtility.SetDirty(app.settings);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            BuildApk();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError(e.GetType().Name + "\n" + e.StackTrace);
            Fail("更新搜索版 APK 失败。");
        }
    }

    public static void VerifyRelayAndBuild()
    {
        try
        {
            VerifyParser();
            if (!GeoSandboxPicoConfig.TryLoad(out config, out string error)) throw new Exception(error);
            var scene = EditorSceneManager.OpenScene(ScenePath);
            app = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GeoSandboxController>(true)).Single();
            var server = ScriptableObject.CreateInstance<CesiumIonServer>();
            server.apiUrl = "http://127.0.0.1:8765/ion/";
            app.tileset.ionServer = server;
            // Tick owns this editor check's height sample; avoid a second runtime calibration.
            app.settings.autoSampleHeight = false;
            app.tileset.updateInEditor = true;
            app.georeference.Initialize();
            app.SetAreaWidth(app.settings.areaWidthMeters);
            app.Connect(config.cesiumIonToken, "");
            city = 0;
            report = "";
            verifyRelay = true;
            StartSearch();
            EditorApplication.update += Tick;
        }
        catch (Exception e)
        {
            Debug.LogError(e.GetType().Name + "\n" + e.StackTrace);
            Fail("电脑转发真实瓦片校验初始化失败。");
        }
    }

    static void BuildApk()
    {
        var scenes = EditorBuildSettings.scenes;
        var product = PlayerSettings.productName;
        var id = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        var insecureHttp = PlayerSettings.insecureHttpOption;
        var runtime = new SerializedObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
            "Assets/Settings/SpatialAdapterRuntimeSettings.asset"));
        var previousCamera = runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue;
        try
        {
            PlayerSettings.productName = "GeoSandbox Search Online";
            // adb reverse reaches only the local relay, which performs upstream HTTPS.
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.picoxr.geosandbox.search");
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
            runtime.FindProperty("m_enableSpatialAdapter").boolValue = true;
            runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                    "Packages/com.bytedance.pico.spatialadapter/Resources/Default Unconstrained Spatial Camera Configuration.asset");
            runtime.ApplyModifiedPropertiesWithoutUndo();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { ScenePath }, locationPathName = ApkPath, target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android, options = BuildOptions.Development
            });
            File.WriteAllText("Logs/GeoSandbox-search-build-check.txt", result.summary.result +
                "; errors=" + result.summary.totalErrors + "; bytes=" + result.summary.totalSize);
            if (result.summary.result != BuildResult.Succeeded) throw new Exception("搜索版构建失败。");
        }
        finally
        {
            PlayerSettings.productName = product;
            PlayerSettings.insecureHttpOption = insecureHttp;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, id);
            EditorBuildSettings.scenes = scenes;
            runtime.Update();
            runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue = previousCamera;
            runtime.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
    }

    static void Fail(string error)
    {
        EditorApplication.update -= Tick;
        web?.Dispose();
        Debug.LogError("[GeoSandboxSearchCheck] " + error);
        EditorApplication.Exit(1);
    }
}
