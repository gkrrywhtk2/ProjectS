using System;
using System.Threading.Tasks;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using UnityEngine;

public enum RewardedAdAvailability
{
    Idle,
    Loading,
    Ready,
    Showing,
    Failed
}

public sealed class RewardedAdPlacement
{
    public string Id { get; }
    public string AdUnitId { get; }

    public RewardedAdPlacement(string id, string adUnitId)
    {
        Id = id;
        AdUnitId = adUnitId;
    }
}

/// <summary>Shares one loaded ad and one active viewing across game placements.</summary>
public static class RewardedAdPipeline
{
    const double AdLifetimeSeconds = 55 * 60;
    const double LoadRetryDelaySeconds = 3;

    static RewardedAd cachedAd;
    static RewardedAdPlacement preparedPlacement;
    static object loadRequest;
    static TaskCompletionSource<bool> activeShow;
    static double loadedAt;
    static double retryAfter;

    public static event Action Changed;
    public static bool IsShowing => activeShow != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        cachedAd?.Destroy();
        cachedAd = null;
        preparedPlacement = null;
        loadRequest = null;
        activeShow?.TrySetResult(false);
        activeShow = null;
        loadedAt = retryAfter = 0;
        Changed = null;
    }

    public static RewardedAdAvailability GetAvailability(RewardedAdPlacement placement)
    {
        if (activeShow != null) return RewardedAdAvailability.Showing;
        if (placement != null && RewardedAdEntitlements.CanSkipAd(placement.Id))
            return RewardedAdAvailability.Ready;
        if (!RewardedAdEntitlements.CanRequestRewardedAds || !RewardedAdConsentCoordinator.CanRequestAds)
            return RewardedAdAvailability.Idle;
        if (!MatchesPreparedUnit(placement)) return RewardedAdAvailability.Idle;
        if (loadRequest != null) return RewardedAdAvailability.Loading;
        if (cachedAd != null && Time.realtimeSinceStartupAsDouble - loadedAt < AdLifetimeSeconds)
            return RewardedAdAvailability.Ready;
        return retryAfter > 0 ? RewardedAdAvailability.Failed : RewardedAdAvailability.Idle;
    }

    public static async void Prepare(RewardedAdPlacement placement, Func<bool> canLoad)
    {
        if (activeShow != null || loadRequest != null || !RewardedAdEntitlements.CanRequestRewardedAds || !canLoad()
            || GetAvailability(placement) == RewardedAdAvailability.Ready
            || (MatchesPreparedUnit(placement) && Time.realtimeSinceStartupAsDouble < retryAfter))
            return;

        cachedAd?.Destroy();
        cachedAd = null;
        preparedPlacement = placement;
        retryAfter = 0;
        var request = new object();
        loadRequest = request;
        Changed?.Invoke();
        try
        {
            bool initialized = await RewardedAdConsentCoordinator.EnsureReadyForAdsAsync();
            if (!ReferenceEquals(loadRequest, request)) return;
            if (!initialized || !RewardedAdEntitlements.CanRequestRewardedAds || !canLoad())
            {
                FinishLoad(request, null, !initialized);
                return;
            }

            RewardedAd.Load(placement.AdUnitId, new AdRequest(), (ad, error) =>
                MobileAdsEventExecutor.ExecuteInUpdate(() =>
                {
                    bool eligible = ReferenceEquals(loadRequest, request) && RewardedAdEntitlements.CanRequestRewardedAds && canLoad()
                        && RewardedAdConsentCoordinator.CanRequestAds;
                    if (eligible && error != null)
                        Debug.LogWarning($"[RewardedAd] {placement.Id} load failed: {error.GetCode()}");
                    if (!eligible || error != null)
                    {
                        ad?.Destroy();
                        ad = null;
                    }
                    FinishLoad(request, ad, eligible && (error != null || ad == null));
                }));
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[RewardedAd] {placement.Id} load failed: {exception.Message}");
            FinishLoad(request, null, true);
        }
    }

    static bool MatchesPreparedUnit(RewardedAdPlacement placement) => placement != null && preparedPlacement != null
        && !string.IsNullOrEmpty(placement.AdUnitId)
        && string.Equals(preparedPlacement.AdUnitId, placement.AdUnitId, StringComparison.Ordinal);

    static void FinishLoad(object request, RewardedAd ad, bool failed)
    {
        if (!ReferenceEquals(loadRequest, request)) return;
        loadRequest = null;
        cachedAd = ad;
        loadedAt = Time.realtimeSinceStartupAsDouble;
        retryAfter = failed ? loadedAt + LoadRetryDelaySeconds : 0;
        Changed?.Invoke();
    }

    internal static void InvalidateForPrivacyChange()
    {
        cachedAd?.Destroy();
        cachedAd = null;
        preparedPlacement = null;
        loadRequest = null;
        loadedAt = 0;
        retryAfter = 0;
        Changed?.Invoke();
    }

    internal static void InvalidateForEntitlementChange()
    {
        cachedAd?.Destroy();
        cachedAd = null;
        preparedPlacement = null;
        loadRequest = null;
        loadedAt = 0;
        retryAfter = 0;
        Changed?.Invoke();
    }

    internal static void NotifyPrivacyChoiceUpdated() => Changed?.Invoke();

    public static async Task TryShowAsync(RewardedAdPlacement placement, Func<Task> onEarned)
    {
        if (placement == null || onEarned == null || activeShow != null) return;
        // Keep ad-free behavior at the shared rewarded-ad boundary. Every
        // current and future placement that uses this pipeline keeps its
        // original reward callback without issuing an ad request.
        if (RewardedAdEntitlements.CanSkipAd(placement.Id))
        {
            await onEarned();
            return;
        }
        if (!RewardedAdEntitlements.CanRequestRewardedAds || !RewardedAdConsentCoordinator.CanRequestAds
            || GetAvailability(placement) != RewardedAdAvailability.Ready) return;

        RewardedAd ad = cachedAd;
        cachedAd = null;
        var closed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        activeShow = closed;
        Task reward = null;
        void OnClosed() => MobileAdsEventExecutor.ExecuteInUpdate(() => closed.TrySetResult(true));
        void OnFailed(AdError _) => MobileAdsEventExecutor.ExecuteInUpdate(() => closed.TrySetResult(false));
        ad.OnAdFullScreenContentClosed += OnClosed;
        ad.OnAdFullScreenContentFailed += OnFailed;
        try
        {
            Changed?.Invoke();
            if (!ad.CanShowAd()) return;
            ad.Show(_ => MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                if (reward != null || closed.Task.IsCompleted || activeShow != closed) return;
                try { reward = onEarned(); }
                catch (Exception exception) { reward = Task.FromException(exception); }
            }));
            bool displayed = await closed.Task;
            if (activeShow != closed) return;
            if (!displayed) retryAfter = Time.realtimeSinceStartupAsDouble + LoadRetryDelaySeconds;
            if (reward != null) await reward;
        }
        finally
        {
            ad.OnAdFullScreenContentClosed -= OnClosed;
            ad.OnAdFullScreenContentFailed -= OnFailed;
            ad.Destroy();
            if (activeShow == closed)
            {
                activeShow = null;
                Changed?.Invoke();
            }
        }
    }
}
