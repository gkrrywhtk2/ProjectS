using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
public static class ProjectSAudioTestRunner
{
    const string Active = "ProjectS.Audio.Tests";
    static readonly TestRunnerApi api;
    static ProjectSAudioTestRunner()
    {
        api = ScriptableObject.CreateInstance<TestRunnerApi>(); api.RegisterCallbacks(new Results());
        if (Application.isBatchMode && Array.IndexOf(Environment.GetCommandLineArgs(), "-projectSAudioValidation") >= 0)
        {
            SessionState.SetBool("ProjectS.Tutorial.Validation", false);
            SessionState.SetBool("ProjectS.Audio.Validation", true);
        }
    }
    [MenuItem("Tools/ProjectS/Audio/Run Edit Mode Tests")]
    public static void Edit() => Run(false);
    [MenuItem("Tools/ProjectS/Audio/Run Play Mode Tests")]
    public static void Play() => Run(true);
    static void Run(bool play)
    {
        Directory.CreateDirectory("Logs/Audio"); SessionState.SetBool(Active, true);
        SessionState.SetBool("ProjectS.Audio.Validation", play);
        SessionState.SetString(Active + ".Path", "Logs/Audio/" + (play ? "PlayModeTests.xml" : "EditModeTests.xml"));
        api.Execute(new ExecutionSettings(new Filter { testMode = play ? TestMode.PlayMode : TestMode.EditMode,
            testNames = play ? new[] { "AudioRuntimePlayModeTests", "AudioUiIntegrationPlayModeTests", "ShurikenAudioPlayModeTests" }
                : new[] { "AudioCatalogTests", "AudioGameplayAuthoringTests", "ShurikenAudioAuthoringTests", "StageMusicAuthoringTests" } }));
    }
    sealed class Results : ICallbacks, IErrorCallbacks
    {
        public void RunStarted(ITestAdaptor tests) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void OnError(string message)
        {
            if (!SessionState.GetBool(Active, false)) return;
            SessionState.SetBool(Active, false); SessionState.SetBool("ProjectS.Audio.Validation", false);
            Directory.CreateDirectory("Logs/Audio"); File.WriteAllText("Logs/Audio/test-run-error.txt", message);
        }
        public void RunFinished(ITestResultAdaptor result)
        {
            SessionState.SetBool("ProjectS.Audio.Validation", false);
            if (!SessionState.GetBool(Active, false)) return;
            SessionState.SetBool(Active, false); string path = SessionState.GetString(Active + ".Path", "");
            TestRunnerApi.SaveResultToFile(result, path);
            File.WriteAllText(path + ".summary.txt", $"Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}.\n");
        }
    }
}
