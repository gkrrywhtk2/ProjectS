#if UNITY_INCLUDE_TESTS
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
public static class ProjectSDailyQuestLocalizationTestRunner
{
    static TestRunnerApi api;
    const string Request = "Library/DailyQuestLocalizationTests.request";
    static ProjectSDailyQuestLocalizationTestRunner() => EditorApplication.update += Poll;
    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || !File.Exists(Request)) return;
        File.Delete(Request);
        Run();
    }
    [MenuItem("Tools/ProjectS/UI/Run Daily Quest Localization Tests")]
    public static void Run()
    {
        api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Results());
        api.Execute(new ExecutionSettings(new Filter {
            testMode = TestMode.EditMode,
            testNames = new[] { "DailyQuestLocalizationTests", "DailyQuestProgressPersistenceTests" }
        }));
    }
    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor tests) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result, "Logs/DailyQuestLocalizationTests.xml");
            Debug.Log($"[DailyQuestLocalizationTests] Passed: {result.PassCount}; failed: {result.FailCount}; skipped: {result.SkipCount}.");
        }
    }
}
#endif
