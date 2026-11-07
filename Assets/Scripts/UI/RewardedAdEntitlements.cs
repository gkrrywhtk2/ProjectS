using System;
using UnityEngine;

/// <summary>Reads verified ownership from memory. Raise Changed on Unity's main thread.</summary>
public interface IRewardedAdEntitlementProvider
{
    event Action Changed;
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

    public static bool CanSkipAd(string placementId) => provider != null
        && !(provider is UnityEngine.Object owner && owner == null)
        && accountState == BackendSession.State && ReferenceEquals(account, BackendSession.HandshakeResult)
        && RewardedAdClaimTransaction.IsValidPlacementId(placementId) && provider.CanSkipAd(placementId);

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
        Changed?.Invoke();
    }

    static void OnProviderChanged() => Changed?.Invoke();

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
