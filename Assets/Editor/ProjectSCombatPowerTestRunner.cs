#if UNITY_INCLUDE_TESTS
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
public static class ProjectSCombatPowerTestRunner
{
    static TestRunnerApi api;
    const string Request = "Library/CombatPowerOwnershipTests.request";
    static ProjectSCombatPowerTestRunner() => EditorApplication.update += Poll;
    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || !File.Exists(Request)) return;
        File.Delete(Request);
        Run();
    }
    [MenuItem("Tools/ProjectS/Hero/Run Combat Power Ownership Tests")]
    public static void Run()
    {
        Directory.CreateDirectory("Logs/CombatPowerMismatch");
        api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Results());
        api.Execute(new ExecutionSettings(new Filter {
            testMode = TestMode.EditMode,
            testNames = new[] { "CombatPowerOwnershipTests", "CoreManagerRuleTests", "ServerOnlySnapshotProjectionTests",
                "RemoteUserProfileProjectionTests", "TutorialLocalProgressTests" }
        }));
    }
    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor tests) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result, "Logs/CombatPowerMismatch/EditModeTests.xml");
            File.WriteAllText("Logs/CombatPowerMismatch/result.txt", $"Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}.");
        }
    }
}
#endif
