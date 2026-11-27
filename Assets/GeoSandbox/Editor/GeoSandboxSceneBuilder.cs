using System;
using System.IO;
using CesiumForUnity;
using GeoSandbox;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using TripoUnity;
using System.Linq;
using System.Collections.Generic;

[InitializeOnLoad]
public static class GeoSandboxSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/GeoSandbox.unity";
    public const string SettingsPath = "Assets/GeoSandbox/GeoSandboxSettings.asset";
    public const string ApkPath = "Builds/GeoSandbox-PICO-Spatial.apk";
    const string SpatialVersion = "GeoSandbox.Spatial.RasterText.v6d";

    static GeoSandboxSceneBuilder()
    {
        if (!Application.isBatchMode) EditorApplication.delayCall += Install;
    }
    static void Install()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode ||
            BuildPipeline.isBuildingPlayer)
        { EditorApplication.delayCall += Install; return; }
        if (SessionState.GetBool(SpatialVersion, false)) return;
        try
        {
            Create();
            UpgradeSpatialScene();
            SessionState.SetBool(SpatialVersion, true);
            RenderEditorPreview();
        }
        catch (Exception e) { Debug.LogException(e); }
    }

    [MenuItem("Tools/3D Map Sandbox/PICO Spatial/Configure Scene")]
    public static void UpgradeSpatialScene()
    {
        var previous = SceneManager.GetActiveScene();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var app = Find<GeoSandboxController>(scene);
            if (app == null) throw new InvalidOperationException("地图场景缺少控制器。");
            SceneManager.SetActiveScene(scene);
            var cameraPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Packages/com.bytedance.pico.xr/BuildingBlocks/Prefabs/Spatial Camera For Stage Space.prefab");
            if (cameraPrefab == null) throw new InvalidOperationException("缺少 PICO Stage SpatialCamera。");
            GameObject spatialObject = null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.name.StartsWith("PICO Spatial Camera - GeoSandbox")) spatialObject = root;
            if (spatialObject == null)
                spatialObject = (GameObject)PrefabUtility.InstantiatePrefab(cameraPrefab, scene);
            spatialObject.name = "PICO Spatial Camera - GeoSandbox Unconstrained";
            spatialObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Component spatialCamera = null;
            foreach (var component in spatialObject.GetComponents<Component>())
                if (component != null && component.GetType().Name == "SpatialCamera") spatialCamera = component;
            if (spatialCamera == null) throw new InvalidOperationException("SpatialCamera 组件缺失。");
            var serialized = new SerializedObject(spatialCamera);
            var outputConfiguration = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                "Packages/com.bytedance.pico.spatialadapter/Resources/Default Unconstrained Spatial Camera Configuration.asset");
            if (outputConfiguration == null) throw new InvalidOperationException("缺少无边界空间输出配置。");
            serialized.FindProperty("OutputConfiguration").objectReferenceValue = outputConfiguration;
            serialized.FindProperty("OpenWindowOnLoad").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            app.placementRoot.localPosition = new Vector3(.82f, -.3f, -.25f);
            var camera = app.viewCamera;
            camera.gameObject.name = "Spatial UI Projection and Cesium LOD Camera";
            camera.rect = new Rect(0, 0, 1, 1);
            camera.transform.position = new Vector3(0, .65f, -3.6f);
            camera.transform.LookAt(new Vector3(0, .1f, .3f));
            camera.fieldOfView = 38;
            if (camera.GetComponent<TripoSpatialPreviewCamera>() == null)
                camera.gameObject.AddComponent<TripoSpatialPreviewCamera>();
            var cameraManager = CesiumCameraManager.GetOrCreate(app.georeference.gameObject);
            cameraManager.useMainCamera = false;
            cameraManager.useSceneViewCameraInEditor = false;
            cameraManager.additionalCameras.Clear();
            cameraManager.additionalCameras.Add(camera); // Disabled camera still drives Cesium LOD on device.

            var page = app.GetComponent<GeoSandboxPage>();
            page.spatialMode = true;
            page.Rebuild();
            var canvas = page.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var rect = canvas.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(720, 1020);
            rect.localScale = Vector3.one * .0012f;
            rect.localPosition = new Vector3(-.62f, .2f, .9f);
            if (app.GetComponent<TripoFilePicker>() == null) app.gameObject.AddComponent<TripoFilePicker>();
            var events = Find<EventSystem>(scene);
            if (events == null) events = new GameObject("Geo Sandbox Spatial EventSystem").AddComponent<EventSystem>();
            if (events.GetComponent<TripoSpatialInput>() == null)
                events.gameObject.AddComponent<TripoSpatialInput>();
            events.GetComponent<TripoSpatialInput>().eventCamera = camera;
            foreach (var module in events.GetComponents<BaseInputModule>())
                module.enabled = module is TripoSpatialInput ? !Application.isEditor : Application.isEditor;

            var creditsObject = new GameObject("Spatial Data Attribution", typeof(RectTransform), typeof(Text));
            creditsObject.transform.SetParent(canvas.transform, false);
            var creditsRect = creditsObject.GetComponent<RectTransform>();
            creditsRect.anchorMin = creditsRect.anchorMax = creditsRect.pivot = new Vector2(0, 1);
            creditsRect.anchoredPosition = new Vector2(24, -884);
            creditsRect.sizeDelta = new Vector2(672, 76);
            var creditsText = creditsObject.GetComponent<Text>();
            creditsText.font = page.font; creditsText.fontSize = 18;
            creditsText.color = new Color(.7f, .8f, .85f);
            creditsText.supportRichText = false; creditsText.raycastTarget = false;
            var creditsBridge = app.GetComponent<GeoSandboxSpatialCredits>();
            if (creditsBridge == null) creditsBridge = app.gameObject.AddComponent<GeoSandboxSpatialCredits>();
            creditsBridge.label = creditsText;

            var bridge = app.GetComponent<GeoSandboxSpatialTiles>();
            if (bridge == null) bridge = app.gameObject.AddComponent<GeoSandboxSpatialTiles>();
            bridge.sandbox = app;
            bridge.piecePrefab = CreateSpatialPiece();
            if (bridge.exportedSeed == null)
            {
                var seed = (GameObject)PrefabUtility.InstantiatePrefab(bridge.piecePrefab, scene);
                seed.name = "Exported Spatial Map Mesh Seed";
                seed.transform.position = new Vector3(.82f, -.335f, -.25f);
                seed.transform.localScale = new Vector3(.1f, .005f, .1f);
                bridge.exportedSeed = seed.transform;
            }
            Canvas.ForceUpdateCanvases();
            int textIndex = 0;
            foreach (var text in canvas.GetComponentsInChildren<Text>(true))
            {
                CreateRasterText(text, textIndex++);
            }
            const string logoMaterialPath = "Assets/GeoSandbox/Resources/GeoSandboxSpatialLogo.mat";
            var logoMaterial = AssetDatabase.LoadAssetAtPath<Material>(logoMaterialPath);
            if (logoMaterial == null)
            {
                logoMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                logoMaterial.mainTexture = page.googleMapsLogo;
                AssetDatabase.CreateAsset(logoMaterial, logoMaterialPath);
            }
            foreach (var image in canvas.GetComponentsInChildren<RawImage>(true)) image.material = logoMaterial;
            VerifySpatialScene(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
                .Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath)
                    .Select(s => new EditorBuildSettingsScene(s.path, false))).ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("GeoSandbox 已配置为 PICO 无边界空间场景，使用单个紧凑控制面板。");
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(scene, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }

    static void VerifySpatialScene(Scene scene)
    {
        var app = Find<GeoSandboxController>(scene);
        var page = app.GetComponent<GeoSandboxPage>();
        var canvas = page.GetComponentInChildren<Canvas>();
        var inputs = canvas.GetComponentsInChildren<InputField>(true);
        if (canvas.renderMode != RenderMode.WorldSpace || inputs.Length != 1 ||
            inputs[0].contentType == InputField.ContentType.Password ||
            app.GetComponent<GeoSandboxSpatialTiles>()?.piecePrefab == null ||
            app.GetComponent<GeoSandboxSpatialCredits>()?.label == null)
            throw new InvalidOperationException("空间场景引用或无凭证输入界面校验失败。");
        var cameras = scene.GetRootGameObjects().Where(root => root.name.StartsWith("PICO Spatial Camera - GeoSandbox")).ToArray();
        if (cameras.Length != 1)
            throw new InvalidOperationException("空间场景需要且只能有一个 PICO 无边界 SpatialCamera。");
        var nativeCamera = cameras[0].GetComponents<Component>().First(component => component.GetType().Name == "SpatialCamera");
        var cameraConfig = new SerializedObject(nativeCamera).FindProperty("OutputConfiguration").objectReferenceValue;
        if (cameraConfig == null || new SerializedObject(cameraConfig).FindProperty("mode").intValue != 1)
            throw new InvalidOperationException("空间相机尚未切换到 Unconstrained 输出模式。");
        if (canvas.GetComponentsInChildren<Text>(true).Any(text => text.GetComponent<GeoSandboxRasterText>()?.display == null))
            throw new InvalidOperationException("空间界面有文字尚未接入固定尺寸文字贴图。");
        // A triangle crossing the tray must preserve geometry inside all four clip planes.
        var polygon = new List<GeoSandboxMeshClipper.Vertex>
        {
            new GeoSandboxMeshClipper.Vertex { position = new Vector3(-2, 3, 0), uv = new Vector2(0, 0) },
            new GeoSandboxMeshClipper.Vertex { position = new Vector3(2, 3, 0), uv = new Vector2(1, 0) },
            new GeoSandboxMeshClipper.Vertex { position = new Vector3(0, 3, 2), uv = new Vector2(.5f, 1) }
        };
        GeoSandboxMeshClipper.ClipPolygon(polygon, new List<GeoSandboxMeshClipper.Vertex>(), 1);
        if (polygon.Count < 3 || polygon.Any(vertex => Mathf.Abs(vertex.position.x) > 1.001f ||
            Mathf.Abs(vertex.position.z) > 1.001f || Mathf.Abs(vertex.position.y - 3) > .001f ||
            vertex.uv.x < 0 || vertex.uv.x > 1 || vertex.uv.y < 0 || vertex.uv.y > 1))
            throw new InvalidOperationException("空间沙盘裁剪几何或贴图坐标校验失败。");
    }

    public static GameObject CreateSpatialPiece()
    {
        const string path = "Assets/GeoSandbox/Resources/GeoSandboxSpatialPiece.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var material = prefab != null ? prefab.GetComponent<MeshRenderer>().sharedMaterial
            : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        // Photogrammetry is a surface mesh. Preserve surfaces from either viewing side.
        material.SetFloat("_Cull", (float)CullMode.Off);
        material.SetFloat("_Surface", 0);
        material.SetFloat("_AlphaClip", 0);
        material.SetFloat("_ZWrite", 1);
        material.SetFloat("_SrcBlend", (float)BlendMode.One);
        material.SetFloat("_DstBlend", (float)BlendMode.Zero);
        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHATEST_ON");
        material.SetOverrideTag("RenderType", "Opaque");
        material.renderQueue = (int)RenderQueue.Geometry;
        EditorUtility.SetDirty(material);
        if (prefab != null) return prefab;
        material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Tripo/Resources/TripoSpatialWhite.asset");
        AssetDatabase.CreateAsset(material, "Assets/GeoSandbox/Resources/GeoSandboxSpatialSurface.mat");
        var seed = GameObject.CreatePrimitive(PrimitiveType.Cube);
        seed.name = "GeoSandbox Spatial Piece";
        UnityEngine.Object.DestroyImmediate(seed.GetComponent<Collider>());
        seed.GetComponent<MeshRenderer>().sharedMaterial = material;
        var result = PrefabUtility.SaveAsPrefabAsset(seed, path);
        UnityEngine.Object.DestroyImmediate(seed);
        return result;
    }

    public static void CreateRasterText(Text text, int index, string folder = "Assets/GeoSandbox/Resources/RasterText")
    {
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder("Assets/GeoSandbox/Resources", Path.GetFileName(folder));
        string texturePath = folder + "/Text" + index + ".png";
        var baked = GeoSandboxRasterText.Bake(text);
        File.WriteAllBytes(texturePath, baked.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(baked);
        AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false; importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp; importer.SaveAndReimport();
        string materialPath = folder + "/Text" + index + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.SetFloat("_Surface", 1); material.SetFloat("_Blend", 0);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0); material.SetFloat("_Cull", 0);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
        material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        EditorUtility.SetDirty(material);
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Spatial Raster Text";
        UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
        quad.transform.SetParent(text.transform, false);
        var rect = text.rectTransform.rect;
        quad.transform.localPosition = new Vector3(rect.center.x, rect.center.y, -1.5f);
        quad.transform.localScale = new Vector3(rect.width, rect.height, 1);
        var renderer = quad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.enabled = false; // Export scope enables the quad, editor preview uses UGUI.
        text.gameObject.AddComponent<GeoSandboxRasterText>().display = renderer;
    }

    [MenuItem("Tools/3D Map Sandbox/PICO Spatial/Build APK")]
    public static void BuildSpatialApk()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
        { EditorApplication.delayCall += BuildSpatialApk; return; }
        if (!GeoSandboxPicoConfig.TryLoad(out var config, out string error))
            throw new InvalidOperationException(error);
        if (string.IsNullOrEmpty(config.cesiumIonToken))
            throw new InvalidOperationException("请先在配置文件填写 cesiumIonToken。");
        Create();
        UpgradeSpatialScene();
        PlayerSettings.productName = "GeoSandbox Spatial";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.picoxr.geosandbox");
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)config.pico.minSdkVersion;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        var defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
        if (!(";"+defines+";").Contains(";PICO_MS_SDK;"))
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, defines + ";PICO_MS_SDK");
        var runtime = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/Settings/SpatialAdapterRuntimeSettings.asset");
        var runtimeSettings = new SerializedObject(runtime);
        var defaultCameraProperty = runtimeSettings.FindProperty("m_defaultSpatialCameraConfiguration");
        var previousDefaultCamera = defaultCameraProperty.objectReferenceValue;
        defaultCameraProperty.objectReferenceValue = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
            "Packages/com.bytedance.pico.spatialadapter/Resources/Default Unconstrained Spatial Camera Configuration.asset");
        runtimeSettings.FindProperty("m_enableSpatialAdapter").boolValue = true;
        runtimeSettings.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        BuildReport report;
        try
        {
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath }, locationPathName = ApkPath,
                target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.Development
            });
        }
        finally
        {
            // The map APK receives Stage manifest metadata; other scenes retain their own defaults.
            runtimeSettings.Update();
            runtimeSettings.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue = previousDefaultCamera;
            runtimeSettings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
        Debug.Log("GeoSandbox PICO Spatial build: " + report.summary.result +
            ", errors: " + report.summary.totalErrors + ", bytes: " + report.summary.totalSize);
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("GeoSandbox 空间 APK 构建失败，请查看 Unity Console。");
    }

    [MenuItem("Tools/3D Map Sandbox/Create Scene")]
    public static void Create()
    {
        if (File.Exists(ScenePath))
        { Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath); return; }
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            var settings = AssetDatabase.LoadAssetAtPath<GeoSandboxSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<GeoSandboxSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            var root = new GameObject("Realtime 3D Map Sandbox");
            var app = root.AddComponent<GeoSandboxController>();
            app.settings = settings;
            app.placementRoot = Child(root.transform, "Tabletop Placement Root");
            app.placementRoot.localPosition = new Vector3(0, .75f, 0);
            app.rotationRoot = Child(app.placementRoot, "Sandbox Rotation");
            app.sandboxContainer = Child(app.rotationRoot, "Sandbox Container - Real World To Tabletop");
            app.sandboxContainer.localScale = Vector3.one * (settings.tabletopWidthMeters / settings.areaWidthMeters);
            var geo = Child(app.sandboxContainer, "Cesium Georeference");
            app.georeference = geo.gameObject.AddComponent<CesiumGeoreference>();
            app.georeference.SetOriginLongitudeLatitudeHeight(settings.initialLongitude, settings.initialLatitude, settings.initialHeight);
            var tileRoot = Child(geo, "Google Photorealistic 3D Tiles - Connect To Load");
            tileRoot.gameObject.SetActive(false);
            app.tileset = tileRoot.gameObject.AddComponent<Cesium3DTileset>();
            app.tileset.tilesetSource = CesiumDataSource.FromUrl;
            app.tileset.url = ""; // Empty until the user connects; no network or credentials in the scene.
            app.tileset.updateInEditor = false;
            app.tileset.showCreditsOnScreen = true;
            app.tileset.createPhysicsMeshes = false;
            var excluder = tileRoot.gameObject.AddComponent<GeoSandboxTileExcluder>();
            excluder.sandbox = app;
            var shader = Shader.Find("GeoSandbox/Photorealistic Clipped Tiles");
            if (shader == null) throw new InvalidOperationException("缺少沙盘裁剪 Shader。");
            const string materialPath = "Assets/GeoSandbox/GeoSandboxTiles.mat";
            app.clippedTileMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (app.clippedTileMaterial == null)
            {
                app.clippedTileMaterial = new Material(shader);
                AssetDatabase.CreateAsset(app.clippedTileMaterial, materialPath);
            }
            app.tileset.opaqueMaterial = app.clippedTileMaterial;
            var surface = MakeMaterial("GeoSandboxBase", new Color(.045f, .095f, .125f));
            var rim = MakeMaterial("GeoSandboxRim", new Color(.12f, .6f, .55f));
            float w = settings.tabletopWidthMeters;
            Cube(app.rotationRoot, "Tabletop Base", new Vector3(0, -.027f, 0), new Vector3(w, .05f, w), surface);
            Cube(app.rotationRoot, "North Frame", new Vector3(0, -.001f, w / 2), new Vector3(w + .04f, .015f, .018f), rim);
            Cube(app.rotationRoot, "South Frame", new Vector3(0, -.001f, -w / 2), new Vector3(w + .04f, .015f, .018f), rim);
            Cube(app.rotationRoot, "East Frame", new Vector3(w / 2, -.001f, 0), new Vector3(.018f, .015f, w), rim);
            Cube(app.rotationRoot, "West Frame", new Vector3(-w / 2, -.001f, 0), new Vector3(.018f, .015f, w), rim);
            // Grid is a coordinate reference on the EMPTY tray, not invented map content.
            for (int i = -4; i <= 4; i++)
            {
                float p = i * w / 10;
                Cube(app.rotationRoot, "Tray Grid X", new Vector3(p, -.001f, 0), new Vector3(.001f, .002f, w), rim);
                Cube(app.rotationRoot, "Tray Grid Z", new Vector3(0, -.001f, p), new Vector3(w, .002f, .001f), rim);
            }
            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.018f, .031f, .05f);
            camera.nearClipPlane = .01f; camera.farClipPlane = 30; camera.fieldOfView = 42;
            camera.rect = new Rect(.32f, .20f, .68f, .63f);
            camera.transform.position = new Vector3(.55f, 2.4f, -2.2f);
            camera.transform.LookAt(app.placementRoot.position);
            app.viewCamera = camera;
            var orbit = cameraObject.AddComponent<GeoSandboxOrbit>();
            orbit.sandbox = app; orbit.target = app.placementRoot;
            var light = new GameObject("Sandbox Light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.1f;
            light.transform.rotation = Quaternion.Euler(45, -25, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.45f, .5f, .55f);
            var page = root.AddComponent<GeoSandboxPage>();
            page.sandbox = app;
            page.font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Tripo/Resources/TripoSpatialFont.ttf");
            page.googleMapsLogo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/GeoSandbox/GoogleMapsLogo.png");
            page.Build();
            CesiumCreditSystem.GetDefaultCreditSystem();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("Created independent map sandbox scene: " + ScenePath);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        }
    }

    [MenuItem("Tools/3D Map Sandbox/Open Scene")]
    public static void Open()
    {
        Create();
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath);
    }

    [MenuItem("Tools/3D Map Sandbox/Render Preview")]
    public static void RenderEditorPreview()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var app = Find<GeoSandboxController>(scene);
            GeoSandboxPreviewCheck.RenderPreview(app, true);
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    // Run from Unity -batchmode -executeMethod GeoSandboxSceneBuilder.CreateAndVerify.
    public static void CreateAndVerify()
    {
        Create();
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var app = Find<GeoSandboxController>(scene);
            if (app == null || app.settings == null || app.tileset == null || app.georeference == null ||
                app.clippedTileMaterial == null || app.viewCamera == null || app.rotationRoot == null)
                throw new InvalidOperationException("沙盘场景引用不完整。");
            if (!GeoSandboxController.TryCoordinates("35.681236,139.767125", out var lat, out var lon) ||
                lat != 35.681236 || lon != 139.767125 ||
                GeoSandboxController.TryCoordinates("91,0", out _, out _) ||
                GeoSandboxController.TryCoordinates("NaN,0", out _, out _))
                throw new InvalidOperationException("坐标输入校验失败。");
            if (ShaderUtil.ShaderHasError(app.clippedTileMaterial.shader))
                throw new InvalidOperationException("沙盘 Shader 编译错误。");
            File.WriteAllText("Logs/GeoSandbox-check.txt",
                "PASS: Unity compilation, scene references, coordinates, clipped tile shader.\n" +
                "Network rendering pending user Google API key / Cesium token.\n" +
                "Scene: " + ScenePath + "\nCesium 1.26.1\n" + DateTime.UtcNow.ToString("o"));
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    static T Find<T>(Scene scene) where T : Component
    {
        foreach (var root in scene.GetRootGameObjects())
        { var result = root.GetComponentInChildren<T>(true); if (result != null) return result; }
        return null;
    }
    static Transform Child(Transform parent, string name)
    { var obj = new GameObject(name).transform; obj.SetParent(parent, false); return obj; }
    static Material MakeMaterial(string name, Color color)
    {
        string path = "Assets/GeoSandbox/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(material, path);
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
