using System;
using System.Threading.Tasks;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

/// <summary>Owns the app-wide UMP flow and gates every rewarded-ad SDK request.</summary>
public static class RewardedAdConsentCoordinator
{
    static Task<bool> consentFlow;
    static Task<bool> adsInitialization;
    static bool privacyOptionsRequired;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    static bool showingPrivacyOptions;
#endif

    public static event Action PrivacyOptionsRequirementChanged;

    public static bool IsPrivacyOptionsRequired => privacyOptionsRequired;
    public static bool CanRequestAds
    {
        get
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            return consentFlow != null && consentFlow.Status == TaskStatus.RanToCompletion
                && ConsentInformation.CanRequestAds();
#else
            return true;
#endif
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRuntimeState()
    {
        consentFlow = null;
        adsInitialization = null;
        privacyOptionsRequired = false;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        showingPrivacyOptions = false;
#endif
        PrivacyOptionsRequirementChanged = null;
    }

    /// <summary>Call once at each mobile app launch, without blocking game startup.</summary>
    public static void GatherConsentAtLaunch()
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        _ = EnsureConsentFlowAsync();
#endif
    }

    /// <summary>Waits for the UMP decision before initializing Mobile Ads or loading an ad.</summary>
    public static async Task<bool> EnsureReadyForAdsAsync()
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        await EnsureConsentFlowAsync();
        if (!CanRequestAds) return false;
        adsInitialization ??= InitializeAdsAsync();
        return await adsInitialization;
#else
        adsInitialization ??= InitializeAdsAsync();
        return await adsInitialization;
#endif
    }

    static Task<bool> EnsureConsentFlowAsync()
    {
        if (consentFlow != null) return consentFlow;

        // UMP callbacks are queued to this dispatcher before MobileAds is
        // initialized. The SDK normally creates it from MobileAds.Instance,
        // but that initialization itself waits for the consent flow below.
        // Creating the Unity dispatcher does not initialize ads or request one.
        MobileAdsEventExecutor.Initialize();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        consentFlow = completion.Task;
        var request = new ConsentRequestParameters
        {
            // The intended Play audience excludes children under 13. This flag is
            // not an age check; regional consent is still collected through UMP.
            TagForUnderAgeOfConsent = false
        };

        ConsentInformation.Update(request, updateError => MobileAdsEventExecutor.ExecuteInUpdate(() =>
        {
            RefreshPrivacyOptionsRequirement();
            if (updateError != null)
            {
                Debug.LogWarning($"[AdPrivacy] Consent information update failed: {updateError.ErrorCode}");
                completion.TrySetResult(true);
                return;
            }

            ConsentForm.LoadAndShowConsentFormIfRequired(formError => MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                if (formError != null)
                    Debug.LogWarning($"[AdPrivacy] Consent form failed: {formError.ErrorCode}");
                RefreshPrivacyOptionsRequirement();
                // Resolving the flow and permission to request ads are separate:
                // privacy options can later change CanRequestAds in this session.
                completion.TrySetResult(true);
            }));
        }));

        return consentFlow;
    }

    static Task<bool> InitializeAdsAsync()
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        MobileAds.SetRequestConfiguration(new RequestConfiguration
        {
            // The audience includes teenagers. Apply teen-safe treatment to
            // every request until the app has a reliable per-user age signal.
            AgeRestrictedTreatment = AgeRestrictedTreatment.Teen,
            MaxAdContentRating = MaxAdContentRating.G
        });
        MobileAds.Initialize(status => completion.TrySetResult(status != null));
        return completion.Task;
    }

    static void RefreshPrivacyOptionsRequirement()
    {
        bool required = false;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        required = ConsentInformation.PrivacyOptionsRequirementStatus
            == PrivacyOptionsRequirementStatus.Required;
#endif
        if (privacyOptionsRequired == required) return;
        privacyOptionsRequired = required;
        PrivacyOptionsRequirementChanged?.Invoke();
    }

    public static void ShowPrivacyOptionsForm()
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (!privacyOptionsRequired || showingPrivacyOptions) return;
        showingPrivacyOptions = true;
        RewardedAdPipeline.InvalidateForPrivacyChange();
        ConsentForm.ShowPrivacyOptionsForm(formError => MobileAdsEventExecutor.ExecuteInUpdate(() =>
        {
            showingPrivacyOptions = false;
            if (formError != null)
                Debug.LogWarning($"[AdPrivacy] Privacy options form failed: {formError.ErrorCode}");
            RefreshPrivacyOptionsRequirement();
            RewardedAdPipeline.NotifyPrivacyChoiceUpdated();
        }));
#endif
    }
}
