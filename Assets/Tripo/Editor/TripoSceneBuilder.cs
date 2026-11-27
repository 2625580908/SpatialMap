using System;
using System.IO;
using TripoUnity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using System.Collections.Generic;

[InitializeOnLoad]
public static class TripoSceneBuilder
{
    const string ScenePath = "Assets/Scenes/TripoWorkbench.unity";
    static TripoSceneBuilder() { EditorApplication.delayCall += Install; }
    static void Install()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        { EditorApplication.delayCall += Install; return; }
        if (!File.Exists(ScenePath)) CreateScene();
        EnsureVariants();
    }
    [MenuItem("Tools/Tripo/Create Workbench Scene")]
    public static void CreateScene()
    {
        if (File.Exists(ScenePath))
        {
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            return;
        }
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            var root = new GameObject("Tripo Workbench");
            root.AddComponent<TripoPage>();
            var cameraObject = new GameObject("Workbench Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.04f, 0.07f);
            cameraObject.transform.position = new Vector3(0, 0, -5);
            var light = new GameObject("Workbench Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(40, -30, 0);
            TripoPage.EnsureEventSystem();
            EnsureShaderMaterial("TripoUrpLit", "Universal Render Pipeline/Lit");
            EnsureShaderMaterial("TripoStandard", "Standard");
            EditorSceneManager.SaveScene(scene, ScenePath);
            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Tripo/TripoWorkbench.prefab");
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/Tripo-install.txt", "Created " + ScenePath + "\n" + DateTime.UtcNow.ToString("o"));
            Debug.Log("Tripo: Workbench scene and prefab installed. Open Assets/Scenes/TripoWorkbench.unity to run.");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }
    static void EnsureShaderMaterial(string name, string shaderName)
    {
        string path = "Assets/Tripo/Resources/" + name + ".mat";
        if (File.Exists(path)) return;
        var shader = Shader.Find(shaderName);
        if (shader != null) AssetDatabase.CreateAsset(new Material(shader), path);
    }
    static void EnsureVariants()
    {
        const string path = "Assets/Tripo/Resources/TripoMaterialVariants.shadervariants";
        if (File.Exists(path)) return;
        var variants = new ShaderVariantCollection();
        foreach (bool urp in new[] { false, true })
        {
            var shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
            if (shader == null) continue;
            string[] features = urp ? new[] { "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_OCCLUSIONMAP", "_EMISSION" } :
                new[] { "_NORMALMAP", "_METALLICGLOSSMAP", "_EMISSION" };
            for (int mask = 0; mask < (1 << features.Length); mask++)
                for (int alpha = 0; alpha < 3; alpha++)
                {
                    var keywords = new List<string>();
                    for (int bit = 0; bit < features.Length; bit++) if ((mask & (1 << bit)) != 0) keywords.Add(features[bit]);
                    if (alpha == 1) keywords.Add("_ALPHATEST_ON");
                    if (alpha == 2) keywords.Add(urp ? "_SURFACE_TYPE_TRANSPARENT" : "_ALPHABLEND_ON");
                    try
                    {
                        variants.Add(new ShaderVariantCollection.ShaderVariant(shader,
                            urp ? PassType.ScriptableRenderPipeline : PassType.ForwardBase, keywords.ToArray()));
                    }
                    catch (ArgumentException) { /* Some Unity versions filter local keywords here. */ }
                }
        }
        AssetDatabase.CreateAsset(variants, path);
        AssetDatabase.SaveAssets();
    }
    [MenuItem("Tools/Tripo/Add UGUI Page To Current Scene")]
    public static void AddPage()
    {
        var go = new GameObject("Tripo Page");
        go.AddComponent<TripoPage>();
        Undo.RegisterCreatedObjectUndo(go, "Add Tripo Page");
        Selection.activeGameObject = go;
    }
    [MenuItem("Tools/Tripo/Preview Workbench")]
    public static void Preview()
    {
        if (EditorApplication.isPlaying) return;
        if (SceneManager.GetActiveScene().isDirty)
        {
            Debug.LogWarning("Tripo: save your current scene before opening the workbench preview.");
            return;
        }
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        EditorApplication.ExecuteMenuItem("Window/General/Game");
        EditorApplication.isPlaying = true;
    }
}
