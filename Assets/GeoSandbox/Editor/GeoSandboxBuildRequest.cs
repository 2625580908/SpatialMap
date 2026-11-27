using System.IO;
using UnityEditor;
using UnityEngine;

// A local request file allows a build without relying on an editor menu.
[InitializeOnLoad]
public static class GeoSandboxBuildRequest
{
    const string RequestPath = "Temp/GeoSandbox-build-request.txt";
    const string OfflineRequestPath = "Temp/GeoSandbox-offline-build-request.txt";
    static readonly string PreviewRequestPath = Path.Combine(Path.GetTempPath(),
        "GeoSandbox-Pico-Preview", "start.request");
    static GeoSandboxBuildRequest()
    {
        EditorApplication.update += Check;
    }
    static void Check()
    {
        if (Application.isBatchMode || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            BuildPipeline.isBuildingPlayer) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            if (File.Exists(PreviewRequestPath) && EditorApplication.isPlaying)
                EditorApplication.ExitPlaymode();
            return;
        }
        if (File.Exists(PreviewRequestPath))
        {
            File.Delete(PreviewRequestPath);
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != GeoSandboxDomesticSceneBuilder.ScenePath)
            {
                Debug.LogError("[GeoSandboxPreview] Open the domestic scene before starting preview.");
                return;
            }
            Debug.Log("[GeoSandboxPreview] Starting domestic Play-to-PICO preview.");
            EditorApplication.EnterPlaymode();
            return;
        }
        if (!File.Exists(RequestPath) && !File.Exists(OfflineRequestPath)) return;
        if (File.Exists(OfflineRequestPath))
        {
            File.Delete(OfflineRequestPath);
            GeoSandboxOfflineSceneBuilder.BuildApk();
        }
        else
        {
            File.Delete(RequestPath);
            GeoSandboxSceneBuilder.BuildSpatialApk();
        }
    }

    [MenuItem("Tools/3D Map Sandbox/Domestic Online/Start USB Preview")]
    public static void RequestPreview()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PreviewRequestPath));
        File.WriteAllText(PreviewRequestPath, "start");
    }
}
