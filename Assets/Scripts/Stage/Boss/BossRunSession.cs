using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public enum BossRunPhase
{
    Idle,
    Preview,
    Running,
    Finished,
    Preparing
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
    HeroInGameLevel heroLevel;
    double totalBossDamage;
    string scoreCacheKey;
    bool hasRunAuthorization;
    string startingHeroId;
    int startingHeroLevel;
    BossRecordLoadout finishedLoadout;

    public string SeasonId { get; private set; }
    public string RunSeasonId { get; private set; }
    public string RunId { get; private set; }
    public bool HasPreparedRunAuthorization => Phase == BossRunPhase.Preparing && hasRunAuthorization;

    public BossContentConfig Content => content;
    public BossRunPhase Phase { get; private set; } = BossRunPhase.Idle;
    public long CurrentScore { get; private set; }
    public int ValidDamageEvents { get; private set; }
    public long BestScore => string.IsNullOrEmpty(scoreCacheKey) ? 0 : ReadBestScore(scoreCacheKey);
    public long PreviousBestScore { get; private set; }
    public BossRecordLoadout FinishedLoadout => BossRecordLoadout.CopyOf(finishedLoadout);
    public bool IsNewBest => Phase == BossRunPhase.Finished && CurrentScore > PreviousBestScore;
    public event Action<BossRunPhase> PhaseChanged;
    public event Action<long> ScoreChanged;

    public void ObserveServerBest(long score)
    {
        if (string.IsNullOrEmpty(scoreCacheKey))
            return;
        if (PlayerAccountReset.IsBlocking) return;
        PlayerPrefs.SetString(scoreCacheKey, Math.Max(0, score).ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
    }

    public void ConfigureSeason(string seasonId, string environment, string playerId)
    {
        if (Phase == BossRunPhase.Running)
            return;
        string nextScoreCacheKey = BestScoreKeyPrefix + environment + "." + playerId + "." + seasonId;
        // A background season refresh can arrive while the player is choosing
        // starting skills. Only that same account/environment/season may keep its ticket.
        bool preservePreparedAuthorization = Phase == BossRunPhase.Preparing && hasRunAuthorization
            && SeasonId == seasonId && RunSeasonId == seasonId && scoreCacheKey == nextScoreCacheKey;
        SeasonId = seasonId;
        scoreCacheKey = nextScoreCacheKey;
        hasRunAuthorization = preservePreparedAuthorization;
    }

    public bool AuthorizeRun(BossRunStartResponse ticket)
    {
        if (ticket == null || (Phase != BossRunPhase.Preview && Phase != BossRunPhase.Preparing) || ticket.seasonId != SeasonId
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
        if (Phase == BossRunPhase.Running || Phase == BossRunPhase.Preparing)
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
        if (!hasRunAuthorization || (Phase != BossRunPhase.Preview && Phase != BossRunPhase.Preparing)
            || content == null || content.BossData == null
            || profile == null || profile.RecordStageClearProgress || !profile.LocalOnlyResult
            || profile.PlayMode != StagePlayMode.TimedSurvival
            || !profile.EndImmediatelyAtDuration
            || !Mathf.Approximately(profile.TargetDurationSeconds, content.DurationSeconds))
            return false;

        observedGameState = FindFirstObjectByType<GameStateManager>();
        if (observedGameState == null)
            return false;

        hasRunAuthorization = false;
        heroLevel = FindFirstObjectByType<HeroInGameLevel>(FindObjectsInactive.Include);
        CaptureStartingHero();
        finishedLoadout = null;

        observedGameState.StateChanged -= HandleGameStateChanged;
        observedGameState.StateChanged += HandleGameStateChanged;
        UnbindBoss();
        totalBossDamage = 0d;
        ValidDamageEvents = 0;
        CurrentScore = 0;
        PreviousBestScore = BestScore;
        ScoreChanged?.Invoke(CurrentScore);
        SetPhase(BossRunPhase.Running);
        return true;
    }

    public bool TryPrepareRun()
    {
        StageSpawnProfile profile = content != null ? content.CombatProfile : null;
        if (Phase != BossRunPhase.Preview || content == null || content.BossData == null
            || profile == null || profile.RecordStageClearProgress || !profile.LocalOnlyResult
            || profile.PlayMode != StagePlayMode.TimedSurvival || !profile.EndImmediatelyAtDuration
            || !Mathf.Approximately(profile.TargetDurationSeconds, content.DurationSeconds))
            return false;

        hasRunAuthorization = false;
        RunSeasonId = null;
        RunId = null;
        UnbindBoss();
        StopObservingGameState();
        totalBossDamage = 0d;
        CurrentScore = 0;
        startingHeroId = null;
        startingHeroLevel = 0;
        finishedLoadout = null;
        ScoreChanged?.Invoke(CurrentScore);
        SetPhase(BossRunPhase.Preparing);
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
        heroLevel?.ConfigureBossProgression(false);
        CaptureFinishedLoadout();
        SetPhase(BossRunPhase.Finished);
        return true;
    }

    public void ResetToIdle()
    {
        hasRunAuthorization = false;
        UnbindBoss();
        StopObservingGameState();
        heroLevel?.ConfigureBossProgression(false);
        heroLevel = null;
        RunSeasonId = null;
        RunId = null;
        totalBossDamage = 0d;
        startingHeroId = null;
        startingHeroLevel = 0;
        finishedLoadout = null;
        CurrentScore = 0;
        ScoreChanged?.Invoke(CurrentScore);
        SetPhase(BossRunPhase.Idle);
    }

    void HandleBossDamage(Monster_Health boss, float amount)
    {
        if (Phase != BossRunPhase.Running || boss != activeBoss || observedGameState == null || !observedGameState.IsPlaying
            || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
            return;

        totalBossDamage += amount;
        ValidDamageEvents = Math.Min(int.MaxValue - 1, ValidDamageEvents) + 1;
        // Use the raw applied damage, before integer score rounding/capping.
        // Level-up choices pause combat, so finish recording this hit first.
        const long maximumScore = 999_999_999_999;
        long nextScore = totalBossDamage >= maximumScore
            ? maximumScore
            : (long)Math.Floor(totalBossDamage);
        if (nextScore != CurrentScore)
        {
            CurrentScore = nextScore;
            ScoreChanged?.Invoke(CurrentScore);
        }
        double experience = (double)amount * content.ExperiencePerDamage;
        if (experience > 0d && heroLevel != null)
            heroLevel.AddBossExperience(experience);
    }

    void CaptureStartingHero()
    {
        HeroManager manager = FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
        HeroData hero = manager != null ? manager.GetSelectedHeroData() : null;
        startingHeroId = hero != null ? hero.HeroId : null;
        startingHeroLevel = 0;
        if (string.IsNullOrEmpty(startingHeroId)) return;
        HeroProgressManager progress = FindFirstObjectByType<HeroProgressManager>(FindObjectsInactive.Include);
        HeroProgressData saved = progress != null
            ? progress.GetProgress(manager.HeroDataSO, startingHeroId) : null;
        if (saved != null) startingHeroLevel = saved.level;
    }

    void CaptureFinishedLoadout()
    {
        // Legacy/test runs without a selected hero can still submit their score.
        if (string.IsNullOrEmpty(startingHeroId) || startingHeroLevel < 1 || startingHeroLevel > 1000)
        {
            finishedLoadout = null;
            return;
        }
        SkillManager skills = FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        SkillTraitUpgradeManager traits = FindFirstObjectByType<SkillTraitUpgradeManager>(FindObjectsInactive.Include);
        if (skills == null || traits == null)
        {
            finishedLoadout = null;
            return;
        }
        List<BossRecordSkill> captured = new();
        HashSet<int> capturedIds = new();
        foreach (SkillManager.RuntimeSkillSlot slot in skills.RuntimeSkillSlots)
        {
            if (slot == null || !slot.IsUnlocked || !slot.IsActive) continue;
            int upgrades = traits.GetSkillTraitUpgradeCount(slot.SkillId);
            if (slot.SkillId < 0 || !capturedIds.Add(slot.SkillId) || upgrades < 0 || upgrades > 20)
            {
                finishedLoadout = null;
                return;
            }
            captured.Add(new BossRecordSkill { skillId = slot.SkillId,
                level = upgrades });
        }
        if (captured.Count < 1 || captured.Count > 5)
        {
            finishedLoadout = null;
            return;
        }
        captured.Sort((left, right) => left.skillId.CompareTo(right.skillId));
        finishedLoadout = new BossRecordLoadout { heroId = startingHeroId,
            heroLevel = startingHeroLevel, skills = captured.ToArray() };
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
