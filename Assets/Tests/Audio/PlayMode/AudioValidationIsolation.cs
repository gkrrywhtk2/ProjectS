using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class AudioValidationIsolation
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Prepare()
    {
#if UNITY_EDITOR
        if (!UnityEditor.SessionState.GetBool("ProjectS.Audio.Validation", false)) return;
        var activeRun = typeof(UnityEditor.TestTools.TestRunner.Api.TestRunnerApi).GetMethod("IsRunActive", BindingFlags.Static | BindingFlags.NonPublic);
        if (activeRun == null) throw new NotSupportedException("Cannot verify the Unity test run; refusing to redirect account state.");
        if (!(bool)activeRun.Invoke(null, null)) return;
        string directory = Path.GetFullPath("Temp/AudioValidationAccount"); Directory.CreateDirectory(directory);
        var cache = Type.GetType("PlayerDataCacheDirectory, Assembly-CSharp", true);
        cache.GetField("ValidationDirectory", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).SetValue(null, directory);
        var type = Type.GetType("ProjectSBackendSettings, Assembly-CSharp", true);
        object settings = type.GetMethod("LoadFromResources").Invoke(null, null);
        type.GetField("enableForInternalTesters", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(settings, false);
        Type.GetType("BackendSession, Assembly-CSharp", true).GetMethod("MarkBypassed", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        Directory.CreateDirectory("Logs/Audio"); File.WriteAllText("Logs/Audio/isolation.txt", "Temporary account directory; backend bypassed; no production scene loaded.\n");
#endif
    }
}
