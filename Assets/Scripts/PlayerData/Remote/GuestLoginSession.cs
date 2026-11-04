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

    public static bool CanSignOut => !signingOut && BackendSession.State == BackendSessionState.Ready
        && !BlocksRequests && !PlayerAccountReset.IsBlocking && !CombatSessionContext.SuppressLobbyPresentation
        && !PlayerProgressionClient.HasActiveRun && !StageEntryLoading.IsVisible;

    internal static async Task<long> PrepareAppleLinkAsync(System.Threading.CancellationToken token)
    {
        if (!CanSignOut || AppleLoginSession.IsActive || BlocksRequests)
            throw new AppleLoginException("APPLE_ACCOUNT_CHANGED");
        var saved = await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, token);
        BlocksRequests = true;
        try { await PlayerAccountReset.DrainRequestsForSessionChangeAsync(); }
        catch { EndAppleLink(); throw; }
        return saved.snapshotVersion;
    }

    internal static void EndAppleLink() => BlocksRequests = false;

    internal static async Task RecoverCommittedAppleLinkAsync(ProjectSBackendSettings settings)
    {
        BlocksRequests = true;
        try
        {
            await PlayerAccountReset.DrainRequestsForSessionChangeAsync();
            await ReturnToTitleAsync(settings);
        }
        finally { BlocksRequests = false; }
    }

    static async Task ReturnToTitleAsync(ProjectSBackendSettings settings)
    {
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
            if (AppleLoginSession.IsActive) await AppleLoginSession.SignOutAsync(settings);
            await ReturnToTitleAsync(settings);
        }
        finally
        {
            BlocksRequests = false;
            signingOut = false;
        }
    }
}
