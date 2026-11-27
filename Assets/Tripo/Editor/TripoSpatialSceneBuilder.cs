using System;
using System.IO;
using System.Linq;
using TripoUnity;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class TripoSpatialSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/TripoSpatial.unity";
    public const string OutputPath = "Builds/Tripo-PICO-Spatial.apk";
    const string Version = "TripoSpatial.Install.v11";
    static TripoSpatialSceneBuilder() { EditorApplication.delayCall += Install; }
    static void Install()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlaying)
        { EditorApplication.delayCall += Install; return; }
        if (!File.Exists("Packages/SpatialAdapter/package.json") || SessionState.GetBool(Version, false)) return;
        SessionState.SetBool(Version, true);
        try
        {
            if (!File.Exists(ScenePath)) Create();
            var latestSource = Directory.GetFiles("Assets/Tripo", "*.cs", SearchOption.AllDirectories)
                .Max(File.GetLastWriteTimeUtc);
            bool rebuild = !File.Exists(OutputPath) || File.GetLastWriteTimeUtc(OutputPath) < latestSource ||
                File.GetLastWriteTimeUtc(OutputPath) < File.GetLastWriteTimeUtc(ScenePath);
            UpgradeScene();
            File.WriteAllText("Logs/Tripo-spatial-install.txt", "Installed PICO Spatial scene " + ScenePath +
                "\nNative text / UGUI / fixed scale-only model anchor\n" + DateTime.UtcNow.ToString("o"));
            if (rebuild)
                EditorApplication.delayCall += Build;
        }
        catch (Exception e) { File.WriteAllText("Logs/Tripo-spatial-install.txt", e.ToString()); Debug.LogException(e); }
    }
    [MenuItem("Tools/Tripo/PICO Spatial/Create Spatial Scene")]
    public static void Create()
    {
        if (File.Exists(ScenePath))
        { Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath); return; }
        Configure();
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Packages/com.bytedance.pico.xr/BuildingBlocks/Prefabs/Spatial Camera For Volume Space.prefab");
            if (prefab == null) throw new InvalidOperationException("缺少 PICO Volume Space Camera。");
            var spatialCamera = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            spatialCamera.name = "PICO Spatial Camera - Tripo Volume";
            spatialCamera.transform.position = Vector3.zero;
            var cameraComponent = spatialCamera.GetComponents<Component>().First(c => c.GetType().Name == "SpatialCamera");
            var serialized = new SerializedObject(cameraComponent);
            serialized.FindProperty("Dimensions").vector3Value = new Vector3(3.6f, 2.6f, 3.2f);
            serialized.FindProperty("OpenWindowOnLoad").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var root = new GameObject("Tripo PICO Spatial Workbench");
            var system = new GameObject("Tripo Spatial EventSystem").AddComponent<EventSystem>();
            var page = root.AddComponent<TripoPage>();
            page.worldSpace = true;
            var anchor = new GameObject("Fixed Model Display");
            anchor.transform.SetParent(root.transform, false);
            anchor.transform.localPosition = new Vector3(0.72f, 0.78f, -0.05f);
            anchor.AddComponent<BoxCollider>().size = Vector3.one * 0.65f;
            anchor.AddComponent<SpatialScaleOnly>();
            page.modelAnchor = anchor.transform;
            const string fontPath = "Assets/Tripo/Resources/TripoSpatialFont.ttf";
            var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null)
            {
                throw new InvalidOperationException("缺少已导入的 TripoSpatialFont.ttf 字体。");
            }
            page.uiFont = font;
            page.Build();
            // Camera only provides world -> UGUI event coordinates. SpatialCamera renders the application.
            var projection = new GameObject("UI Event Projection Camera");
            projection.tag = "MainCamera";
            var eventCamera = projection.AddComponent<Camera>();
            eventCamera.enabled = false;
            eventCamera.cullingMask = 0;
            projection.transform.position = new Vector3(0, 0.75f, -2.5f);
            foreach (var module in system.GetComponents<BaseInputModule>()) module.enabled = false;
            var spatialInput = system.gameObject.AddComponent<TripoSpatialInput>();
            spatialInput.eventCamera = eventCamera;
            page.GetComponentInChildren<Canvas>().worldCamera = eventCamera;
            var modelDisplay = root.AddComponent<TripoSpatialModel>();
            modelDisplay.piecePrefab = CreatePiecePrefab();
            // Explicit scene instance guarantees the exported mesh/material seed is included.
            var seed = (GameObject)PrefabUtility.InstantiatePrefab(modelDisplay.piecePrefab);
            seed.name = "Exported Spatial Mesh Seed";
            seed.transform.position = new Vector3(0.72f, 0.37f, -0.05f);
            seed.transform.localScale = new Vector3(0.6f, 0.025f, 0.6f);
            var light = new GameObject("Spatial Key Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.transform.rotation = Quaternion.Euler(45, -30, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.4f, 0.45f, 0.52f);
            Canvas.ForceUpdateCanvases();
            PrepareTextAndImages(root);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
                .Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath)
                    .Select(s => new EditorBuildSettingsScene(s.path, false))).ToArray();
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/Tripo-spatial-install.txt",
                "Scene: " + ScenePath + "\nVolume: 3.6 x 2.6 x 3.2m\nUGUI: " +
                page.GetComponentsInChildren<Selectable>(true).Length + " controls\nSpatialCamera: enabled\n" +
                "Model: fixed position, scale 0.5-2.5x\n" + DateTime.UtcNow.ToString("o"));
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
        Debug.Log("Tripo: PICO Spatial scene installed at " + ScenePath);
    }
    static void PrepareTextAndImages(GameObject root)
    {
        foreach (var text in root.GetComponentsInChildren<Text>(true))
        {
            var spatial = text.GetComponent<TripoSpatialText>();
            if (spatial == null) spatial = text.gameObject.AddComponent<TripoSpatialText>();
            spatial.Initialize();
        }
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Tripo/Resources/TripoSpatialWhite.asset");
        foreach (var image in root.GetComponentsInChildren<RawImage>(true))
        {
            if (image.texture == null) image.texture = texture;
            string path = "Assets/Tripo/Resources/SpatialUI-" + image.name.Replace(" ", "") + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                material.mainTexture = texture;
                AssetDatabase.CreateAsset(material, path);
            }
            image.material = material;
        }
    }
    static void UpgradeScene()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "Exported Spatial Mesh Seed")
                {
                    root.transform.position = new Vector3(1.05f, 0.2f, -0.05f);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(root.transform);
                }
                if (root.GetComponent<EventSystem>() != null)
                {
#if ENABLE_INPUT_SYSTEM
                    if (root.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>() == null)
                        root.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
                    if (root.GetComponent<StandaloneInputModule>() == null)
                        root.AddComponent<StandaloneInputModule>();
#endif
                }
                var spatialCamera = root.GetComponents<Component>()
                    .FirstOrDefault(c => c != null && c.GetType().Name == "SpatialCamera");
                if (spatialCamera != null)
                {
                    root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(root.transform);
                }
                var camera = root.GetComponent<Camera>();
                if (camera != null && root.name == "UI Event Projection Camera")
                {
                    if (root.GetComponent<TripoSpatialPreviewCamera>() == null)
                        root.AddComponent<TripoSpatialPreviewCamera>();
                    camera.orthographic = true;
                    camera.orthographicSize = 1.05f;
                    camera.nearClipPlane = 0.01f;
                    camera.farClipPlane = 20;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(0.035f, 0.045f, 0.065f);
                    root.transform.position = new Vector3(0, 0.65f, -2.5f);
                }
                PrepareTextAndImages(root);
                var page = root.GetComponent<TripoPage>();
                if (page != null && page.modelAnchor != null)
                {
                    var canvas = page.GetComponentInChildren<Canvas>();
                    if (canvas != null)
                    {
                        var panel = canvas.GetComponent<RectTransform>();
                        panel.sizeDelta = new Vector2(1280, 900);
                        panel.localScale = Vector3.one * 0.00155f;
                        panel.localPosition = new Vector3(-0.55f, 0.58f, 0.15f);
                        Canvas.ForceUpdateCanvases();
                        PrepareTextAndImages(root);
                    }
                    page.modelAnchor.localPosition = new Vector3(1.05f, 0.58f, -0.05f);
                    var anchor = page.modelAnchor.gameObject;
                    var collider = anchor.GetComponent<BoxCollider>();
                    if (collider == null) collider = anchor.AddComponent<BoxCollider>();
                    collider.size = Vector3.one * 0.65f;
                    if (anchor.GetComponent<SpatialScaleOnly>() == null) anchor.AddComponent<SpatialScaleOnly>();
                }
            }
            EditorSceneManager.SaveScene(scene);
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }
    static GameObject CreatePiecePrefab()
    {
        const string path = "Assets/Tripo/Resources/TripoSpatialPiece.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.color = Color.white;
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white }); texture.Apply();
        AssetDatabase.CreateAsset(texture, "Assets/Tripo/Resources/TripoSpatialWhite.asset");
        material.mainTexture = texture;
        AssetDatabase.CreateAsset(material, "Assets/Tripo/Resources/TripoSpatialSurface.mat");
        var seed = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(seed.GetComponent<Collider>());
        seed.name = "Tripo Spatial Piece";
        seed.GetComponent<MeshRenderer>().sharedMaterial = material;
        var result = PrefabUtility.SaveAsPrefabAsset(seed, path);
        UnityEngine.Object.DestroyImmediate(seed);
        return result;
    }
    static void Configure()
    {
        PlayerSettings.productName = "Tripo Spatial";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.picoxr.tripospatial");
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        var defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
        if (!defines.Split(';').Contains("PICO_MS_SDK"))
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, defines + ";PICO_MS_SDK");
        PlayerSettings.runInBackground = true;
    }
    [MenuItem("Tools/Tripo/PICO Spatial/Build APK")]
    public static void Build()
    {
        if (EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
        { EditorApplication.delayCall += Build; return; }
        Configure();
        if (!File.Exists(ScenePath)) Create();
        UpgradeScene();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath }, locationPathName = OutputPath,
            target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.Development
        });
        var summary = report.summary;
        File.WriteAllText("Logs/Tripo-spatial-build.txt", summary.result + "\n" + OutputPath +
            "\nBytes: " + summary.totalSize + "\nErrors: " + summary.totalErrors +
            "\nWarnings: " + summary.totalWarnings + "\nTime: " + summary.totalTime);
        if (summary.result != BuildResult.Succeeded) Debug.LogError("Tripo Spatial build failed. See Logs/Tripo-spatial-build.txt");
    }
}
