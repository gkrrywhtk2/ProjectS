#if UNITY_INCLUDE_TESTS
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

public static class ProjectSShopBoxDropInfoTestRunner
{
    static TestRunnerApi api;
    [MenuItem("Tools/ProjectS/UI/Run Shop Box Drop Info Tests")]
    public static void Run()
    {
        if (api == null)
        {
            api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Results());
        }
        api.Execute(new ExecutionSettings(new Filter
        {
            testMode = TestMode.EditMode,
            testNames = new[] { "ShopBoxDropInfoTests", "ShopBoxPresentationTests" }
        }));
    }
    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result, "Logs/ShopBoxDropInfoTests.xml");
            Debug.Log($"[ShopBoxDropInfoTests] Passed: {result.PassCount}; failed: {result.FailCount}; skipped: {result.SkipCount}.");
        }
    }
}
#endif
