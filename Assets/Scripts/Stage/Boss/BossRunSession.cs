using System;
using System.Globalization;
using UnityEngine;

public enum BossRunPhase
{
    Idle,
    Preview,
    Running,
    Finished
}

/// <summary>
/// Local boss run state. This component does not grant rewards, record stage clears,
/// spend currency, or call the remote economy coordinator.
/// </summary>
public sealed class BossRunSession : MonoBehaviour
{
    const string BestScoreKeyPrefix = "boss.server.best.";

    [SerializeField] private BossContentConfig content;
    GameStateManager observedGameState;
    Monster_Health activeBoss;
    double totalBossDamage;
    string scoreCacheKey;
    bool hasRunAuthorization;

    public string SeasonId { get; private set; }
    public string RunSeasonId { get; private set; }
    public string RunId { get; private set; }

    public BossContentConfig Content => content;
    public BossRunPhase Phase { get; private set; } = BossRunPhase.Idle;
    public long CurrentScore { get; private set; }
    public long BestScore => string.IsNullOrEmpty(scoreCacheKey) ? 0 : ReadBestScore(scoreCacheKey);
    public long PreviousBestScore { get; private set; }
    public bool IsNewBest => Phase == BossRunPhase.Finished && CurrentScore > PreviousBestScore;
    public event Action<BossRunPhase> PhaseChanged;
    public event Action<long> ScoreChanged;

    public void ObserveServerBest(long score)
    {
        if (string.IsNullOrEmpty(scoreCacheKey))
            return;
        PlayerPrefs.SetString(scoreCacheKey, Math.Max(0, score).ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
    }

    public void ConfigureSeason(string seasonId, string environment, string playerId)
    {
        if (Phase == BossRunPhase.Running)
            return;
        SeasonId = seasonId;
        scoreCacheKey = BestScoreKeyPrefix + environment + "." + playerId + "." + seasonId;
        hasRunAuthorization = false;
    }

    public bool AuthorizeRun(BossRunStartResponse ticket)
    {
        if (ticket == null || Phase != BossRunPhase.Preview || ticket.seasonId != SeasonId
            || ticket.contentId != content?.ContentId || string.IsNullOrEmpty(ticket.runId)
            || ticket.serverNow >= ticket.endsAt)
            return false;
        RunSeasonId = ticket.seasonId;
        RunId = ticket.runId;
        hasRunAuthorization = true;
        return true;
    }

    public void OpenPreview()
    {
        if (Phase == BossRunPhase.Running)
            return;

        SetPhase(BossRunPhase.Preview);
    }

    public void ClosePreview()
    {
        hasRunAuthorization = false;
        if (Phase == BossRunPhase.Preview || Phase == BossRunPhase.Finished)
            SetPhase(BossRunPhase.Idle);
    }

    public bool TryBeginRun()
    {
        StageSpawnProfile profile = content != null ? content.CombatProfile : null;
        if (!hasRunAuthorization || Phase != BossRunPhase.Preview || content == null || content.BossData == null
            || profile == null || profile.RecordStageClearProgress || !profile.LocalOnlyResult
            || profile.PlayMode != StagePlayMode.TimedSurvival || !profile.HasTimedSpawns
            || !profile.EndImmediatelyAtDuration
            || !Mathf.Approximately(profile.TargetDurationSeconds, content.DurationSeconds))
            return false;

        observedGameState = FindFirstObjectByType<GameStateManager>();
        if (observedGameState == null)
            return false;

        hasRunAuthorization = false;

        observedGameState.StateChanged -= HandleGameStateChanged;
        observedGameState.StateChanged += HandleGameStateChanged;
        UnbindBoss();
        totalBossDamage = 0d;
        CurrentScore = 0;
        PreviousBestScore = BestScore;
        ScoreChanged?.Invoke(CurrentScore);
        SetPhase(BossRunPhase.Running);
        return true;
    }

    public bool TryBindBoss(Monster_Health boss)
    {
        if (Phase != BossRunPhase.Running || boss == null || !boss.IsFixedBoss)
            return false;

        UnbindBoss();
        activeBoss = boss;
        activeBoss.DamageApplied += HandleBossDamage;
        return true;
    }

    public bool TryFinishRun()
    {
        if (Phase != BossRunPhase.Running)
            return false;

        UnbindBoss();
        StopObservingGameState();
        SetPhase(BossRunPhase.Finished);
        return true;
    }

    public void ResetToIdle()
    {
        hasRunAuthorization = false;
        UnbindBoss();
        StopObservingGameState();
        totalBossDamage = 0d;
        CurrentScore = 0;
        ScoreChanged?.Invoke(CurrentScore);
        SetPhase(BossRunPhase.Idle);
    }

    void HandleBossDamage(Monster_Health boss, float amount)
    {
        if (Phase != BossRunPhase.Running || boss != activeBoss
            || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
            return;

        totalBossDamage += amount;
        const long maximumScore = 999_999_999_999;
        long nextScore = totalBossDamage >= maximumScore
            ? maximumScore
            : (long)Math.Floor(totalBossDamage);
        if (nextScore == CurrentScore)
            return;

        CurrentScore = nextScore;
        ScoreChanged?.Invoke(CurrentScore);
    }

    void UnbindBoss()
    {
        if (activeBoss == null)
            return;

        activeBoss.DamageApplied -= HandleBossDamage;
        activeBoss = null;
    }

    void HandleGameStateChanged(GameState state)
    {
        if (Phase == BossRunPhase.Running
            && (state == GameState.Clear || state == GameState.GameOver))
            TryFinishRun();
    }

    void StopObservingGameState()
    {
        if (observedGameState == null)
            return;

        observedGameState.StateChanged -= HandleGameStateChanged;
        observedGameState = null;
    }

    void OnDestroy()
    {
        UnbindBoss();
        StopObservingGameState();
    }

    static long ReadBestScore(string key)
    {
        string saved = PlayerPrefs.GetString(key, "0");
        return long.TryParse(saved, NumberStyles.Integer, CultureInfo.InvariantCulture,
            out long score) ? Math.Max(0, score) : 0;
    }

    void SetPhase(BossRunPhase next)
    {
        if (Phase == next)
            return;

        Phase = next;
        PhaseChanged?.Invoke(next);
    }
}
