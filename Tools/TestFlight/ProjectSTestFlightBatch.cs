using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Callbacks;
using UnityEngine;

// Copied into the isolated Unity project by build.sh.
public static class ProjectSTestFlightBatch
{
    public static void Export()
    {
        var output = Environment.GetEnvironmentVariable("PROJECTS_TESTFLIGHT_XCODE_PATH");
        if (string.IsNullOrWhiteSpace(output))
            throw new InvalidOperationException("Set PROJECTS_TESTFLIGHT_XCODE_PATH.");

        var summary = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
            locationPathName = output,
            target = BuildTarget.iOS,
            options = BuildOptions.Development
        }).summary;
        Debug.Log($"[ProjectSTestFlight] export={summary.result}; errors={summary.totalErrors}");
        if (summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("TestFlight Unity export failed.");
    }

    // EDM generates the Podfile at 40 and installs at 50. Use its CDN before installation.
    [PostProcessBuild(45)]
    public static void UseCocoaPodsCdn(BuildTarget target, string output)
    {
        if (target != BuildTarget.iOS) return;
        var podfile = Path.Combine(output, "Podfile");
        if (!File.Exists(podfile)) return;

        const string legacy = "source 'https://github.com/CocoaPods/Specs'";
        const string cdn = "source 'https://cdn.cocoapods.org/'";
        var lines = File.ReadAllLines(podfile);
        if (!lines.Contains(legacy)) return;
        var updated = lines.Where(line => line != legacy);
        if (!lines.Contains(cdn)) updated = new[] { cdn }.Concat(updated);
        File.WriteAllLines(podfile, updated);
    }
}
