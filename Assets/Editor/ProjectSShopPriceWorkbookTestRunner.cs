#if UNITY_INCLUDE_TESTS
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
public static class ProjectSShopPriceWorkbookTestRunner
{
    [MenuItem("Tools/ProjectS/Shop/Excel/Run Tests")]
    public static void Run()
    {
        var api=ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Results());
        api.Execute(new ExecutionSettings(new Filter { testMode=TestMode.EditMode,
            testNames=new[]{"ShopPriceWorkbookTests","ShopCurrencyProductTests","ShopLocalizationTests"} }));
    }
    sealed class Results:ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result,"Logs/ShopPriceWorkbookTests.xml");
            Debug.Log($"[Shop Excel Tests] Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}.");
        }
    }
}
#endif
