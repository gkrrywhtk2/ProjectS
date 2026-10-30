#if UNITY_INCLUDE_TESTS
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

public static class ProjectSShopCurrencyTestRunner
{
    [MenuItem("Tools/ProjectS/Shop/Run Currency Product Tests")]
    public static void Run()
    {
        var api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Results());
        api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode,
            testNames = new[] { "ShopCurrencyProductTests", "ShopLocalizationTests" } }));
    }
    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result, "Logs/ShopCurrencyProductTests.xml");
            Debug.Log($"[ShopCurrencyTests] Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}.");
        }
    }
}
#endif
