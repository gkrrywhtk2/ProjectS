using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Explicit offline validation requests in the original Editor. No gameplay/backend calls.</summary>
[InitializeOnLoad]
public static class ProjectSLocalizationGeneralizationValidation
{
    const string Request = "Library/LocalizationGeneralization.request";
    const string Output = "Logs/LocalizationGeneralization";
    const string Active = "ProjectS.LocalizationGeneralization.Active";
    static double nextPoll;

    static ProjectSLocalizationGeneralizationValidation()
    {
        EditorApplication.update += Poll;
#if UNITY_INCLUDE_TESTS
        var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
        api.RegisterCallbacks(new Results());
#endif
    }

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll || !File.Exists(Request)) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        string mode = File.ReadAllText(Request).Trim();
        File.Delete(Request);
        Directory.CreateDirectory(Output);
        try
        {
            if (mode == "prepare")
            {
                ProjectSLocalizationContentBuilder.Generate();
                ProjectSTypographyFontBuilder.Build();
                File.WriteAllText(Output + "/localization-validation.json",
                    ProjectSLocalizationBuildProcessor.CreateReportJson(ProjectSLocalizationValidator.Validate()));
                File.WriteAllText(Output + "/prepare.done", DateTime.UtcNow.ToString("O"));
            }
            else if (mode == "edit-tests" || mode == "play-tests") RunTests(mode == "play-tests");
            else if (mode == "edit-regressions") RunTests(false, true);
            else if (mode == "capture")
            {
                foreach (string phase in new[] { "multi-localization-generalization", "multi-localization-generalization-compact" })
                {
                    ProjectSKoreanTypographyValidation.Capture(phase);
                    string source = ProjectSKoreanTypographyValidation.Output + "/" + phase;
                    string target = Output + "/" + phase;
                    if (Directory.Exists(target)) throw new IOException("Capture output already exists: " + target);
                    if (Directory.Exists(source)) Directory.Move(source, target);
                    string report = ProjectSKoreanTypographyValidation.Output + "/" + phase + "-captures.json";
                    File.WriteAllText(target + "-captures.json", File.ReadAllText(report).Replace(source, target));
                    File.Delete(report);
                }
                File.WriteAllText(Output + "/capture.done", DateTime.UtcNow.ToString("O"));
            }
            else throw new ArgumentException("Unknown validation request: " + mode);
        }
        catch (Exception e)
        {
            File.WriteAllText(Output + "/" + mode + ".error.txt", e.ToString());
            Debug.LogException(e);
        }
    }

    static void RunTests(bool play, bool additional = false)
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetString(Active, play ? "PlayMode" : additional ? "EditModeAdditional" : "EditMode");
        var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
        api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter {
            testMode = play ? UnityEditor.TestTools.TestRunner.Api.TestMode.PlayMode : UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode,
            testNames = additional ? new[] { "BossDurationCompletionTests", "SeasonBossResultTests", "BackendStartupGateTests" }
                : play ? new[] { "KoreanTypographyLifecyclePlayModeTests", "ProjectSTypographyFramePlayModeTests",
                "StageEntryLoadingPlayModeTests", "BackendStartupLoadingPlayModeTests", "PlayerProgressionPresentationPlayModeTests" }
                : new[] { "LocalizationGeneralizationTests", "ProjectSLanguageCatalogTests", "ProjectSLocalizationToolingTests",
                    "ProjectSLocalizationTableValidationTests", "ProjectSLocalizationReferenceValidationTests",
                    "UiTypographyTests", "KoreanTypographyTests", "MultilingualTypographyTests",
                    "StageEntryTipRotationTests", "SeasonBossHudTests", "ResultLocalizationTests",
                    "DailyQuestLocalizationTests", "ShopLocalizationTests", "PlayerPublicProfileLocalizationTests" }
        }));
#else
        throw new InvalidOperationException("Enable tests for all assemblies before running validation.");
#endif
    }

#if UNITY_INCLUDE_TESTS
    sealed class Results : UnityEditor.TestTools.TestRunner.Api.ICallbacks
    {
        public void RunStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor tests) { }
        public void TestStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor test) { }
        public void TestFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor result) { }
        public void RunFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor result)
        {
            string mode = SessionState.GetString(Active, "");
            if (mode.Length == 0) return;
            Directory.CreateDirectory(Output);
            UnityEditor.TestTools.TestRunner.Api.TestRunnerApi.SaveResultToFile(result, Output + "/" + mode + "Tests.xml");
            File.WriteAllText(Output + "/" + mode + ".done",
                $"Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}; " + DateTime.UtcNow.ToString("O"));
            SessionState.EraseString(Active);
        }
    }
#endif
}
