using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Local session preference. The existing Cognito guest identity remains the account locator.</summary>
public static class GuestLoginSession
{
    static bool signingOut;
    static string pendingSessionNotice;
    internal static bool BlocksRequests { get; private set; }
    internal static bool IsChangingAccount => signingOut || BlocksRequests;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { signingOut = false; BlocksRequests = false; pendingSessionNotice = null; }

    internal static string ConsumePendingSessionNotice()
    {
        string notice = pendingSessionNotice;
        pendingSessionNotice = null;
        return notice;
    }

    static string PreferenceKey(string poolId) => "ProjectS.GuestSession." + poolId;
    static string GuestTokenKey(string poolId) => "ProjectS.GuestWithdrawalSession." +
        CognitoGuestIdentityStorage.Load(CognitoGuestCredentialProvider.CreateIdentityStorageKey(poolId));

    internal static string GuestToken(string poolId) => CognitoGuestIdentityStorage.Load(GuestTokenKey(poolId));
    internal static void SaveGuestToken(string poolId, string token) =>
        CognitoGuestIdentityStorage.Save(GuestTokenKey(poolId), token);

    /// <summary>True only before any login choice was ever stored on this install (explicit logout stores 0).</summary>
    public static bool IsFirstLaunch(string poolId)
    {
        if (string.IsNullOrWhiteSpace(poolId)) return false;
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active) return !EditorFirstLaunchTest.HasKey(PreferenceKey(poolId));
#endif
        return !PlayerPrefs.HasKey(PreferenceKey(poolId));
    }

    public static bool ShouldResume(string poolId)
    {
        if (string.IsNullOrWhiteSpace(poolId)) return false;
        // Existing installs already opted into the previous guest flow.
        // Explicit logout takes priority over that migration fallback.
        int preference = PlayerPrefs.GetInt(PreferenceKey(poolId), 1);
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active)
            preference = EditorFirstLaunchTest.GetString(PreferenceKey(poolId), "1") == "1" ? 1 : 0;
#endif
        return preference == 1
            && !string.IsNullOrEmpty(CognitoGuestIdentityStorage.Load(
                CognitoGuestCredentialProvider.CreateIdentityStorageKey(poolId)));
    }

    internal static void Remember(string poolId, bool signedIn)
    {
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active) { EditorFirstLaunchTest.SetString(PreferenceKey(poolId), signedIn ? "1" : "0"); return; }
#endif
        PlayerPrefs.SetInt(PreferenceKey(poolId), signedIn ? 1 : 0);
        PlayerPrefs.Save();
    }

    internal static void ForgetLinkedGuest(string poolId)
    {
        Remember(poolId, false);
        CognitoGuestIdentityStorage.Delete(GuestTokenKey(poolId));
        CognitoGuestIdentityStorage.Delete(CognitoGuestCredentialProvider.CreateIdentityStorageKey(poolId));
    }

    public static bool CanSignOut =>
#if PROJECTS_INTERNAL_BILLING_TEST || PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        // Trial purchases must remain bound to the original game account.
        false;
#else
        !signingOut && BackendSession.State == BackendSessionState.Ready
#if UNITY_EDITOR
        && !EditorFirstLaunchTest.Active
#endif
        && !BlocksRequests && !PlayerAccountReset.IsBlocking && !CombatSessionContext.SuppressLobbyPresentation
        && !PlayerProgressionClient.HasActiveRun && !StageEntryLoading.IsVisible;
#endif

    internal static async Task<long> PrepareAppleLinkAsync(System.Threading.CancellationToken token)
    {
        if (AppleLoginSession.IsActive || GoogleLoginSession.IsActive)
            throw new AppleLoginException("APPLE_ACCOUNT_CHANGED");
        return await PrepareProviderLinkAsync(token);
    }

    internal static async Task<long> PrepareProviderLinkAsync(System.Threading.CancellationToken token)
    {
        if (!CanSignOut)
            throw new InvalidOperationException("The current account cannot be linked.");
        ThrowIfGooglePlayPurchasePending();
        var saved = await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, token);
        ThrowIfGooglePlayPurchasePending();
        BlocksRequests = true;
        try { await PlayerAccountReset.DrainRequestsForSessionChangeAsync(); }
        catch { EndAppleLink(); throw; }
        return saved.snapshotVersion;
    }

    internal static void EndAppleLink() => BlocksRequests = false;

    internal static async Task RecoverCommittedProviderLinkAsync(ProjectSBackendSettings settings)
    {
        BlocksRequests = true;
        try
        {
            await PlayerAccountReset.DrainRequestsForSessionChangeAsync();
            ForgetLinkedGuest(settings.IdentityPoolId);
            await ReturnToTitleAsync(settings);
        }
        finally { BlocksRequests = false; }
    }

    internal static async Task<AccountWithdrawalReply> RequestWithdrawalAsync(ProjectSBackendSettings settings,
        AccountWithdrawalRequest request, bool retry, System.Threading.CancellationToken token)
    {
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        throw new InvalidOperationException("Account withdrawal is unavailable in the Google billing trial.");
#else
        if (!CanSignOut) throw new InvalidOperationException("The current session is not available.");
        ThrowIfGooglePlayPurchasePending();
        if (!retry && RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
            await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(
                RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, token);
        ThrowIfGooglePlayPurchasePending();
        BlocksRequests = true;
        try
        {
            await PlayerAccountReset.DrainRequestsForSessionChangeAsync();
            using var store = new RemotePlayerDataStore(settings);
            var reply = await store.SendWithdrawalAsync(request, token);
            if (reply == null || reply.deletionDueAt <= 0)
                throw new InvalidOperationException("The withdrawal receipt is missing.");
            Remember(settings.IdentityPoolId, false);
            AppleLoginSession.Clear(settings);
            GoogleLoginSession.Clear(settings);
            CognitoGuestIdentityStorage.Delete(GuestTokenKey(settings.IdentityPoolId));
            return reply;
        }
        catch { BlocksRequests = false; throw; }
#endif
    }

    internal static async Task ExitAfterWithdrawalAsync(ProjectSBackendSettings settings)
    {
        try { await ReturnToTitleAsync(settings); }
        finally { BlocksRequests = false; }
    }

    static async Task ReturnToTitleAsync(ProjectSBackendSettings settings)
    {
        AppleLoginSession.Clear(settings);
        GoogleLoginSession.Clear(settings);
        Remember(settings.IdentityPoolId, false);
        BackendSession.MarkSignedOut();
        if (RemoteEconomyCoordinator.Existing != null)
            UnityEngine.Object.Destroy(RemoteEconomyCoordinator.Existing.gameObject);
        if (PlayerProgressionClient.Existing != null)
            UnityEngine.Object.Destroy(PlayerProgressionClient.Existing.gameObject);
        await SceneManager.LoadSceneAsync(BackendStartupGate.StartupSceneName, LoadSceneMode.Single);
    }

    internal static async Task EndExpiredProviderSessionAsync(RemoteGuestBootstrapResult expectedSession)
    {
        if (signingOut || BlocksRequests || BackendSession.State != BackendSessionState.Ready
            || !ReferenceEquals(BackendSession.HandshakeResult, expectedSession)
            || (!GoogleLoginSession.IsActive && !AppleLoginSession.IsActive)) return;
        var settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null) return;
        signingOut = true;
        BlocksRequests = true;
        try
        {
            // Never upload an invalidated device's local progress. Pending
            // purchase journals remain available for a later sign-in.
            await PlayerAccountReset.DrainRequestsForSessionChangeAsync();
            if (ReferenceEquals(BackendSession.HandshakeResult, expectedSession))
            {
                // Expiry can also be caused by a rollout or an old credential,
                // so do not claim that every expired session was a conflict.
                pendingSessionNotice = "system.account.session_ended";
                try { await ReturnToTitleAsync(settings); }
                catch { pendingSessionNotice = null; throw; }
            }
        }
        finally { BlocksRequests = false; signingOut = false; }
    }

    public static async Task SignOutAsync()
    {
        if (!CanSignOut) return;
        ThrowIfGooglePlayPurchasePending();
        var settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null || !settings.IsConfigured)
            throw new InvalidOperationException("Configured backend settings are required.");
        signingOut = true;
        try
        {
            // Finish the old account's save while its session is still valid.
            if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
                await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(
                    RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured);
            ThrowIfGooglePlayPurchasePending();
            if (PlayerAccountReset.IsBlocking || BackendSession.State != BackendSessionState.Ready)
                throw new InvalidOperationException("The current guest session is no longer available.");

            BlocksRequests = true;
            await PlayerAccountReset.DrainRequestsForSessionChangeAsync();
            ThrowIfGooglePlayPurchasePending();
            if (AppleLoginSession.IsActive) await AppleLoginSession.RevokeSessionAsync(settings);
            else if (GoogleLoginSession.IsActive) await GoogleLoginSession.RevokeSessionAsync(settings);
            await ReturnToTitleAsync(settings);
        }
        finally
        {
            BlocksRequests = false;
            signingOut = false;
        }
    }

    internal static void ThrowIfGooglePlayPurchasePending()
    {
#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
        if (ProjectSRefundQA.IsBusy)
            throw new InvalidOperationException("Finish the Sandbox refund request before changing accounts.");
#endif
        if (RemoteEconomyCoordinator.Existing?.TestGemCommandBlocksCheckout == true)
            throw new InvalidOperationException("Finish the test game purchase before changing accounts.");
        if (GooglePlayTestPurchaseService.Existing?.BlocksAccountChanges == true)
            throw new InvalidOperationException("Finish the test purchase before changing accounts.");
        if (AppleSandboxPurchaseService.Existing?.BlocksAccountChanges == true)
            throw new InvalidOperationException("Finish the Apple Sandbox purchase before changing accounts.");
        string playerId = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
        string environment = ProjectSBackendSettings.LoadFromResources()?.Environment;
        if (environment == "live")
        {
            if (Guid.TryParse(playerId, out _) && new RemoteLiveGooglePlayIapOutbox().LoadAll(playerId).Count > 0)
                throw new InvalidOperationException("Finish live purchase recovery before changing accounts.");
            return;
        }
        if (environment != "dev") return;
        if (Guid.TryParse(playerId, out _) && new RemoteAppleIapOutbox().LoadAll(playerId).Count > 0)
            throw new InvalidOperationException("Finish Apple Sandbox purchase recovery before changing accounts.");
        if (Guid.TryParse(playerId, out _) && new RemoteGooglePlayIapOutbox().LoadAll(playerId).Count > 0)
            throw new InvalidOperationException("Finish the test purchase before changing accounts.");
        if (Guid.TryParse(playerId, out _) && new RemoteHeroTestPurchaseOutbox().Load(playerId) != null)
            throw new InvalidOperationException("Finish the test hero purchase before changing accounts.");
        if (Guid.TryParse(playerId, out _) && new RemoteEnergyTestPurchaseOutbox().Load(playerId) != null)
            throw new InvalidOperationException("Finish the test energy purchase before changing accounts.");
    }
}
