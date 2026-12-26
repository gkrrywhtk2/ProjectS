using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

// Run once per batch of saved HeroData files. Outputs live outside Assets, so
// generating the server catalog cannot trigger another asset import.
public sealed class HeroPriceSync : AssetPostprocessor
{
    const string HeroDirectory = "Assets/Scripts/Hero/SO/";
    const string Script = "Infrastructure/scripts/sync_hero_prices.py";

    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        ScheduleIfChanged(imported);
        ScheduleIfChanged(deleted);
        ScheduleIfChanged(moved);
        ScheduleIfChanged(movedFrom);
    }

    internal static void ScheduleIfChanged(string[] paths)
    {
        if (!Array.Exists(paths, IsHeroAsset)) return;
        EditorApplication.delayCall -= Generate;
        EditorApplication.delayCall += Generate;
    }

    static bool IsHeroAsset(string path) => path.StartsWith(HeroDirectory, StringComparison.Ordinal)
        && path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase);

    [MenuItem("ProjectS/Backend/Sync Hero Prices")]
    public static void Generate()
    {
        EditorApplication.delayCall -= Generate;
        Run(checkOnly: false);
    }

    public static void Run(bool checkOnly)
    {
        var start = new ProcessStartInfo
        {
            FileName = Application.platform == RuntimePlatform.WindowsEditor ? "python" : "python3",
            WorkingDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
            Arguments = "-B " + Script + (checkOnly ? " --check" : ""),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        try
        {
            using var process = Process.Start(start);
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10000))
            {
                process.Kill();
                throw new TimeoutException("Hero price generation timed out.");
            }
            if (process.ExitCode != 0)
                throw new InvalidOperationException(error.GetAwaiter().GetResult());
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new InvalidOperationException($"Python 3 is required to run {Script}.", e);
        }
    }
}

// Saving a native asset from the Inspector need not cause a reimport.
// The deferred callback reads the serialized price after Unity finishes saving.
internal sealed class HeroPriceSaveProcessor : AssetModificationProcessor
{
    static string[] OnWillSaveAssets(string[] paths)
    {
        HeroPriceSync.ScheduleIfChanged(paths);
        return paths;
    }
}
