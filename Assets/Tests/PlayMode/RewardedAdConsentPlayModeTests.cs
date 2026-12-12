#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using System.Threading.Tasks;
using GoogleMobileAds.Common;
using NUnit.Framework;
using UnityEngine;

public sealed class RewardedAdConsentPlayModeTests
{
    [Test]
    public async Task ConsentCallbacksRunBeforeMobileAdsInitialization()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var flow = typeof(RewardedAdConsentCoordinator).GetField("consentFlow", flags);
        var initialize = typeof(RewardedAdConsentCoordinator).GetMethod("EnsureConsentFlowAsync", flags);
        var instance = typeof(MobileAdsEventExecutor).GetField("instance", flags | BindingFlags.Public);
        object oldFlow = flow.GetValue(null);
        var oldExecutor = (MobileAdsEventExecutor)instance.GetValue(null);
        bool oldEnabled = oldExecutor != null && oldExecutor.enabled;
        if (oldExecutor != null) oldExecutor.enabled = false;
        flow.SetValue(null, null);
        instance.SetValue(null, null);
        try
        {
            Assert.That(MobileAdsEventExecutor.IsActive(), Is.False,
                "The consent flow must work before the advertising SDK creates its dispatcher.");
            var consent = (Task<bool>)initialize.Invoke(null, null);
            Assert.That(MobileAdsEventExecutor.IsActive(), Is.True);
            bool dispatched = false;
            MobileAdsEventExecutor.ExecuteInUpdate(() => dispatched = true);
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while ((!dispatched || !consent.IsCompleted) && DateTime.UtcNow < deadline)
                await Task.Delay(20);

            Assert.That(dispatched, Is.True, "UMP callbacks must be processed on Unity's main thread.");
            Assert.That(consent.IsCompletedSuccessfully, Is.True, "The consent flow must finish without initializing ads first.");
        }
        finally
        {
            var testExecutor = (MobileAdsEventExecutor)instance.GetValue(null);
            if (testExecutor != null && testExecutor != oldExecutor) UnityEngine.Object.DestroyImmediate(testExecutor.gameObject);
            instance.SetValue(null, oldExecutor);
            if (oldExecutor != null) oldExecutor.enabled = oldEnabled;
            flow.SetValue(null, oldFlow);
        }
    }
}
#endif
