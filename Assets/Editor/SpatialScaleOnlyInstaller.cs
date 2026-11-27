using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class SpatialScaleOnlyInstaller
{
    private const string ScenePath = "Assets/Scenes/SpatialTest.unity";

    static SpatialScaleOnlyInstaller()
    {
        EditorApplication.delayCall += InstallWhenReady;
    }

    [MenuItem("PICO/Spatial/Install Scale-Only Cube")]
    public static void InstallFromMenu()
    {
        Install();
    }

    private static void InstallWhenReady()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += InstallWhenReady;
            return;
        }

        if (SceneManager.GetActiveScene().path != ScenePath)
        {
            return;
        }

        var cube = GameObject.Find("Scale Only Cube") ?? GameObject.Find("Grab Cube");
        if (cube == null || cube.TryGetComponent<SpatialScaleOnly>(out _))
        {
            return;
        }

        Install();
    }

    private static void Install()
    {
        var scene = SceneManager.GetActiveScene().path == ScenePath
            ? SceneManager.GetActiveScene()
            : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var cube = GameObject.Find("Scale Only Cube") ?? GameObject.Find("Grab Cube");
        if (cube == null)
        {
            Debug.LogError("SpatialScaleOnly: Cube was not found in SpatialTest.");
            return;
        }

        foreach (var component in cube.GetComponents<Component>())
        {
            if (component != null &&
                component.GetType().FullName ==
                "ByteDance.PICO.SpatialAdapter.PieceSelectionBehavior")
            {
                Object.DestroyImmediate(component);
            }
        }

        cube.name = "Scale Only Cube";
        var body = cube.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.useGravity = false;
            body.isKinematic = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        if (!cube.TryGetComponent<SpatialScaleOnly>(out _))
        {
            cube.AddComponent<SpatialScaleOnly>();
        }

        var appRoot = GameObject.Find("Spatial Test App");
        var label = appRoot == null
            ? null
            : appRoot.GetComponentsInChildren<TextMesh>(true)
                .FirstOrDefault(text => text.name is "CUBE" or "SCALE CUBE");
        if (label != null)
        {
            label.name = "SCALE CUBE";
            label.text = "SCALE CUBE";
            label.characterSize = 0.014f;
        }

        EditorUtility.SetDirty(cube);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("SpatialScaleOnly: installed scale-only behavior on the SpatialTest Cube.");
    }
}
