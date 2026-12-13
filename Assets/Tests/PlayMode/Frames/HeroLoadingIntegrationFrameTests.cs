#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class HeroLoadingIntegrationFrameTests
{
    [UnityTest] public IEnumerator StageSilhouetteCoverLoadingRevealAndCancellation() => Run("Silhouette");
    [UnityTest] public IEnumerator FadesBlockInputAndKeepNewerSessions() => Run("Fades");
    [UnityTest] public IEnumerator MinimumTimeCancellationAndLobbyDeferral() => Run("Timing");
    [UnityTest] public IEnumerator StartupLoginTitleAndStartTap() => Run("Startup");
    [UnityTest] public IEnumerator FirstLaunchTapBeforeLoadingRevealsWithoutReturningToTitle() => Run("FirstLaunchDirect");
    [UnityTest] public IEnumerator ShopBoxCoversBlockUnderlyingShopInput()
    {
        var fixture = Type.GetType("ShopBoxRewardedAdPlayModeTests, Assembly-CSharp", true);
        yield return (IEnumerator)fixture.GetMethod("BoxCoversBlockShopRaycastsUntilTapped", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }
    [UnityTest] public IEnumerator TermsBeforeLoginAndLocalizedReentry() => Run("TermsAgreement");
    [UnityTest] public IEnumerator NormalDailyBossAndResultExit() => Run("Stages");

    static IEnumerator Run(string method)
    {
        Assert.That(Application.isPlaying, Is.True);
        var window = Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>()
            .FirstOrDefault(w => w.titleContent.text.Contains("Simulator") || w.titleContent.text == "Game");
        if (window != null) window.Focus();
        var fixture = Type.GetType("HeroLoadingIntegrationFrameValidation, Assembly-CSharp", true);
        yield return (IEnumerator)fixture.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
    }
}
#endif
