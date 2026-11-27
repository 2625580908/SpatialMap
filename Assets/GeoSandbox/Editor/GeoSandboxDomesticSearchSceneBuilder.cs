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
using UnityEngine.Networking;
using UnityEngine.UI;

public static class GeoSandboxDomesticSearchSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/GeoSandboxNationalSearch.unity";
    public const string ApkPath = "Builds/GeoSandbox-PICO-Spatial-National-Search.apk";
    const string Prefix = "GeoSandbox-national-search";

    [MenuItem("Tools/3D Map Sandbox/National Geovis/Build and Verify")]
    public static void BuildAndVerify()
    {
        try
        {
            Directory.CreateDirectory("Logs");
            VerifyProtocol();
            if (!GeoSandboxDomesticConfig.TryLoad(out var config, out string error)) throw new Exception(error);
            if (!File.Exists(GeoSandboxDomesticSceneBuilder.ScenePath)) GeoSandboxDomesticSceneBuilder.Create();
            if (File.Exists(ScenePath)) AssetDatabase.DeleteAsset(ScenePath);
            if (!AssetDatabase.CopyAsset(GeoSandboxDomesticSceneBuilder.ScenePath, ScenePath))
                throw new Exception("全国搜索场景复制失败。");
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var app = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GeoSandboxController>(true)).Single();
            const string settingsPath = "Assets/GeoSandbox/GeoSandboxNationalSearchSettings.asset";
            if (File.Exists(settingsPath)) AssetDatabase.DeleteAsset(settingsPath);
            var settings = UnityEngine.Object.Instantiate(app.settings);
            settings.domesticAddressSearch = true;
            settings.initialPlace = config.initialPlace;
            settings.initialLatitude = config.initialLatitude;
            settings.initialLongitude = config.initialLongitude;
            settings.initialHeight = config.initialHeight;
            settings.domesticTilesetUrl = config.tilesetUrl;
            settings.domesticAttribution = config.attribution;
            settings.areaWidthMeters = config.areaWidthMeters;
            settings.googleMapsKey = settings.googleGeocodingKey = settings.cesiumIonToken = "";
            settings.autoSampleHeight = false;
            AssetDatabase.CreateAsset(settings, settingsPath);
            app.settings = settings;
            app.SetAreaWidth(settings.areaWidthMeters);
            app.name = "National Geovis 3D Sandbox";
            app.tileset.ionServer = null;
            app.tileset.tilesetSource = CesiumDataSource.FromUrl;
            app.tileset.url = config.tilesetUrl;
            app.tileset.ionAccessToken = "";
            app.tileset.ionAssetID = 0;
            app.tileset.gameObject.SetActive(false);
            var page = app.GetComponent<GeoSandboxPage>();
            page.font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Tripo/Resources/TripoSpatialFont.ttf");
            if (page.font == null) throw new Exception("中文字体缺失。");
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
                GeoSandboxSceneBuilder.CreateRasterText(text, index++, "Assets/GeoSandbox/Resources/NationalSearchRasterText");
            app.georeference.Initialize();
            string report = "PASS: numeric/string Tianditu responses; invalid responses rejected; standard tileset/error payload checks.\n" +
                "PASS: root and child token replacement; query preserved; external and HTTP hosts excluded; redirects disabled.\n";
            if (string.IsNullOrWhiteSpace(config.geovisToken))
            {
                foreach (string point in new[] { "39.9042,116.4074", "22.5431,114.0579", "43.8256,87.6168", "30.5728,104.0668" })
                {
                    app.Search(point);
                    GeoSandboxController.TryCoordinates(point, out double lat, out double lon);
                    if (Math.Abs(app.georeference.latitude - lat) > 1e-8 ||
                        Math.Abs(app.georeference.longitude - lon) > 1e-8 ||
                        app.IsConnected || app.tileset.gameObject.activeSelf || !app.Status.Contains("星图 Token") ||
                        app.tileset.url != config.tilesetUrl) throw new Exception("跨省定位或缺失 Token 防回退验证失败。");
                    app.Connect("", "");
                    if (app.IsConnected || app.tileset.gameObject.activeSelf) throw new Exception("缺失 Token 不应加载建筑。");
                }
                report += "PASS: Beijing, Shenzhen, Urumqi and Chengdu relocate without city bounds; missing Token blocks building loading and reload, with no sample fallback.\n";
            }
            if (string.IsNullOrWhiteSpace(config.tiandituKey))
            {
                app.Search("北京市海淀区莲花池西路28号");
                if (!app.Status.Contains("天地图服务 Key")) throw new Exception("缺失天地图 Key 提示失败。");
                report += "PASS: missing Tianditu Key has actionable status; no foreign geocoder fallback.\n";
            }
            app.CancelSearch();
            app.georeference.SetOriginLongitudeLatitudeHeight(config.initialLongitude, config.initialLatitude, config.initialHeight);
            settings.autoSampleHeight = true;
            app.tileset.updateInEditor = false;
            app.tileset.gameObject.SetActive(false);
            EditorUtility.SetDirty(settings);
            EditorSceneManager.SaveScene(scene, ScenePath);
            File.WriteAllText("Logs/" + Prefix + "-logic-check.txt", report +
                "NOT VERIFIED: authenticated live service, content decoding, service coverage and headset rendering.\n");
            AssetDatabase.SaveAssets();
            BuildApk();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            // Avoid echoing URLs or credentials from exceptions.
            Debug.LogError("[GeoSandboxNationalCheck] failed: " + e.GetType().Name);
            File.WriteAllText("Logs/" + Prefix + "-failure.txt", e.GetType().Name + "\n" + e.StackTrace);
            EditorApplication.Exit(1);
        }
    }

    static void VerifyProtocol()
    {
        foreach (string json in new[] {
            "{\"status\":\"0\",\"location\":{\"lat\":\"31.86\",\"lon\":\"117.29\"}}",
            "{\"status\":0,\"location\":{\"lat\":31.86,\"lon\":117.29}}" })
            if (!GeoSandboxDomesticConfig.TryLocation(json, out double lat, out double lon, out _) ||
                Math.Abs(lat - 31.86) > 1e-8 || Math.Abs(lon - 117.29) > 1e-8) throw new Exception("地址解析失败。");
        foreach (string json in new[] { "{}", "null", "{\"status\":\"101\"}", "{\"status\":0}",
            "{\"status\":0,\"location\":{\"lat\":\"NaN\",\"lon\":117}}",
            "{\"status\":0,\"location\":{\"lat\":91,\"lon\":117}}" })
            if (GeoSandboxDomesticConfig.TryLocation(json, out _, out _, out _)) throw new Exception("错误地址响应未拒绝。");
        if (!GeoSandboxController.IsStandardTileset("{\"asset\":{\"version\":\"1.1\"},\"root\":{\"boundingVolume\":{\"sphere\":[0,0,0,1]}}}"))
            throw new Exception("标准 tileset 检查失败。");
        foreach (string json in new[] { "{}", "null", "<html>error</html>", "{\"code\":401}", "{\"asset\":{\"version\":\"1.0\"}}" })
            if (GeoSandboxController.IsStandardTileset(json)) throw new Exception("错误服务响应未拒绝。");
        var config = new GeoSandboxDomesticConfig { geovisToken = "verification +/&?" };
        if (!config.Validate()) throw new Exception("全国模板配置无效。");
        using (var auth = new GeoSandboxGeovisAuth(config))
        {
            foreach (string path in new[] { "tileset.json", "sub/tileset.json", "sub/building.glb", "sub/building.b3dm" })
            {
                string url = "https://tiles.geovisearth.com/base/v1/whitemodel/earth/" + path + "?v=3&token=old";
                string actual = auth.Authenticate(url);
                if (!actual.Contains("v=3") || actual.Contains("token=old") ||
                    actual.Split(new[] { "token=" }, StringSplitOptions.None).Length != 2 ||
                    !actual.Contains(UnityWebRequest.EscapeURL(config.geovisToken))) throw new Exception("子瓦片鉴权失败。");
                using (var web = UnityWebRequest.Get(url))
                {
                    auth.Apply(web);
                    if (web.redirectLimit != 0 || web.url != actual) throw new Exception("请求鉴权回调失败。");
                }
            }
            foreach (string url in new[] { "https://example.com/tile.glb", "http://tiles.geovisearth.com/tile.glb",
                "https://tiles.geovisearth.com.example.com/tile.glb" })
                if (auth.Authenticate(url) != url) throw new Exception("Token 主机隔离失败。");
        }
    }

    static void BuildApk()
    {
        var product = PlayerSettings.productName;
        var id = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        var http = PlayerSettings.insecureHttpOption;
        var scenes = EditorBuildSettings.scenes;
        var runtime = new SerializedObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
            "Assets/Settings/SpatialAdapterRuntimeSettings.asset"));
        var previousCamera = runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue;
        bool previousEnabled = runtime.FindProperty("m_enableSpatialAdapter").boolValue;
        const string config = "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json";
        const string hidden = "Assets/GeoSandbox/Editor/GeoSandboxPicoConfig.json";
        bool moved = false;
        try
        {
            if (File.Exists(config))
            {
                if (AssetDatabase.MoveAsset(config, hidden).Length > 0) throw new Exception("原版凭证移出失败。");
                moved = true;
            }
            PlayerSettings.productName = "GeoSandbox National Search";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.picoxr.geosandbox.national.search");
            PlayerSettings.insecureHttpOption = InsecureHttpOption.NotAllowed;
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
            File.WriteAllText("Logs/" + Prefix + "-build-check.txt",
                result.summary.result + "; errors=" + result.summary.totalErrors + "; bytes=" + result.summary.totalSize);
            if (result.summary.result != BuildResult.Succeeded) throw new Exception("全国搜索 APK 构建失败。");
        }
        finally
        {
            PlayerSettings.productName = product;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, id);
            PlayerSettings.insecureHttpOption = http;
            EditorBuildSettings.scenes = scenes;
            runtime.Update();
            runtime.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue = previousCamera;
            runtime.FindProperty("m_enableSpatialAdapter").boolValue = previousEnabled;
            runtime.ApplyModifiedPropertiesWithoutUndo();
            if (moved && AssetDatabase.MoveAsset(hidden, config).Length > 0) Debug.LogError("原版配置恢复失败。");
            AssetDatabase.SaveAssets();
        }
    }
}
