using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class SpatialTestSceneGenerator
{
    private const string ScenePath = "Assets/Scenes/SpatialTest.unity";
    private const string SpatialPackagePath = "Packages/SpatialAdapter/package.json";
    private const string SpatialCameraPrefabPath =
        "Packages/com.bytedance.pico.xr/BuildingBlocks/Prefabs/Spatial Camera For Volume Space.prefab";

    private static readonly Color Navy = new(0.035f, 0.08f, 0.14f);
    private static readonly Color Cyan = new(0.1f, 0.82f, 0.92f);
    private static readonly Color Coral = new(1f, 0.32f, 0.27f);
    private static readonly Color Lime = new(0.55f, 0.9f, 0.25f);
    private static readonly Color Gold = new(1f, 0.72f, 0.16f);

    static SpatialTestSceneGenerator()
    {
        EditorApplication.delayCall += GenerateWhenReady;
    }

    [MenuItem("PICO/Spatial/Create Test Scene")]
    public static void GenerateFromMenu()
    {
        GenerateScene(true);
    }

    private static void GenerateWhenReady()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += GenerateWhenReady;
            return;
        }

        if (!File.Exists(SpatialPackagePath) || File.Exists(ScenePath))
        {
            return;
        }

        if (EnsureSpatialDefine())
        {
            return;
        }

        GenerateScene(false);
    }

    private static bool EnsureSpatialDefine()
    {
        var current = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
        var defines = new HashSet<string>(
            current.Split(';', StringSplitOptions.RemoveEmptyEntries),
            StringComparer.Ordinal);

        if (defines.Contains("PICO_MS_SDK"))
        {
            return false;
        }

        defines.Remove("ENABLE_PICO_XR_SDK");
        defines.Remove("ENABLE_PICO_OPENXR_SDK");
        defines.Add("PICO_MS_SDK");
        PlayerSettings.SetScriptingDefineSymbols(
            NamedBuildTarget.Android,
            string.Join(";", defines.OrderBy(value => value)));
        Debug.Log("SpatialTest: enabled PICO_MS_SDK. Scene generation will continue after compilation.");
        return true;
    }

    private static void GenerateScene(bool replaceExisting)
    {
        if (!File.Exists(SpatialPackagePath))
        {
            Debug.LogError("SpatialTest: PICO SpatialAdapter is not installed.");
            return;
        }

        if (File.Exists(ScenePath) && !replaceExisting)
        {
            return;
        }

        ConfigureAndroidPlayer();
        CopySpatialManifests();
        EnsureAssetFolders();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "SpatialTest";

        CreateSpatialCamera();
        CreateLighting();

        var appRoot = new GameObject("Spatial Test App");
        AddComponentByName(appRoot, "ByteDance.PICO.SpatialAdapter.ManipulationInputManager");

        var platformMaterial = CreateMaterial(
            "Assets/SpatialTest/Materials/Platform.mat",
            Navy,
            0.05f,
            0.72f);
        var cyanMaterial = CreateMaterial(
            "Assets/SpatialTest/Materials/Cyan.mat",
            Cyan,
            0.15f,
            0.42f);
        var coralMaterial = CreateMaterial(
            "Assets/SpatialTest/Materials/Coral.mat",
            Coral,
            0.08f,
            0.48f);
        var limeMaterial = CreateMaterial(
            "Assets/SpatialTest/Materials/Lime.mat",
            Lime,
            0.05f,
            0.38f);
        var goldMaterial = CreateMaterial(
            "Assets/SpatialTest/Materials/Gold.mat",
            Gold,
            0.22f,
            0.56f);
        var selectedMaterial = CreateMaterial(
            "Assets/SpatialTest/Materials/Selected.mat",
            Color.white,
            0.65f,
            0.2f);

        CreatePlatform(appRoot.transform, platformMaterial);
        CreateHeader(appRoot.transform, selectedMaterial);

        CreateScaleOnlyPrimitive(
            PrimitiveType.Cube,
            "Scale Only Cube",
            new Vector3(-0.85f, 0.72f, 0.05f),
            new Vector3(0.42f, 0.42f, 0.42f),
            goldMaterial,
            appRoot.transform);
        CreateInteractivePrimitive(
            PrimitiveType.Sphere,
            "Grab Sphere",
            new Vector3(0f, 0.72f, 0.05f),
            Vector3.one * 0.5f,
            cyanMaterial,
            selectedMaterial,
            appRoot.transform);
        CreateInteractivePrimitive(
            PrimitiveType.Capsule,
            "Grab Capsule",
            new Vector3(0.85f, 0.74f, 0.05f),
            new Vector3(0.34f, 0.52f, 0.34f),
            limeMaterial,
            selectedMaterial,
            appRoot.transform);

        CreateOrbitDisplay(appRoot.transform, goldMaterial, cyanMaterial);
        CreateInstructions(appRoot.transform);

        EditorSceneManager.SaveScene(scene, ScenePath);
        ConfigureBuildScenes();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
        Debug.Log($"SpatialTest: generated {ScenePath} and configured it as the startup scene.");
    }

    private static void ConfigureAndroidPlayer()
    {
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        PlayerSettings.productName = "PICO Spatial Test";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.picoxr.spatialtest");
        PlayerSettings.bundleVersion = "0.1.0";
        PlayerSettings.Android.bundleVersionCode = 1;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        PlayerSettings.SplashScreen.show = false;
#if UNITY_6000_0_OR_NEWER
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
#endif
    }

    private static void CopySpatialManifests()
    {
        const string targetFolder = "Assets/Plugins/Android";
        Directory.CreateDirectory(targetFolder);

        CopyPackageFile(
            "Packages/SpatialAdapter/Manifest/AndroidManifest.xml",
            $"{targetFolder}/AndroidManifest.xml");
        CopyPackageFile(
            "Packages/SpatialAdapter/Manifest/LauncherManifest.xml",
            $"{targetFolder}/LauncherManifest.xml");
    }

    private static void CopyPackageFile(string source, string destination)
    {
        File.Copy(source, destination, true);
        AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceUpdate);
    }

    private static void EnsureAssetFolders()
    {
        EnsureFolder("Assets", "SpatialTest");
        EnsureFolder("Assets/SpatialTest", "Materials");
    }

    private static void EnsureFolder(string parent, string name)
    {
        var path = $"{parent}/{name}";
        if (!AssetDatabase.IsValidFolder(path))
        {
            AssetDatabase.CreateFolder(parent, name);
        }
    }

    private static void CreateSpatialCamera()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpatialCameraPrefabPath);
        if (prefab == null)
        {
            throw new InvalidOperationException(
                $"PICO Spatial Camera prefab was not found at {SpatialCameraPrefabPath}.");
        }

        var cameraObject = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        if (cameraObject == null)
        {
            throw new InvalidOperationException("Failed to instantiate the PICO Spatial Camera.");
        }

        cameraObject.name = "PICO Spatial Camera - Volume";
        cameraObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        var spatialCamera = cameraObject
            .GetComponents<Component>()
            .FirstOrDefault(component => component != null && component.GetType().Name == "SpatialCamera");
        if (spatialCamera == null)
        {
            throw new InvalidOperationException("SpatialCamera component is missing from the PICO prefab.");
        }

        var serializedCamera = new SerializedObject(spatialCamera);
        var dimensions = serializedCamera.FindProperty("Dimensions");
        if (dimensions != null)
        {
            dimensions.vector3Value = new Vector3(3.6f, 2.6f, 3.2f);
        }

        var openWindowOnLoad = serializedCamera.FindProperty("OpenWindowOnLoad");
        if (openWindowOnLoad != null)
        {
            openWindowOnLoad.boolValue = true;
        }
        serializedCamera.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateLighting()
    {
        var lightObject = new GameObject("Key Light");
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.95f, 0.86f);
        light.intensity = 1.15f;
        light.shadows = LightShadows.Soft;
        lightObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.34f, 0.42f, 0.52f);
        RenderSettings.ambientEquatorColor = new Color(0.16f, 0.2f, 0.26f);
        RenderSettings.ambientGroundColor = new Color(0.06f, 0.07f, 0.09f);
    }

    private static void CreatePlatform(Transform parent, Material material)
    {
        var platform = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        platform.name = "Spatial Platform";
        platform.transform.SetParent(parent, false);
        platform.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        platform.transform.localScale = new Vector3(1.45f, 0.08f, 1.05f);
        platform.GetComponent<MeshRenderer>().sharedMaterial = material;

        var inner = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        inner.name = "Platform Accent";
        inner.transform.SetParent(parent, false);
        inner.transform.localPosition = new Vector3(0f, 0.165f, 0f);
        inner.transform.localScale = new Vector3(1.22f, 0.015f, 0.85f);
        inner.GetComponent<MeshRenderer>().sharedMaterial =
            AssetDatabase.LoadAssetAtPath<Material>("Assets/SpatialTest/Materials/Cyan.mat");
        UnityEngine.Object.DestroyImmediate(inner.GetComponent<Collider>());
    }

    private static void CreateHeader(Transform parent, Material material)
    {
        var header = GameObject.CreatePrimitive(PrimitiveType.Cube);
        header.name = "Header Bar";
        header.transform.SetParent(parent, false);
        header.transform.localPosition = new Vector3(0f, 1.62f, 0.18f);
        header.transform.localScale = new Vector3(2.35f, 0.035f, 0.055f);
        header.GetComponent<MeshRenderer>().sharedMaterial = material;
        UnityEngine.Object.DestroyImmediate(header.GetComponent<Collider>());

        CreateText(
            "PICO SPATIAL",
            new Vector3(0f, 1.9f, -0.72f),
            0.052f,
            Color.white,
            parent,
            TextAnchor.MiddleCenter);
        CreateText(
            "VOLUME SPACE TEST",
            new Vector3(0f, 1.69f, -0.71f),
            0.024f,
            Cyan,
            parent,
            TextAnchor.MiddleCenter);
    }

    private static void CreateInteractivePrimitive(
        PrimitiveType primitiveType,
        string name,
        Vector3 position,
        Vector3 scale,
        Material material,
        Material selectedMaterial,
        Transform parent)
    {
        var item = GameObject.CreatePrimitive(primitiveType);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localScale = scale;
        item.GetComponent<MeshRenderer>().sharedMaterial = material;

        var rigidbody = item.AddComponent<Rigidbody>();
        rigidbody.useGravity = false;
        rigidbody.linearDamping = 5f;
        rigidbody.angularDamping = 5f;

        var selection = AddComponentByName(
            item,
            "ByteDance.PICO.SpatialAdapter.PieceSelectionBehavior");
        if (selection != null)
        {
            var serializedSelection = new SerializedObject(selection);
            var selected = serializedSelection.FindProperty("m_SelectedMat");
            if (selected != null)
            {
                selected.objectReferenceValue = selectedMaterial;
            }
            serializedSelection.ApplyModifiedPropertiesWithoutUndo();
        }

        CreateText(
            name.Replace("Grab ", string.Empty).ToUpperInvariant(),
            new Vector3(position.x, position.y - 0.42f, -0.62f),
            0.018f,
            Color.white,
            parent,
            TextAnchor.MiddleCenter);
    }

    private static void CreateScaleOnlyPrimitive(
        PrimitiveType primitiveType,
        string name,
        Vector3 position,
        Vector3 scale,
        Material material,
        Transform parent)
    {
        var item = GameObject.CreatePrimitive(primitiveType);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localScale = scale;
        item.GetComponent<MeshRenderer>().sharedMaterial = material;

        var rigidbody = item.AddComponent<Rigidbody>();
        rigidbody.useGravity = false;
        rigidbody.isKinematic = true;
        item.AddComponent<SpatialScaleOnly>();

        CreateText(
            "SCALE CUBE",
            new Vector3(position.x, position.y - 0.42f, -0.62f),
            0.014f,
            Color.white,
            parent,
            TextAnchor.MiddleCenter);
    }

    private static void CreateOrbitDisplay(
        Transform parent,
        Material ringMaterial,
        Material coreMaterial)
    {
        var display = new GameObject("Spatial Status Beacon");
        display.transform.SetParent(parent, false);
        display.transform.localPosition = new Vector3(-1.05f, 1.26f, -0.42f);
        display.AddComponent<SpatialTestMotion>();

        var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "Beacon Core";
        core.transform.SetParent(display.transform, false);
        core.transform.localScale = Vector3.one * 0.18f;
        core.GetComponent<MeshRenderer>().sharedMaterial = coreMaterial;
        UnityEngine.Object.DestroyImmediate(core.GetComponent<Collider>());

        for (var index = 0; index < 3; index++)
        {
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = $"Orbit Ring {index + 1}";
            ring.transform.SetParent(display.transform, false);
            ring.transform.localScale = new Vector3(0.34f + index * 0.08f, 0.012f, 0.34f + index * 0.08f);
            ring.transform.localRotation = Quaternion.Euler(30f + index * 42f, index * 37f, 0f);
            ring.GetComponent<MeshRenderer>().sharedMaterial = ringMaterial;
            UnityEngine.Object.DestroyImmediate(ring.GetComponent<Collider>());
        }
    }

    private static void CreateInstructions(Transform parent)
    {
        CreateText(
            "PINCH + MOVE",
            new Vector3(0f, 1.44f, -0.68f),
            0.024f,
            Gold,
            parent,
            TextAnchor.MiddleCenter);
        CreateText(
            "Select a shape in shared space",
            new Vector3(0f, 1.33f, -0.67f),
            0.015f,
            new Color(0.78f, 0.84f, 0.9f),
            parent,
            TextAnchor.MiddleCenter);
    }

    private static TextMesh CreateText(
        string value,
        Vector3 position,
        float characterSize,
        Color color,
        Transform parent,
        TextAnchor anchor)
    {
        var textObject = new GameObject(value);
        textObject.transform.SetParent(parent, false);
        textObject.transform.localPosition = position;
        textObject.transform.localRotation = Quaternion.identity;

        var text = textObject.AddComponent<TextMesh>();
        text.text = value;
        text.anchor = anchor;
        text.alignment = TextAlignment.Center;
        text.characterSize = characterSize;
        text.fontSize = 64;
        text.color = color;
        return text;
    }

    private static Material CreateMaterial(
        string path,
        Color color,
        float metallic,
        float smoothness)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        material.color = color;
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Component AddComponentByName(GameObject target, string fullTypeName)
    {
        var type = AppDomain.CurrentDomain
            .GetAssemblies()
            .Select(assembly => assembly.GetType(fullTypeName, false))
            .FirstOrDefault(candidate => candidate != null);
        if (type == null)
        {
            Debug.LogWarning($"SpatialTest: component type is unavailable: {fullTypeName}");
            return null;
        }

        return target.GetComponent(type) ?? target.AddComponent(type);
    }

    private static void ConfigureBuildScenes()
    {
        var scenes = new List<EditorBuildSettingsScene>
        {
            new(ScenePath, true)
        };

        scenes.AddRange(
            EditorBuildSettings.scenes
                .Where(scene => scene.path != ScenePath)
                .Select(scene => new EditorBuildSettingsScene(scene.path, false)));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
