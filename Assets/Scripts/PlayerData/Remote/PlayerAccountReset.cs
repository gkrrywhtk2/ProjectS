using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public sealed class AccountResetRequest
{
    public string requestId;
    public string playerId;
}

[Serializable]
public sealed class AccountResetResponse
{
    public string requestId;
    public string playerId;
    public bool completed;
}

public interface IRemoteAccountResetDataStore
{
    Task<AccountResetResponse> ResetAccountAsync(AccountResetRequest request, CancellationToken cancellationToken = default);
}

[Serializable]
public sealed class AccountResetJournal
{
    public string environment;
    public string identityPoolId;
    public string identityId;
    public string playerId;
    public string requestId;
    public bool serverCompleted;
}

/// <summary>The journal is outside the account cache and survives both preferences clearing and app termination.</summary>
public sealed class AccountResetJournalStore
{
    readonly string path;
    public AccountResetJournalStore(string directory, string environment)
    {
        if (environment != "dev" && environment != "live") throw new ArgumentException("Unknown environment.");
        path = Path.Combine(directory, "account-reset-" + environment + ".json");
    }

    public AccountResetJournal Load()
    {
        if (!File.Exists(path)) return null;
        var value = JsonUtility.FromJson<AccountResetJournal>(File.ReadAllText(path));
        if (value == null || !Guid.TryParse(value.playerId, out _) || !Guid.TryParse(value.requestId, out _)
            || string.IsNullOrWhiteSpace(value.identityId) || string.IsNullOrWhiteSpace(value.identityPoolId))
            throw new InvalidDataException("Invalid account reset recovery journal.");
        return value;
    }

    public void Save(AccountResetJournal value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(JsonUtility.ToJson(value));
            writer.Flush();
            stream.Flush(true);
        }
        if (File.Exists(path)) File.Replace(temporary, path, null);
        else File.Move(temporary, path);
    }

    public void Remove() { if (File.Exists(path)) File.Delete(path); }
}

public sealed class AccountResetOperation
{
    readonly IRemoteAccountResetDataStore remote;
    readonly AccountResetJournalStore journalStore;
    readonly Action<AccountResetJournal> cleanup;

    public AccountResetOperation(IRemoteAccountResetDataStore remote, AccountResetJournalStore journalStore,
        Action<AccountResetJournal> cleanup)
    {
        this.remote = remote; this.journalStore = journalStore; this.cleanup = cleanup;
    }

    public async Task RunAsync(AccountResetJournal journal, CancellationToken cancellationToken = default)
    {
        var request = new AccountResetRequest { requestId = journal.requestId, playerId = journal.playerId };
        while (!journal.serverCompleted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AccountResetResponse result = await remote.ResetAccountAsync(request, cancellationToken);
            if (result == null || result.playerId != request.playerId || result.requestId != request.requestId)
                throw new InvalidDataException("The reset acknowledgement does not belong to this account/request.");
            if (!result.completed) { await Task.Yield(); continue; }
            journal.serverCompleted = true;
            journalStore.Save(journal); // Commit before deleting identity or files.
        }
        cleanup(journal); // Idempotent: repeat after interruption, including a cleanup failure.
    }
}

/// <summary>One process-wide boundary prevents old callbacks/queued writes crossing an account reset.</summary>
public static class PlayerAccountReset
{
    static CancellationTokenSource requests = new();
    static int activeRequests;
    static Task resetTask;
    public static bool IsBlocking { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        requests.Cancel(); requests.Dispose(); requests = new();
        activeRequests = 0; resetTask = null; IsBlocking = false;
    }

    public static IDisposable BeginRequest(string relativePath, CancellationToken cancellationToken, out CancellationToken token)
    {
        if (relativePath is "account-reset" or RemotePlayerDataStore.WithdrawalRoute or AppleLoginSession.LinkRoute or GoogleLoginSession.LinkRoute)
        { token = cancellationToken; return null; }
        ThrowIfBlocked();
        var scope = new RequestScope(cancellationToken, requests.Token);
        token = scope.Token;
        return scope;
    }

    sealed class RequestScope : IDisposable
    {
        readonly CancellationTokenSource source;
        public CancellationToken Token => source.Token;
        public RequestScope(CancellationToken token, CancellationToken resetToken)
        {
            source = CancellationTokenSource.CreateLinkedTokenSource(token, resetToken);
            activeRequests++;
        }
        public void Dispose() { source.Dispose(); activeRequests--; }
    }

    internal static async Task DrainRequestsForSessionChangeAsync()
    {
        requests.Cancel();
        while (activeRequests > 0) await Task.Yield();
        requests.Dispose();
        requests = new CancellationTokenSource();
    }

    public static void ThrowIfBlocked()
    {
        if (IsBlocking || GuestLoginSession.BlocksRequests)
            throw new OperationCanceledException("An account transition is pending; gameplay persistence is suspended.");
    }

    static AccountResetJournalStore JournalStore(ProjectSBackendSettings settings) =>
        new(Path.Combine(Application.persistentDataPath, "ProjectS"), settings.Environment);

    public static Task ResetCurrentAccountAsync()
    {
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active)
            throw new InvalidOperationException("Account reset is disabled during the isolated first-launch test.");
#endif
        if (resetTask != null) return resetTask;
        resetTask = ResetCoreAsync(false, CancellationToken.None);
        return AwaitResetAsync();
    }

    static async Task AwaitResetAsync()
    {
        try { await resetTask; }
        finally { resetTask = null; }
    }

    public static async Task RecoverBeforeBootstrapAsync(CancellationToken cancellationToken)
    {
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active) return;
#endif
        var settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null || JournalStore(settings).Load() == null) return;
        await ResetCoreAsync(true, cancellationToken);
    }

    static async Task ResetCoreAsync(bool reconnecting, CancellationToken cancellationToken)
    {
#if PROJECTS_INTERNAL_BILLING_TEST || PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        throw new InvalidOperationException("Account reset is unavailable in the internal billing test build.");
#else
        ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null || !settings.IsConfigured) throw new InvalidOperationException("A configured game server is required.");
        var storage = JournalStore(settings);
        AccountResetJournal journal = storage.Load();
        if (journal == null)
        {
            GuestLoginSession.ThrowIfGooglePlayPurchasePending();
            if (BackendSession.HandshakeResult?.Bootstrap?.capabilities?.accountReset != true)
                throw new InvalidOperationException("This server does not support account reset yet.");
            string player = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
            string identity = CognitoGuestIdentityStorage.Load(CognitoGuestCredentialProvider.CreateIdentityStorageKey(settings.IdentityPoolId));
            if (BackendSession.State != BackendSessionState.Ready || !Guid.TryParse(player, out _) || string.IsNullOrWhiteSpace(identity))
                throw new InvalidOperationException("Connect to the game server before resetting the account.");
            journal = new AccountResetJournal { environment = settings.Environment, identityPoolId = settings.IdentityPoolId,
                identityId = identity, playerId = player, requestId = Guid.NewGuid().ToString("D") };
            storage.Save(journal);
        }
        if (journal.environment != settings.Environment || journal.identityPoolId != settings.IdentityPoolId)
            throw new InvalidDataException("The reset journal belongs to another backend.");
        IsBlocking = true;
        requests.Cancel();
        while (activeRequests > 0) { cancellationToken.ThrowIfCancellationRequested(); await Task.Yield(); }
        if (!journal.serverCompleted)
        {
            string identity = CognitoGuestIdentityStorage.Load(CognitoGuestCredentialProvider.CreateIdentityStorageKey(settings.IdentityPoolId));
            if (identity != journal.identityId) throw new InvalidDataException("The pending reset identity changed.");
        }
        using var remote = new RemotePlayerDataStore(settings);
        await new AccountResetOperation(remote, storage, ClearLocalData).RunAsync(journal, cancellationToken);
        if (!reconnecting) return; // Keep the journal and persistence lock until the old scene is gone.
        storage.Remove();
        requests.Dispose(); requests = new();
        IsBlocking = false;
#endif
    }

    static void ClearLocalData(AccountResetJournal journal)
    {
        AccountResetLocalFiles.Clear(Application.persistentDataPath,
#if UNITY_EDITOR
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Docs")),
#else
            Application.persistentDataPath,
#endif
            journal.environment, journal.playerId);
        PlayerPrefs.DeleteAll();
        PlayerPrefs.Save();
    }
}

public static class AccountResetLocalFiles
{
    static readonly string[] LegacyFiles = { "currency.json", "hero_progress.json", "hero_runes.json", "rune_inventory.json",
        "skill_progress.json", "box_progress.json", "stage_progress.json", "user_profile.json" };

    public static void Clear(string persistentDirectory, string legacyDirectory, string environment, string playerId)
    {
        string cache = PlayerDataCacheDirectory.GetSaveDirectoryPathForServerPlayer(playerId, persistentDirectory);
        if (Directory.Exists(cache)) Directory.Delete(cache, true);
        new RemoteSnapshotSaveOutbox(environment, Path.Combine(persistentDirectory, "ProjectS", "snapshot-outbox")).ClearForAccountReset(playerId);
        if (environment == "dev")
        {
            new RemoteHeroTestPurchaseOutbox(Path.Combine(persistentDirectory, "ProjectS", "hero-test-outbox")).ClearForAccountReset(playerId);
            new RemoteEnergyTestPurchaseOutbox(Path.Combine(persistentDirectory, "ProjectS", "energy-test-outbox")).ClearForAccountReset(playerId);
        }
        new RemoteBattleCommandOutbox(Path.Combine(persistentDirectory, "ProjectS", "battle-outbox"), environment, playerId).ClearForAccountReset();
        new TutorialCommandOutbox(Path.Combine(persistentDirectory, "ProjectS", "tutorial-outbox"), environment, playerId).Clear();
        foreach (string file in LegacyFiles)
        {
            string path = Path.Combine(legacyDirectory, file);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
