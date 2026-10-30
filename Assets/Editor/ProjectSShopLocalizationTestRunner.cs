#if UNITY_INCLUDE_TESTS
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

public static class ProjectSShopLocalizationTestRunner
{
    [MenuItem("Tools/ProjectS/Localization/Run Shop Tests")]
    public static void Run()
    {
        var api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Results());
        api.Execute(new ExecutionSettings(new Filter
        {
            testMode = TestMode.EditMode,
            testNames = new[] { "ShopLocalizationTests", "ShopBoxPresentationTests", "EnergyPurchaseSceneTests", "UiTypographyTests" }
        }));
    }

    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result, "Logs/ShopLocalizationTests.xml");
            Debug.Log($"[ShopLocalizationTests] Passed: {result.PassCount}; failed: {result.FailCount}; skipped: {result.SkipCount}. Results: Logs/ShopLocalizationTests.xml");
        }
    }
}
#endif
