using UnityEngine;
using UnityEditor;

[InitializeOnLoad]
public static class ProjectSKoreanTypographyTestRunner
{
    const string Active = "ProjectS.KoreanTypographyTests.Active", Play = "ProjectS.KoreanTypographyTests.Play";
    static ProjectSKoreanTypographyTestRunner()
    {
#if UNITY_INCLUDE_TESTS
        // Rebind after entering/exiting Play Mode's domain reload.
        var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
        api.RegisterCallbacks(new Results());
#endif
    }
    [MenuItem("Tools/ProjectS/Typography/Run Typography Tests")]
    public static void Run()
        => Execute(false);
    [MenuItem("Tools/ProjectS/Typography/Run Korean Lifecycle Tests")]
    public static void RunPlayMode() => Execute(true);
    static void Execute(bool playMode)
    {
#if UNITY_INCLUDE_TESTS
        var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
        SessionState.SetBool(Active, true); SessionState.SetBool(Play, playMode);
        api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter {
            testMode = playMode ? UnityEditor.TestTools.TestRunner.Api.TestMode.PlayMode : UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode,
            testNames = playMode ? new[] { "KoreanTypographyLifecyclePlayModeTests", "ProjectSTypographyFramePlayModeTests", "PlayerPublicProfileLifecyclePlayModeTests", "StageEntryLoadingPlayModeTests", "BackendStartupLoadingPlayModeTests", "PlayerProgressionPresentationPlayModeTests" }
                : new[] { "UiTypographyTests", "KoreanTypographyTests", "MultilingualTypographyTests", "ShopBoxDropInfoTests", "ShopCurrencyProductTests", "EnergyPurchaseTests", "PlayerPublicProfileLocalizationTests", "SeasonBossHudTests", "ResultLocalizationTests", "StageEntryResourceTests" }
        }));
#else
        throw new System.InvalidOperationException("Enable tests for all assemblies in Unity Test Runner first.");
#endif
    }
#if UNITY_INCLUDE_TESTS
    sealed class Results : UnityEditor.TestTools.TestRunner.Api.ICallbacks
    {
        public void RunStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor testsToRun) { }
        public void TestStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor test) { }
        public void TestFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor result) { }
        public void RunFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor result)
        {
            if (!SessionState.GetBool(Active, false)) return;
            bool playMode = SessionState.GetBool(Play, false);
            string path = "Docs/TypographyReferences/Implementation/" + (playMode ? "PlayModeTests.xml" : "EditModeTests.xml");
            UnityEditor.TestTools.TestRunner.Api.TestRunnerApi.SaveResultToFile(result, path);
            Debug.Log($"[KoreanTypographyTests] Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}.");
            SessionState.SetBool(Active, false);
        }
    }
#endif
}
