#if UNITY_INCLUDE_TESTS
using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class RewardedAdEntitlementsTests
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    static FieldInfo Session(string name) => typeof(BackendSession).GetField(name, Static);
    object oldState, oldAccount;
    IRewardedAdEntitlementProvider oldProvider;

    [SetUp]
    public void SetUp()
    {
        oldState = Session("state").GetValue(null);
        oldAccount = Session("handshakeResult").GetValue(null);
        oldProvider = (IRewardedAdEntitlementProvider)typeof(RewardedAdEntitlements).GetField("provider", Static).GetValue(null);
        RewardedAdEntitlements.SetProvider(null);
        Session("state").SetValue(null, BackendSessionState.Bypassed);
        Session("handshakeResult").SetValue(null, null);
    }

    [TearDown]
    public void TearDown()
    {
        RewardedAdEntitlements.SetProvider(null);
        Session("state").SetValue(null, oldState);
        Session("handshakeResult").SetValue(null, oldAccount);
        if (oldProvider != null) RewardedAdEntitlements.SetProvider(oldProvider);
    }

    [Test]
    public void WithoutAProductProviderAllPlacementsStillRequireAds()
    {
        foreach (string placement in new[] { "lobby_energy", "shop_box_normal", "shop_box_epic" })
            Assert.That(RewardedAdEntitlements.CanSkipAd(placement), Is.False);
    }

    [TestCase(RuntimePlatform.Android, true, false, true, false, false, false, false, false, false)]
    [TestCase(RuntimePlatform.Android, false, true, false, true, false, true, true, false, true)]
    [TestCase(RuntimePlatform.Android, false, true, false, true, false, true, true, true, false)]
    [TestCase(RuntimePlatform.IPhonePlayer, false, true, false, true, false, false, false, false, false)]
    [TestCase(RuntimePlatform.IPhonePlayer, true, false, true, false, false, false, false, false, true)]
    [TestCase(RuntimePlatform.IPhonePlayer, true, false, true, false, true, false, false, false, false)]
    [TestCase(RuntimePlatform.IPhonePlayer, true, false, true, false, true, true, false, false, false)]
    [TestCase(RuntimePlatform.IPhonePlayer, true, false, true, false, true, true, true, false, true)]
    [TestCase(RuntimePlatform.IPhonePlayer, true, false, true, false, true, true, true, true, false)]
    [TestCase(RuntimePlatform.IPhonePlayer, false, true, false, true, true, false, false, false, false)]
    [TestCase(RuntimePlatform.IPhonePlayer, false, true, false, true, true, true, false, false, false)]
    [TestCase(RuntimePlatform.IPhonePlayer, false, true, false, true, true, true, true, false, true)]
    [TestCase(RuntimePlatform.IPhonePlayer, false, true, false, true, true, true, true, true, false)]
    public void PlatformUsesOnlyItsOwnEntitlement(RuntimePlatform platform, bool live, bool dev,
        bool googleLive, bool googleDev, bool appleSandbox, bool provider, bool resolved, bool owned, bool expected)
    {
        var check = typeof(RewardedAdEntitlements).GetMethod("CanRequestForPlatform", Static);
        Assert.That(check.Invoke(null, new object[] { platform, live, dev, googleLive, googleDev, appleSandbox,
            false, provider, resolved, owned }), Is.EqualTo(expected));
    }

    [TestCase(false, false, false, false)]
    [TestCase(true, false, false, false)]
    [TestCase(true, true, true, false)]
    [TestCase(true, true, false, true)]
    public void IosProductionWaitsForCurrentAccountOwnership(bool provider, bool resolved, bool owned, bool expected)
    {
        var check = typeof(RewardedAdEntitlements).GetMethod("CanRequestForPlatform", Static);
        Assert.That(check.Invoke(null, new object[] { RuntimePlatform.IPhonePlayer, true, false,
            false, false, false, true, provider, resolved, owned }), Is.EqualTo(expected));
    }

    [Test]
    public void ProviderCanLimitItsBenefitToParticularPlacements()
    {
        RewardedAdEntitlements.SetProvider(new Provider { Placement = "shop_box_normal" });
        Assert.That(RewardedAdEntitlements.CanSkipAd("shop_box_normal"), Is.True);
        Assert.That(RewardedAdEntitlements.CanSkipAd("shop_box_epic"), Is.False);
        Assert.That(RewardedAdEntitlements.CanSkipAd("invalid placement"), Is.False);
    }

    [Test]
    public void OwnershipChangesNotifyButtonsAndReplacedProvidersAreDetached()
    {
        var first = new Provider(); var second = new Provider();
        int changes = 0;
        void Changed() => changes++;
        RewardedAdEntitlements.Changed += Changed;
        try
        {
            RewardedAdEntitlements.SetProvider(first);
            first.Owned = false; first.Notify();
            Assert.That(RewardedAdEntitlements.CanSkipAd("lobby_energy"), Is.False);
            RewardedAdEntitlements.SetProvider(second);
            int previous = changes;
            first.Notify();
            Assert.That(changes, Is.EqualTo(previous));
            second.Notify();
            Assert.That(changes, Is.EqualTo(previous + 1));
        }
        finally { RewardedAdEntitlements.Changed -= Changed; }
    }

    [Test]
    public void AnotherHandshakeCannotReuseThePreviousAccountsOwnership()
    {
        RewardedAdEntitlements.SetProvider(new Provider());
        Session("handshakeResult").SetValue(null, new RemoteGuestBootstrapResult(
            new RemotePlayerBootstrapResponse(), new RemoteEconomySnapshotResponse(),
            new RemoteBootstrapServerStateValidation(RemoteBootstrapServerStateStatus.ServerStateReady, false, true)));
        Assert.That(RewardedAdEntitlements.CanSkipAd("lobby_energy"), Is.False);
    }

    [Test]
    public void AccountTransitionClearsTheProviderEvenWhenOfflineStateIsTheSame()
    {
        var provider = new Provider();
        RewardedAdEntitlements.SetProvider(provider);
        typeof(BackendSession).GetMethod("MarkBypassed", Static).Invoke(null, null);
        provider.Notify();
        Assert.That(RewardedAdEntitlements.CanSkipAd("lobby_energy"), Is.False);
        RewardedAdEntitlements.SetProvider(provider);
        Assert.That(RewardedAdEntitlements.CanSkipAd("lobby_energy"), Is.True);
    }

    [Test]
    public void LoginListenerCanRegisterNewOwnershipBeforeTheOldAccountHandlerRuns()
    {
        void RegisterNewOwnership(BackendSessionState _) => RewardedAdEntitlements.SetProvider(
            new Provider { Placement = "shop_box_epic" });
        BackendSession.StateChanged += RegisterNewOwnership;
        try
        {
            RewardedAdEntitlements.SetProvider(new Provider { Placement = "shop_box_normal" });
            var next = new RemoteGuestBootstrapResult(new RemotePlayerBootstrapResponse(), new RemoteEconomySnapshotResponse(),
                new RemoteBootstrapServerStateValidation(RemoteBootstrapServerStateStatus.ServerStateReady, false, true));
            typeof(BackendSession).GetMethod("MarkReady", Static).Invoke(null, new object[] { next });
            Assert.That(RewardedAdEntitlements.CanSkipAd("shop_box_normal"), Is.False);
            Assert.That(RewardedAdEntitlements.CanSkipAd("shop_box_epic"), Is.True);
        }
        finally { BackendSession.StateChanged -= RegisterNewOwnership; }
    }

    [TestCase("ko", "보상 받기")]
    [TestCase("en", "Claim")]
    [TestCase("ja", "受け取る")]
    public void BypassCaptionUsesActualTranslationsAndTheExistingEnergyButtonStyle(string locale, string expected)
    {
        Scene scene = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        var originalLocale = LocalizationSettings.SelectedLocale;
        var canvas = new GameObject("ClaimCaption", typeof(RectTransform), typeof(Canvas));
        ((RectTransform)canvas.transform).sizeDelta = new Vector2(1170, 2532);
        try
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            LocalizationSettings.InitializationOperation.WaitForCompletion();
            LocalizationSettings.StringDatabase.GetTableAsync("Shop").WaitForCompletion();
            var source = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<EnergyPurchaseUI>(true))
                .Single().rewardedAdButton;
            var clone = UnityEngine.Object.Instantiate(source, canvas.transform);
            var rect = (RectTransform)clone.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = ((RectTransform)source.transform).rect.size;
            clone.gameObject.SetActive(true);
            RewardedAdEntitlements.SetProvider(new Provider());
            clone.Refresh();
            var caption = (TMP_Text)typeof(RewardedAdButton).GetField("buttonText", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(clone);
            caption.GetComponent<UiTextStyle>().Apply(locale);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            caption.ForceMeshUpdate(true, true);
            Assert.That(LocalizationSettings.StringDatabase.GetLocalizedString("Shop", "rewarded_ad.claim"), Is.EqualTo(expected));
            Assert.That(caption.text, Is.EqualTo(expected));
            Assert.That(caption.isTextOverflowing, Is.False, caption.rectTransform.rect.size.ToString());
            Assert.That(caption.textInfo.characterCount, Is.EqualTo(expected.Length));
            foreach (var character in caption.textInfo.characterInfo.Take(caption.textInfo.characterCount))
                Assert.That(character.character, Is.Not.EqualTo('\u25a1'));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(canvas);
            LocalizationSettings.SelectedLocale = originalLocale;
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    sealed class Provider : IRewardedAdEntitlementProvider
    {
        public bool Owned = true;
        public string Placement;
        public event Action Changed;
        public bool IsResolved => true;
        public bool IsOwned => Owned;
        public bool CanSkipAd(string placementId) => Owned && (Placement == null || Placement == placementId);
        public void Notify() => Changed?.Invoke();
    }
}
#endif
