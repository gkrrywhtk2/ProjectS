using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Local session preference. The existing Cognito guest identity remains the account locator.</summary>
public static class GuestLoginSession
{
    static bool signingOut;
    internal static bool BlocksRequests { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { signingOut = false; BlocksRequests = false; }

    static string PreferenceKey(string poolId) => "ProjectS.GuestSession." + poolId;
    static string GuestTokenKey(string poolId) => "ProjectS.GuestWithdrawalSession." +
        CognitoGuestIdentityStorage.Load(CognitoGuestCredentialProvider.CreateIdentityStorageKey(poolId));

    internal static string GuestToken(string poolId) => CognitoGuestIdentityStorage.Load(GuestTokenKey(poolId));
    internal static void SaveGuestToken(string poolId, string token) =>
        CognitoGuestIdentityStorage.Save(GuestTokenKey(poolId), token);

    public static bool ShouldResume(string poolId)
    {
        if (string.IsNullOrWhiteSpace(poolId)) return false;
        // Existing installs already opted into the previous guest flow.
        // Explicit logout takes priority over that migration fallback.
        return PlayerPrefs.GetInt(PreferenceKey(poolId), 1) == 1
            && !string.IsNullOrEmpty(CognitoGuestIdentityStorage.Load(
                CognitoGuestCredentialProvider.CreateIdentityStorageKey(poolId)));
    }

    internal static void Remember(string poolId, bool signedIn)
    {
        PlayerPrefs.SetInt(PreferenceKey(poolId), signedIn ? 1 : 0);
        PlayerPrefs.Save();
    }

    internal static void ForgetLinkedGuest(string poolId)
    {
        Remember(poolId, false);
        CognitoGuestIdentityStorage.Delete(GuestTokenKey(poolId));
        CognitoGuestIdentityStorage.Delete(CognitoGuestCredentialProvider.CreateIdentityStorageKey(poolId));
    }

    public static bool CanSignOut => !signingOut && BackendSession.State == BackendSessionState.Ready
        && !BlocksRequests && !PlayerAccountReset.IsBlocking && !CombatSessionContext.SuppressLobbyPresentation
        && !PlayerProgressionClient.HasActiveRun && !StageEntryLoading.IsVisible;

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
        var saved = await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, token);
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
        if (!CanSignOut) throw new InvalidOperationException("The current session is not available.");
        if (!retry && RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
            await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(
                RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, token);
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

    public static async Task SignOutAsync()
    {
        if (!CanSignOut) return;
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
            if (PlayerAccountReset.IsBlocking || BackendSession.State != BackendSessionState.Ready)
                throw new InvalidOperationException("The current guest session is no longer available.");

            BlocksRequests = true;
            await PlayerAccountReset.DrainRequestsForSessionChangeAsync();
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
}
