using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>Server season clock, run authorization and account-scoped durable score submissions.</summary>
public sealed class BossRankingClient : MonoBehaviour
{
    const string PendingPrefix = "boss.ranking.pending.v2.";
    BossRunSession session;
    RemotePlayerDataStore store;
    ProjectSBackendSettings settings;
    string storeEnvironment;
    string synchronizedIdentity;
    string runOwnerIdentity;
    string startRequestId;
    string startRequestSeason;
    double synchronizedAt;
    double nextRefreshAt;
    bool refreshing;
    bool applicationPaused;
    int refreshRevision;
    readonly SemaphoreSlim sendGate = new(1, 1);
    readonly CancellationTokenSource lifetime = new();

    [Serializable]
    sealed class PendingScore
    {
        public string seasonId;
        public string runId;
        public string requestId;
        public long score;
        public BossRecordLoadout recordLoadout;
        // Missing in legacy queues: keep those requests on the original wire format.
        public bool hasRecordLoadout;
    }

    [Serializable]
    sealed class PendingQueue
    {
        public List<PendingScore> items = new();
    }

    public BossSeasonResponse CurrentSeason { get; private set; }
    public bool IsSeasonUnavailable { get; private set; }
    public string SubmissionError { get; private set; }
    public event Action SeasonChanged;
    public bool IsConnected => BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.state != null;
    public string ConnectedIdentity => Identity();
    public double ServerNow => CurrentSeason == null ? 0
        : CurrentSeason.serverNow + Time.realtimeSinceStartupAsDouble - synchronizedAt;
    public bool HasSeason => CurrentSeason != null && synchronizedIdentity == Identity()
        && Time.realtimeSinceStartupAsDouble - synchronizedAt < 90;
    public bool IsCompatible => HasSeason && Settings != null
        && CurrentSeason.contentId == session?.Content?.ContentId
        && Mathf.Approximately(CurrentSeason.durationSeconds, session.Content.DurationSeconds)
        && Settings.ClientBuild >= CurrentSeason.minimumClientBuild;
    public bool CanStart => IsConnected && IsCompatible && CurrentSeason.status == "ACTIVE"
        && ServerNow >= CurrentSeason.startsAt
        && CurrentSeason.endsAt - ServerNow >= CurrentSeason.durationSeconds + 10;

    // Preparation already fetched and authorized the ticket. Do not require the
    // preview's 90-second freshness window or issue another request after choices.
    public bool CanBeginPreparedRun
    {
        get
        {
            string identity = Identity();
            BossContentConfig content = session?.Content;
            return identity != null && identity == runOwnerIdentity && identity == synchronizedIdentity
                && session != null && session.HasPreparedRunAuthorization
                && !string.IsNullOrEmpty(session.RunId) && session.RunSeasonId == session.SeasonId
                && CurrentSeason != null && !IsSeasonUnavailable && content != null
                && CurrentSeason.seasonId == session.RunSeasonId && CurrentSeason.contentId == content.ContentId
                && Mathf.Approximately(CurrentSeason.durationSeconds, content.DurationSeconds)
                && Settings != null && Settings.ClientBuild >= CurrentSeason.minimumClientBuild
                && CurrentSeason.status == "ACTIVE" && ServerNow >= CurrentSeason.startsAt
                && CurrentSeason.endsAt - ServerNow >= CurrentSeason.durationSeconds + 10;
        }
    }

    ProjectSBackendSettings Settings => settings != null ? settings : settings = Resources.Load<ProjectSBackendSettings>(ProjectSBackendSettings.ResourcesPath);

    public void Initialize(BossRunSession runSession)
    {
        if (session == runSession) return;
        if (session != null) session.PhaseChanged -= HandlePhaseChanged;
        session = runSession;
        if (session != null) session.PhaseChanged += HandlePhaseChanged;
        nextRefreshAt = 0;
        TryUseCachedRanking(out _);
    }

    void OnEnable() => BackendSession.StateChanged += HandleBackendChanged;
    void OnDisable() => BackendSession.StateChanged -= HandleBackendChanged;

    void HandleBackendChanged(BackendSessionState _)
    {
        if (synchronizedIdentity != Identity())
        {
            CurrentSeason = null;
            IsSeasonUnavailable = false;
            startRequestId = null;
            synchronizedIdentity = null;
            refreshRevision++;
            SeasonChanged?.Invoke();
        }
        nextRefreshAt = 0;
    }

    void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            applicationPaused = true;
        }
        else if (applicationPaused)
        {
            applicationPaused = false;
            CurrentSeason = null;
            IsSeasonUnavailable = false;
            BackendSession.BossRankings.Clear();
            refreshRevision++;
            nextRefreshAt = 0;
            SeasonChanged?.Invoke();
        }
    }

    void Update()
    {
        if (PlayerAccountReset.IsBlocking) return;
        if (IsConnected && session != null && session.Phase != BossRunPhase.Idle
            && !refreshing && Time.realtimeSinceStartupAsDouble >= nextRefreshAt)
            _ = RefreshVisibleSeasonAsync();
    }

    async Task RefreshVisibleSeasonAsync()
    {
        refreshing = true;
        nextRefreshAt = Time.realtimeSinceStartupAsDouble + 60;
        try { await LoadSeasonAsync(); }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            nextRefreshAt = Time.realtimeSinceStartupAsDouble + (IsSeasonUnavailable ? 60 : 10);
            Debug.LogWarning($"[BossRanking] Season refresh failed: {exception.Message}", this);
        }
        finally { refreshing = false; }
    }

    public async Task<BossSeasonResponse> LoadSeasonAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConnected || session?.Content == null) return null;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        using IDisposable overlay = PlayLoading.SuppressBackendRequestOverlay();
        string identity = Identity();
        int revision = ++refreshRevision;
        BossSeasonResponse result;
        try
        {
            result = await GetStore().LoadBossSeasonAsync(request.Token);
        }
        catch (RemotePlayerApiException exception) when (IsUnavailableResponse(exception))
        {
            if (identity != Identity() || revision != refreshRevision) return null;
            throw MarkSeasonUnavailable("GET /boss-season returned "
                + (exception.ErrorCode ?? $"HTTP {exception.StatusCode}"), exception);
        }
        request.Token.ThrowIfCancellationRequested();
        if (identity == Identity() && revision == refreshRevision)
            ApplySeason(result, identity);
        return identity == Identity() ? CurrentSeason : null;
    }

    void ApplySeason(BossSeasonResponse result, string identity, double? receivedAt = null)
    {
        if (!BossRankingCache.IsComplete(result))
            throw MarkSeasonUnavailable("the response is missing the season schedule or reward tiers");
        if (synchronizedIdentity == identity && CurrentSeason != null
            && (result.sequence < CurrentSeason.sequence || result.sequence == CurrentSeason.sequence
                && (result.version < CurrentSeason.version || result.serverNow < CurrentSeason.serverNow)))
            return;
        bool changed = IsSeasonUnavailable || synchronizedIdentity != identity || CurrentSeason == null
            || CurrentSeason.seasonId != result.seasonId || CurrentSeason.version != result.version;
        CurrentSeason = result;
        IsSeasonUnavailable = false;
        synchronizedIdentity = identity;
        // Preloading happens before Main loads. Preserve the actual receipt
        // time so opening a screen never restarts the season clock or freshness.
        synchronizedAt = receivedAt ?? Time.realtimeSinceStartupAsDouble;
        nextRefreshAt = synchronizedAt + (result.endsAt <= result.serverNow ? 5 : 60);
        session.ConfigureSeason(result.seasonId, Settings.Environment,
            BackendSession.HandshakeResult.Bootstrap.state.playerId);
        if (changed) SeasonChanged?.Invoke();
    }

    static bool IsUnavailableResponse(RemotePlayerApiException exception) => exception.StatusCode == 404
        || exception.ErrorCode == "BOSS_SEASON_NOT_CONFIGURED";

    InvalidOperationException MarkSeasonUnavailable(string reason, Exception cause = null)
    {
        bool changed = !IsSeasonUnavailable || CurrentSeason != null;
        IsSeasonUnavailable = true;
        CurrentSeason = null;
        BackendSession.BossRankings.Clear();
        nextRefreshAt = Time.realtimeSinceStartupAsDouble + 60;
        if (changed) SeasonChanged?.Invoke();
        return new InvalidOperationException(
            $"Boss season is unavailable in '{Settings?.Environment}': {reason}. "
            + "Deploy the boss-season backend and initialize the current season for this environment.", cause);
    }

    public async Task<bool> PrepareRunAsync(CancellationToken cancellationToken = default)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        string identity = Identity();
        if (identity == null) return false;
        if (RemoteEconomyCoordinator.Existing != null)
            await RemoteEconomyCoordinator.Existing.FlushPendingDevProgressionAsync(request.Token);
        await FlushPendingAsync(request.Token);
        request.Token.ThrowIfCancellationRequested();
        if (identity != Identity()) return false;
        await LoadSeasonAsync(request.Token);
        if (identity != Identity() || !CanStart) return false;
        if (startRequestId == null || startRequestSeason != CurrentSeason.seasonId)
        {
            startRequestId = Guid.NewGuid().ToString("D");
            startRequestSeason = CurrentSeason.seasonId;
        }
        BossRunStartResponse ticket;
        try
        {
            ticket = await GetStore().StartBossRunAsync(
                CurrentSeason.seasonId, CurrentSeason.contentId, startRequestId, request.Token);
        }
        catch (RemotePlayerApiException exception) when (exception.ErrorCode == "BOSS_RUN_ALREADY_FINISHED")
        {
            startRequestId = null;
            throw;
        }
        request.Token.ThrowIfCancellationRequested();
        if (identity != Identity() || !HasSeason || ticket.seasonId != CurrentSeason.seasonId
            || ServerNow >= CurrentSeason.endsAt) return false;
        if (!session.AuthorizeRun(ticket)) return false;
        startRequestId = null;
        runOwnerIdentity = identity;
        SubmissionError = null;
        return true;
    }

    public async Task<BossRankingResponse> LoadCurrentRankingAsync(bool forceRefresh = false)
    {
        if (!IsConnected || session?.Content == null) return null;
        using IDisposable overlay = PlayLoading.SuppressBackendRequestOverlay();
        await FlushPendingAsync();
        if (!IsConnected) return null;
        if (!forceRefresh && TryUseCachedRanking(out BossRankingResponse cached))
            return cached;
        string identity = Identity();
        BossRankingResponse result;
        try
        {
            result = await GetStore().LoadBossRankingAsync(lifetime.Token);
        }
        catch (RemotePlayerApiException exception) when (IsUnavailableResponse(exception))
        {
            if (identity != Identity()) return null;
            throw MarkSeasonUnavailable("GET /boss-ranking returned "
                + (exception.ErrorCode ?? $"HTTP {exception.StatusCode}"), exception);
        }
        if (identity != Identity()) return null;
        ApplySeason(result, identity);
        if (result.seasonId != CurrentSeason.seasonId || result.version < CurrentSeason.version
            || result.serverNow < CurrentSeason.serverNow) return null;
        if (result.seasonId == session.SeasonId)
            session.ObserveServerBest(result.myEntry?.score ?? 0);
        BackendSession.BossRankings.Store(identity, result, synchronizedAt);
        return result;
    }

    bool TryUseCachedRanking(out BossRankingResponse result)
    {
        result = null;
        if (!IsConnected || session?.Content == null
            || !BackendSession.BossRankings.TryGet(Identity(), Time.realtimeSinceStartupAsDouble,
                out BossRankingResponse cached, out double receivedAt))
            return false;
        ApplySeason(cached, Identity(), receivedAt);
        if (cached.seasonId != CurrentSeason.seasonId || cached.version < CurrentSeason.version
            || cached.serverNow < CurrentSeason.serverNow)
            return false;
        if (cached.seasonId == session.SeasonId)
            session.ObserveServerBest(cached.myEntry?.score ?? 0);
        result = cached;
        return true;
    }

    void HandlePhaseChanged(BossRunPhase phase)
    {
        if (phase == BossRunPhase.Finished && !string.IsNullOrEmpty(session.RunId) && !string.IsNullOrEmpty(runOwnerIdentity))
        {
            BackendSession.BossRankings.Clear();
            string key = PendingPrefix + runOwnerIdentity;
            EnqueueFinishedScore(key);
            _ = FlushPendingAsync();
        }
        else if (phase == BossRunPhase.Preview)
        {
            if (!HasSeason) nextRefreshAt = 0;
            _ = FlushPendingAsync();
        }
    }

    void EnqueueFinishedScore(string key)
    {
        PendingQueue queue = ReadQueue(key);
        if (queue.items.Exists(item => item.runId == session.RunId)) return;
        BossRecordLoadout recordLoadout = session.FinishedLoadout;
        queue.items.Add(new PendingScore { seasonId = session.RunSeasonId, runId = session.RunId,
            requestId = Guid.NewGuid().ToString("D"), score = session.CurrentScore,
            recordLoadout = recordLoadout, hasRecordLoadout = recordLoadout != null });
        SaveQueue(key, queue);
    }

    async Task FlushPendingAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConnected || session?.Content == null) return;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        using IDisposable overlay = PlayLoading.SuppressBackendRequestOverlay();
        try
        {
            await sendGate.WaitAsync(request.Token);
            try
            {
                string identity = Identity();
                string key = PendingPrefix + identity;
                while (identity == Identity() && IsConnected)
                {
                    PendingQueue queue = ReadQueue(key);
                    if (queue.items.Count == 0) break;
                    PendingScore pending = queue.items[0];
                    try
                    {
                        BossScoreSubmitResponse result = await GetStore().SubmitBossScoreAsync(
                            pending.seasonId, pending.runId, pending.score, pending.requestId,
                            pending.hasRecordLoadout ? pending.recordLoadout : null, request.Token);
                        if (identity == Identity()) BackendSession.BossRankings.Clear();
                        if (identity == Identity() && result.seasonId == session.SeasonId)
                            session.ObserveServerBest(result.bestScore);
                    }
                    catch (RemotePlayerApiException exception) when (IsFinalRejection(exception.ErrorCode))
                    {
                        if (identity != Identity()) return;
                        if (identity == Identity()) SubmissionError = exception.ErrorCode;
                        Debug.LogWarning($"[BossRanking] Submission rejected: {exception.ErrorCode}", this);
                    }
                    // Read again: a new run may have finished while this request was in flight.
                    queue = ReadQueue(key);
                    queue.items.RemoveAll(item => item.requestId == pending.requestId);
                    SaveQueue(key, queue);
                }
            }
            finally { sendGate.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            Debug.LogWarning($"[BossRanking] Score remains queued: {exception.Message}", this);
        }
    }

    static bool IsFinalRejection(string code) => code == "BOSS_RANKING_REMOVED" || code == "BOSS_SEASON_CLOSED"
        || code == "BOSS_SEASON_NOT_ACTIVE" || code == "BOSS_RUN_INVALID" || code == "REQUEST_ID_REUSE_MISMATCH"
        || code == "BOSS_RECORD_LOADOUT_INVALID";

    string Identity() => IsConnected && Settings != null
        ? Settings.Environment + "." + BackendSession.HandshakeResult.Bootstrap.state.playerId : null;

    static PendingQueue ReadQueue(string key)
    {
        string json = PlayerPrefs.GetString(key, string.Empty);
        PendingQueue result = string.IsNullOrEmpty(json) ? new PendingQueue() : JsonUtility.FromJson<PendingQueue>(json);
        result ??= new PendingQueue();
        result.items ??= new List<PendingScore>();
        return result;
    }

    static void SaveQueue(string key, PendingQueue queue)
    {
        if (PlayerAccountReset.IsBlocking) return;
        if (queue.items.Count == 0) PlayerPrefs.DeleteKey(key);
        else PlayerPrefs.SetString(key, JsonUtility.ToJson(queue));
        PlayerPrefs.Save();
    }

    RemotePlayerDataStore GetStore()
    {
        if (Settings == null || !Settings.IsConfigured)
            throw new InvalidOperationException("Boss backend settings are unavailable.");
        if (store == null || storeEnvironment != Settings.Environment)
        {
            store?.Dispose();
            store = new RemotePlayerDataStore(Settings);
            storeEnvironment = Settings.Environment;
        }
        return store;
    }

    void OnDestroy()
    {
        BackendSession.StateChanged -= HandleBackendChanged;
        if (session != null) session.PhaseChanged -= HandlePhaseChanged;
        lifetime.Cancel();
        store?.Dispose();
        // In-flight continuations still release the gate after cancellation.
    }
}
