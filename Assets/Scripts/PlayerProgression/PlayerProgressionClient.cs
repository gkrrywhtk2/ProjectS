using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Server-owned battle progression, durable command retry, and receipt recovery.</summary>
public sealed class PlayerProgressionClient : MonoBehaviour
{
    static PlayerProgressionClient instance;
    readonly SemaphoreSlim commands = new(1, 1);
    readonly List<PlayerProgressionReceipt> pendingReceipts = new();
    IRemotePlayerProgressionDataStore store;
    RemoteBattleCommandOutbox outbox;
    RemoteBattleRun activeRun;
    Task initialization;
    string scope;
    bool initialized;
    bool recoveringReceipts;
    double retryAt;
    double nextPollAt;
    long appliedVersion = -1;
#if UNITY_INCLUDE_TESTS
    Func<string> testIdentity;
    Func<RemotePlayerProgressionResponse, Task> testProjection;

    public void ConfigureForTesting(IRemotePlayerProgressionDataStore dataStore, string environment, string playerId,
        string recoveryDirectory, Func<string> identityProvider = null,
        Func<RemotePlayerProgressionResponse, Task> projection = null, bool alreadyInitialized = true)
    {
        store = dataStore;
        scope = environment + ":" + playerId;
        testIdentity = identityProvider ?? (() => environment + ":" + playerId);
        testProjection = projection ?? (_ => Task.CompletedTask);
        outbox = new RemoteBattleCommandOutbox(recoveryDirectory, environment, playerId);
        initialized = alreadyInitialized;
    }
#endif

    public static bool UsesServerProgression => BackendSession.State == BackendSessionState.Ready;
    public static bool HasActiveRun => instance != null && instance.activeRun != null;
    public static PlayerProgressionClient Existing => instance;
    public static bool IsSynchronizing => instance != null && instance.initialization != null;
    // Initialization and battle responses replace the wallet, skills and stages together.
    internal static bool CanClaimStageRewards => instance != null && instance.initialized
        && !IsSynchronizing && !HasActiveRun && !instance.recoveringReceipts
        && instance.pendingReceipts.Count == 0 && instance.commands.CurrentCount > 0
        && instance.scope == instance.CurrentScope();
    public RemoteBattleRun ActiveRun => activeRun;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install() => SceneManager.sceneLoaded += OnSceneLoaded;

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "Main") GetOrCreate();
    }

    public static PlayerProgressionClient GetOrCreate()
    {
        if (instance != null) return instance;
        GameObject host = new(nameof(PlayerProgressionClient));
        instance = host.AddComponent<PlayerProgressionClient>();
        DontDestroyOnLoad(host);
        return instance;
    }

    void Update()
    {
        if (PlayerAccountReset.IsBlocking) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (!UsesServerProgression || now < retryAt || now < nextPollAt) return;
        nextPollAt = now + 0.25;
        GameStateManager game = FindFirstObjectByType<GameStateManager>();
        if (game == null || !game.IsReady || RemoteEconomyCoordinator.GetOrCreate().CurrentSnapshot == null) return;
        if (scope != CurrentScope())
        {
            if (commands.CurrentCount == 0 || initialization != null) return;
            BindIdentity();
        }
        if (!initialized && initialization == null) _ = InitializeInBackgroundAsync();
        else if (initialized && pendingReceipts.Count > 0 && !recoveringReceipts && activeRun == null
            && (BackendStartupLoadingView.Current == null || !BackendStartupLoadingView.Current.IsVisible))
            _ = RecoverReceiptsAsync();
    }

    async Task InitializeInBackgroundAsync()
    {
        try { await EnsureInitializedAsync(); }
        catch (Exception exception)
        {
            retryAt = Time.realtimeSinceStartupAsDouble + 30;
            Debug.LogWarning("[PlayerProgression] Synchronization will retry: " + exception.Message);
        }
    }

    string CurrentScope()
    {
#if UNITY_INCLUDE_TESTS
        if (testIdentity != null) return testIdentity();
#endif
        string playerId = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
        string environment = ProjectSBackendSettings.LoadFromResources()?.Environment;
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(environment))
            throw new InvalidOperationException("A server identity is required for player progression.");
        return environment + ":" + playerId;
    }

    void BindIdentity()
    {
        string current = CurrentScope();
        if (scope == current) return;
        if (commands.CurrentCount == 0)
            throw new OperationCanceledException("Waiting for the previous account's progression command to finish.");
        (store as IDisposable)?.Dispose();
        scope = current;
        var settings = ProjectSBackendSettings.LoadFromResources();
        store = new RemotePlayerDataStore(settings);
        outbox = new RemoteBattleCommandOutbox(Path.Combine(Application.persistentDataPath, "ProjectS", "battle-outbox"),
            settings.Environment, BackendSession.HandshakeResult.Bootstrap.state.playerId);
        activeRun = null;
        initialized = false;
        appliedVersion = -1;
        pendingReceipts.Clear();
    }

    public async Task EnsureInitializedAsync()
    {
        if (!CanSynchronize()) throw new InvalidOperationException("Player progression requires a connected session.");
        BindIdentity();
        if (initialized) return;
        if (initialization == null) initialization = InitializeCoreAsync();
        Task running = initialization;
        try { await running; }
        finally { if (initialization == running && running.IsCompleted) initialization = null; }
    }

    async Task InitializeCoreAsync()
    {
        await commands.WaitAsync();
        try
        {
            string expected = scope;
            foreach (RemoteBattleRunRequest pending in outbox.Load())
            {
                try { await ExecuteCoreAsync(pending, expected); }
                catch (RemotePlayerApiException error) when (IsDefinitive(error)) { outbox.Remove(pending.requestId); }
            }
            RemotePlayerProgressionResponse response = await store.LoadPlayerProgressionAsync();
            ValidateScope(expected);
            await ApplyAsync(response);
            activeRun = response.run;
            // Combat cannot resume after an app termination. Preparation is refunded;
            // a previously begun battle is abandoned without experience.
            if (activeRun != null && (activeRun.status == "PREPARING" || activeRun.status == "RUNNING"))
            {
                var recovery = new RemoteBattleRunRequest
                {
                    action = activeRun.status == "PREPARING" ? "cancel" : "settle",
                    requestId = Guid.NewGuid().ToString("N"), runId = activeRun.runId, finishReason = "GiveUp"
                };
                await ExecuteCoreAsync(recovery, expected);
            }
            activeRun = null;
            initialized = true;
        }
        finally { commands.Release(); }
    }

    public async Task<RemoteBattleRun> StartAsync(StageSpawnProfile profile, BossRunSession boss = null)
    {
        await EnsureInitializedAsync();
        var economy = RemoteEconomyCoordinator.Existing;
        if (economy != null)
        {
            if (economy.HasPendingStageRewards && !await economy.FlushLoadoutSaveAsync())
                throw new InvalidOperationException("Save stage rewards before starting a battle.");
            await economy.FlushPendingDevProgressionAsync();
        }
        if (profile == null) throw new ArgumentNullException(nameof(profile));
        if (recoveringReceipts || PlayerProgressionPresentation.IsPlaying)
            throw new InvalidOperationException("Finish progression synchronization before starting a battle.");
        await commands.WaitAsync();
        try
        {
            if (activeRun != null) throw new InvalidOperationException("A battle is already active.");
            var request = new RemoteBattleRunRequest
            {
                action = "start", requestId = Guid.NewGuid().ToString("N"),
                contentId = PlayerContentGate.GetContentId(profile), stageNumber = profile.StageNumber,
                stageLevel = profile.StageLevel, bossRunId = boss?.RunId, seasonId = boss?.RunSeasonId
            };
            var response = await ExecuteCoreAsync(request, scope);
            if (response.run == null || string.IsNullOrWhiteSpace(response.run.runId)
                || response.run.contentId != request.contentId || !MatchesProfile(response.run, profile))
                throw new InvalidOperationException("The server returned a different battle run.");
            activeRun = response.run;
            return activeRun;
        }
        finally { commands.Release(); }
    }

    public async Task AddExp10ForTestAsync()
    {
        // Keep the production API and release builds closed to this DEV tool.
        if ((!Application.isEditor && !Debug.isDebugBuild)
            || !CurrentScope().StartsWith("dev:", StringComparison.Ordinal))
            throw new InvalidOperationException("The online EXP test button is available only in DEV development sessions.");
        await EnsureInitializedAsync();
        if (activeRun != null)
            throw new InvalidOperationException("Return to the lobby before adding test EXP.");
#if UNITY_INCLUDE_TESTS
        if (testIdentity == null)
#endif
            // Preserve unsaved wallet, loadout and inventory before projecting
            // the authoritative progression response into all runtime managers.
            await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(
                RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured);
        await ExecuteAsync(new RemoteBattleRunRequest
        {
            action = "dev-add-exp10", requestId = Guid.NewGuid().ToString("N")
        });
    }

    public async Task BeginAsync()
    {
        if (activeRun == null) throw new InvalidOperationException("No prepared battle exists.");
        RemotePlayerProgressionResponse response = await ExecuteAsync(new RemoteBattleRunRequest
        {
            action = "begin", requestId = Guid.NewGuid().ToString("N"), runId = activeRun.runId
        });
        activeRun = response.run ?? activeRun;
        activeRun.status = "RUNNING";
    }

    public async Task CancelPreparationAsync()
    {
        if (outbox != null && outbox.Load().Count > 0)
        {
            initialized = false;
            await EnsureInitializedAsync();
        }
        if (activeRun == null) return;
        bool preparing = activeRun.status == "PREPARING";
        await ExecuteAsync(new RemoteBattleRunRequest
        {
            action = preparing ? "cancel" : "settle", requestId = Guid.NewGuid().ToString("N"),
            runId = activeRun.runId, finishReason = "GiveUp"
        });
        activeRun = null;
    }

    public async Task<PlayerProgressionReceipt> SettleAsync(StageSpawnProfile profile, ResultFinishReason finish,
        int elapsedSeconds, int completedWaves, int healthPermille, int validDamageEvents)
    {
        if (activeRun == null || activeRun.contentId != PlayerContentGate.GetContentId(profile)
            || !MatchesProfile(activeRun, profile))
            throw new InvalidOperationException("The battle result does not match a server run.");
        string runId = activeRun.runId;
        var response = await ExecuteAsync(new RemoteBattleRunRequest
        {
            action = "settle", requestId = RequestId("settle", runId), runId = runId,
            finishReason = finish.ToString(), elapsedSeconds = Math.Max(0, elapsedSeconds),
            completedWaves = Math.Max(0, completedWaves), healthPermille = Mathf.Clamp(healthPermille, 0, 1000),
            validDamageEvents = Math.Max(0, validDamageEvents)
        });
        if (response.receipt == null || response.receipt.runId != runId)
            throw new InvalidOperationException("The server omitted the battle progression receipt.");
        activeRun = null;
        return response.receipt;
    }

    public async Task AcknowledgeAsync(PlayerProgressionReceipt receipt)
    {
        if (receipt == null || string.IsNullOrWhiteSpace(receipt.receiptId)) return;
        await ExecuteAsync(new RemoteBattleRunRequest
        {
            action = "acknowledge", requestId = RequestId("ack", receipt.receiptId), receiptIds = new[] { receipt.receiptId }
        });
        pendingReceipts.RemoveAll(x => x.receiptId == receipt.receiptId);
    }

    async Task<RemotePlayerProgressionResponse> ExecuteAsync(RemoteBattleRunRequest request)
    {
        string expected = scope;
        ValidateScope(expected);
        await commands.WaitAsync();
        try { return await ExecuteCoreAsync(request, expected); }
        finally { commands.Release(); }
    }

    async Task<RemotePlayerProgressionResponse> ExecuteCoreAsync(RemoteBattleRunRequest request, string expected)
    {
        ValidateScope(expected);
        var sendingStore = store;
        var sendingOutbox = outbox;
        sendingOutbox.Enqueue(request);
        try
        {
            var response = await sendingStore.ExecuteBattleRunAsync(request);
            ValidateScope(expected);
            if (response == null) throw new InvalidOperationException("The server omitted player progression.");
            // These actions do not change progression or economy. Reprojecting
            // them would replace a prepared battle's runtime skill state.
            if (request.action != "begin" && request.action != "acknowledge") await ApplyAsync(response);
            sendingOutbox.Remove(request.requestId);
            return response;
        }
        catch (RemotePlayerApiException error) when (IsDefinitive(error))
        {
            sendingOutbox.Remove(request.requestId);
            initialized = false;
            throw;
        }
        catch { initialized = false; throw; }
    }

    async Task ApplyAsync(RemotePlayerProgressionResponse response)
    {
#if UNITY_INCLUDE_TESTS
        if (testProjection != null)
        {
            await testProjection(response);
            if (response.pendingReceipts != null)
                foreach (var receipt in response.pendingReceipts) AddReceipt(receipt);
            AddReceipt(response.receipt);
            return;
        }
#endif
        if (response == null || response.progression == null || response.snapshot == null)
            throw new InvalidOperationException("A complete authoritative progression snapshot is required.");
        RemotePlayerProgressionState progress = response.progression;
        if (progress.version >= appliedVersion)
        {
            var profile = response.snapshot.profileState?.profile
                ?? throw new InvalidOperationException("Player progression is missing its profile.");
            profile.level = progress.level;
            profile.exp = progress.exp;
            profile.progressionVersion = progress.version;
            profile.unlockedContentIds = progress.unlockedContentIds;
            await RemoteEconomyCoordinator.GetOrCreate().ApplyProgressionSnapshotAsync(
                response.snapshot, preservePendingBoxUpgrade: true);
            appliedVersion = progress.version;
            // Cosmetic conditions use the committed account level. Notify only
            // after every aggregate has been projected, avoiding intermediate saves.
            ProfileIconUnlockProgressNotifier.Notify(ProfileIconUnlockType.PlayerLevel);
        }
        if (response.pendingReceipts != null)
            foreach (var receipt in response.pendingReceipts) AddReceipt(receipt);
        AddReceipt(response.receipt);
    }

    void AddReceipt(PlayerProgressionReceipt receipt)
    {
        if (receipt == null || string.IsNullOrWhiteSpace(receipt.receiptId)) return;
        if (!pendingReceipts.Exists(x => x.receiptId == receipt.receiptId)) pendingReceipts.Add(receipt);
        var skills = FindFirstObjectByType<SkillProgressManager>(FindObjectsInactive.Include);
        skills?.MarkNewlyUnlocked(receipt.newSkillIds);
    }

    void ValidateScope(string expected)
    {
        if (!CanSynchronize() || expected != CurrentScope())
            throw new OperationCanceledException("The player identity changed during progression synchronization.");
    }

    bool CanSynchronize()
    {
#if UNITY_INCLUDE_TESTS
        if (testIdentity != null) return true;
#endif
        return UsesServerProgression;
    }

    static bool IsDefinitive(RemotePlayerApiException error) => error.StatusCode >= 400 && error.StatusCode < 500
        && error.StatusCode != 408 && error.StatusCode != 429 && error.ErrorCode != "PROGRESSION_CONFLICT";

    static bool MatchesProfile(RemoteBattleRun run, StageSpawnProfile profile) => profile != null
        && (profile.LocalOnlyResult ? run.stageNumber == 0 && run.stageLevel == 0
            : run.stageNumber == profile.StageNumber && run.stageLevel == profile.StageLevel);

    public static string RequestId(string action, string id)
    {
        using SHA256 hash = SHA256.Create();
        byte[] bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(action + ":" + id));
        byte[] guid = new byte[16];
        Array.Copy(bytes, guid, guid.Length);
        return new Guid(guid).ToString("N");
    }

    async Task RecoverReceiptsAsync()
    {
        recoveringReceipts = true;
        string expected = scope;
        try
        {
            await Task.Yield();
            // Wait for startup projection, then acknowledge recovered receipts
            // silently so reconnecting cannot replay a post-battle popup.
            while (BackendStartupLoadingView.Current != null && BackendStartupLoadingView.Current.IsVisible)
            {
                ValidateScope(expected);
                await Task.Yield();
            }
            foreach (var receipt in pendingReceipts.ToArray())
            {
                ValidateScope(expected);
                await AcknowledgeAsync(receipt);
            }
        }
        catch (Exception exception)
        {
            retryAt = Time.realtimeSinceStartupAsDouble + 30;
            Debug.LogWarning("[PlayerProgression] Receipt acknowledgement will retry: " + exception.Message);
        }
        finally { recoveringReceipts = false; }
    }

    public async Task AcknowledgePendingReceiptsAsync()
    {
        if (pendingReceipts.Count > 0 && !recoveringReceipts)
            await RecoverReceiptsAsync();
        if (pendingReceipts.Count > 0 || recoveringReceipts)
            throw new InvalidOperationException("Player progression receipt acknowledgement is still pending.");
    }

    public static PlayerProgressionReceipt MergeReceipts(PlayerProgressionReceipt[] receipts)
    {
        if (receipts == null || receipts.Length == 0) return null;
        Array.Sort(receipts, (left, right) => left.progressionVersion.CompareTo(right.progressionVersion));
        var first = receipts[0];
        var last = receipts[receipts.Length - 1];
        HashSet<string> contents = new(StringComparer.Ordinal);
        long earned = 0, applied = 0;
        foreach (var receipt in receipts)
        {
            earned += receipt.earnedExp;
            applied += receipt.appliedExp;
            foreach (var id in receipt.NewContentIds) contents.Add(id);
        }
        return new PlayerProgressionReceipt
        {
            beforeLevel = first.beforeLevel, beforeExp = first.beforeExp, afterLevel = last.afterLevel,
            afterExp = last.afterExp, earnedExp = (int)Math.Min(int.MaxValue, earned),
            appliedExp = (int)Math.Min(int.MaxValue, applied), newContentIds = new List<string>(contents).ToArray()
        };
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        (store as IDisposable)?.Dispose();
    }
}
