using System;
using UnityEngine;

/// <summary>Reads verified ownership from memory. Raise Changed on Unity's main thread.</summary>
public interface IRewardedAdEntitlementProvider
{
    event Action Changed;
    bool IsResolved { get; }
    bool IsOwned { get; }
    bool CanSkipAd(string placementId);
}

/// <summary>Optional account-scoped bridge for the future ad-removal product.</summary>
public static class RewardedAdEntitlements
{
    static IRewardedAdEntitlementProvider provider;
    static RemoteGuestBootstrapResult account;
    static BackendSessionState accountState;
    static object registration;
    static Action<BackendSessionState> accountChanged;

    public static event Action Changed;

    public static bool CanRequestRewardedAds
    {
        get
        {
            bool livePackage = Application.identifier == GoogleLiveBillingTestPolicy.ProductionPackage;
            bool devPackage = Application.identifier == "com.ninedragonsgames.shootshoothero.dev";
            if (!livePackage && !devPackage) return true;
            // Wait for the environment's bootstrap before deciding whether
            // this account has a server-owned ad-removal entitlement.
            if (BackendSession.State != BackendSessionState.Ready) return false;
            return CanRequestForPlatform(Application.platform, livePackage, devPackage,
                BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveNoAds == true,
                BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevNoAds == true,
                BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox == true,
                BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true,
                IsCurrentProvider, provider?.IsResolved == true, provider?.IsOwned == true);
        }
    }

    public static bool IsLiveOwnershipUnresolved => Application.platform == RuntimePlatform.Android
        && Application.identifier == GoogleLiveBillingTestPolicy.ProductionPackage
        && (BackendSession.State != BackendSessionState.Ready
            || (BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveNoAds == true
                && (!IsCurrentProvider || !provider.IsResolved)));

    internal static bool CanRequestForPlatform(RuntimePlatform platform, bool livePackage, bool devPackage,
        bool googleLiveNoAds, bool googleDevNoAds, bool appleSandbox, bool appleLive,
        bool currentProvider, bool resolved, bool owned)
    {
        // Android and iOS can have the same application identifier. Google
        // Play's capability only requires a provider on Android; an iOS
        // provider, when installed, still controls its own entitlement.
        bool googleEntitlement = platform == RuntimePlatform.Android
            && (livePackage ? googleLiveNoAds : devPackage && googleDevNoAds);
        if (googleEntitlement) return currentProvider && resolved && !owned;
        if (platform == RuntimePlatform.IPhonePlayer && (devPackage || appleSandbox || appleLive))
            return (appleSandbox || appleLive) && currentProvider && resolved && !owned;
        if (platform == RuntimePlatform.IPhonePlayer && currentProvider) return resolved && !owned;
        return true;
    }

    public static bool CanSkipAd(string placementId) => provider != null
        && !(provider is UnityEngine.Object owner && owner == null)
        && accountState == BackendSession.State && ReferenceEquals(account, BackendSession.HandshakeResult)
        && provider.IsResolved && provider.IsOwned
        && RewardedAdClaimTransaction.IsValidPlacementId(placementId) && provider.CanSkipAd(placementId);

    static bool IsCurrentProvider => provider != null
        && !(provider is UnityEngine.Object owner && owner == null)
        && accountState == BackendSession.State && ReferenceEquals(account, BackendSession.HandshakeResult);

    // Register after login/ownership verification. Account transitions require a fresh registration.
    public static void SetProvider(IRewardedAdEntitlementProvider next)
    {
        DetachProvider();
        provider = next;
        account = BackendSession.HandshakeResult;
        accountState = BackendSession.State;
        if (provider != null)
        {
            provider.Changed += OnProviderChanged;
            var token = registration = new object();
            accountChanged = _ =>
            {
                // A login listener may already have registered the new account's verified provider.
                if (ReferenceEquals(registration, token)) SetProvider(null);
            };
            BackendSession.StateChanged += accountChanged;
        }
        RewardedAdPipeline.InvalidateForEntitlementChange();
        Changed?.Invoke();
    }

    static void OnProviderChanged()
    {
        RewardedAdPipeline.InvalidateForEntitlementChange();
        Changed?.Invoke();
    }

    static void DetachProvider()
    {
        if (provider != null) provider.Changed -= OnProviderChanged;
        if (accountChanged != null) BackendSession.StateChanged -= accountChanged;
        accountChanged = null;
        registration = null;
        provider = null;
        account = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        DetachProvider();
        accountState = default;
        Changed = null;
    }
}
