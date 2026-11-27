using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

[InitializeOnLoad]
public static class SpatialTestBuildRunner
{
    private const string ScenePath = "Assets/Scenes/SpatialTest.unity";
    private const string OutputPath = "Builds/PICO-Spatial-Test.apk";
    private const string SessionKey = "SpatialTestBuildRunner.Attempted";

    static SpatialTestBuildRunner()
    {
        EditorApplication.delayCall += BuildOnce;
    }

    [MenuItem("PICO/Spatial/Build Test APK")]
    public static void BuildFromMenu()
    {
        Build();
    }

    private static void BuildOnce()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += BuildOnce;
            return;
        }

        if (SessionState.GetBool(SessionKey, false) ||
            !File.Exists(ScenePath) ||
            File.Exists(OutputPath))
        {
            return;
        }

        SessionState.SetBool(SessionKey, true);
        Build();
    }

    private static void Build()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OutputPath) ?? "Builds");

        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = OutputPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.Development
        };

        Debug.Log($"SpatialTest build: starting {OutputPath}");
        var report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;
        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log(
                $"SpatialTest build: succeeded, {summary.totalSize} bytes, " +
                $"{summary.totalTime.TotalSeconds:F1} seconds, output={OutputPath}");
        }
        else
        {
            Debug.LogError(
                $"SpatialTest build: {summary.result}, errors={summary.totalErrors}, " +
                $"warnings={summary.totalWarnings}, output={OutputPath}");
        }
    }
}
