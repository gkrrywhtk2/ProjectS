#if UNITY_INCLUDE_TESTS
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

public static class ProjectSCurrencyFeedbackTestRunner
{
    static TestRunnerApi api;

    [MenuItem("Tools/ProjectS/UI/Run Currency Feedback Tests")]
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
            testNames = new[] { "CurrencyFeedbackTests", "CoreManagerRuleTests", "EnergyPurchaseTests", "ShopBoxPresentationTests" }
        }));
    }

    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result, "Logs/CurrencyFeedbackTests.xml");
            Debug.Log($"[CurrencyFeedbackTests] Passed: {result.PassCount}; failed: {result.FailCount}; skipped: {result.SkipCount}. Results: Logs/CurrencyFeedbackTests.xml");
        }
    }
}
#endif
