#if UNITY_INCLUDE_TESTS
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

public static class ProjectSRewardNotificationTestRunner
{
    static TestRunnerApi api;
    [MenuItem("Tools/ProjectS/UI/Run Reward Notification Tests")]
    public static void Run()
    {
        api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Results());
        api.Execute(new ExecutionSettings(new Filter
        {
            testMode = TestMode.EditMode,
            testNames = new[] { "RewardNotificationTests", "MailUnreadBadgeTests", "CoreManagerRuleTests", "ShopLocalizationTests", "StageEntryResourceTests", "GameplayManagerLifetimeTests", "ServerOnlySnapshotProjectionTests" }
        }));
    }
    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor tests) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            TestRunnerApi.SaveResultToFile(result, "Logs/RewardNotificationTests.xml");
            Debug.Log($"[RewardNotificationTests] Passed: {result.PassCount}; failed: {result.FailCount}; skipped: {result.SkipCount}. Results: Logs/RewardNotificationTests.xml");
        }
    }
}
#endif
