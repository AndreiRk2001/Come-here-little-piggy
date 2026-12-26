using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Menu Piggy > Build for friends: a Windows build of Main in Builds/PiggyWindows (outside Assets, not committed) that can be zipped and sent.</summary>
public static class PiggyBuild
{
    public const string OutputFolder = "Builds/PiggyWindows";

    [MenuItem("Piggy/Build for friends (Windows)")]
    public static string Build()
    {
        PlayerSettings.runInBackground = true;   // the host must keep running when it is not the focused window, or clients time out
        if (Directory.Exists(OutputFolder)) Directory.Delete(OutputFolder, true);
        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = OutputFolder + "/ComeHereLittlePiggy.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        string result = report.summary.result + " size=" + (report.summary.totalSize / (1024 * 1024)) + " MB errors=" + report.summary.totalErrors + " warnings=" + report.summary.totalWarnings + " time=" + report.summary.totalTime;
        Debug.Log("[PiggyBuild] " + result);
        return result;
    }
}
