#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class HeroInGameLevelBossTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> created = new();
    HeroInGameLevel level;
    ChoiceSkillManager choice;
    SkillTraitUpgradeManager upgrades;
    BossLevelTestSkillRuntime runtime;
    GameStateManager state;

    [SetUp]
    public void SetUp()
    {
        state = Create<GameStateManager>();
        runtime = Create<BossLevelTestSkillRuntime>();
        SkillManager skills = Create<SkillManager>();
        SkillDefinitionSO definition = ScriptableObject.CreateInstance<SkillDefinitionSO>();
        created.Add(definition);
        var slot = new SkillManager.RuntimeSkillSlot();
        Set(slot, "skillDefinition", definition);
        Set(slot, "runtimeManager", runtime);
        slot.SetState(true, true);
        Assert.That(skills.RegisterSkill(slot), Is.True);

        upgrades = Create<SkillTraitUpgradeManager>();
        Set(upgrades, "skillManager", skills);
        Set(upgrades, "skillTraitStates", new List<SkillTraitState> { new() });
        RandomSkillFrame frame = Create<RandomSkillFrame>();
        Set(frame, "useUiBorderEffect", false);
        Set(frame, "useCardEffects", false);
        choice = Create<ChoiceSkillManager>();
        Set(choice, "gameStateManager", state);
        Set(choice, "skillManager", skills);
        Set(choice, "skillTraitUpgradeManager", upgrades);
        Set(choice, "randomSkillFrame_Prefab", frame);
        level = Create<HeroInGameLevel>();
        Set(level, "choiceSkillManager", choice);
        level.ResetRuntimeState();
        level.ConfigureBossProgression(true);

        // Keep this fixture's damage-choice records out of other tests.
        SkillDamageRuntimeCache cache = Object.FindFirstObjectByType<SkillDamageRuntimeCache>();
        if (cache == null)
            created.Add(SkillDamageRuntimeCache.Instance.gameObject);
    }

    [TearDown]
    public void TearDown()
    {
        if (level != null)
            level.ResetRuntimeState();
        for (int index = created.Count - 1; index >= 0; index--)
            if (created[index] != null)
                Object.DestroyImmediate(created[index]);
        created.Clear();
        Time.timeScale = 1f;
    }

    [Test]
    public void StartingChoicesGrantThreeActualLevelsBeforePlayingAndKeepExperienceAtZero()
    {
        int playingTransitions = 0;
        state.StateChanged += next => playingTransitions += next == GameState.Playing ? 1 : 0;
        Task<bool> task = level.GrantStartingLevelUpsAsync(3, CancellationToken.None);
        for (int index = 0; index < 3; index++)
        {
            Assert.That(level.CurrentDisplayLevel, Is.EqualTo(index));
            Assert.That(task.IsCompleted, Is.False);
            TraitUpgradeCandidate oldCandidate = upgrades.CurrentCandidates[0];
            Choose();
            Assert.That(choice.ApplyCandidate(oldCandidate), Is.False, "A closed card cannot apply twice.");
            Assert.That(level.CurrentDisplayLevel, Is.EqualTo(index + 1));
            if (index < 2)
            {
                Assert.That(state.IsPaused, Is.True, "Keep the same pause between consecutive choices.");
                Assert.That(choice.IsChoiceEventOpen, Is.False, "The next choice is deferred until Update.");
                Tick();
            }
        }

        Assert.That(task.IsCompletedSuccessfully && task.Result, Is.True);
        Assert.That(level.CurrentLevel, Is.EqualTo(4));
        Assert.That(level.CurrentExp, Is.Zero);
        Assert.That(level.RequiredExpForCurrentLevel, Is.EqualTo(105f));
        Assert.That(state.IsReady, Is.True);
        Assert.That(playingTransitions, Is.Zero);
    }

    [Test]
    public void BossExperienceRetainsFractionsOverflowAndExperienceCollectedDuringAChoice()
    {
        FinishStartingChoices();
        state.SetState(GameState.Playing);
        level.AddExp(300.25f);
        level.AddExp(10.5f);
        Choose();
        Assert.That(level.CurrentDisplayLevel, Is.EqualTo(4));
        Assert.That(level.CurrentExp, Is.EqualTo(205.75f));
        Assert.That(state.IsPaused, Is.True);
        Tick();
        Choose();

        Assert.That(level.CurrentDisplayLevel, Is.EqualTo(5));
        Assert.That(level.CurrentExp, Is.EqualTo(75.75f));
        Assert.That(level.RequiredExpForCurrentLevel, Is.EqualTo(155f));
        Assert.That(state.IsPlaying, Is.True);
        Assert.That(level.IsWaitingForLevelUpChoice, Is.False);
    }

    [Test]
    public void OneLargeRewardDrainsSequentiallyAndStopsAtDisplayedLevelTwenty()
    {
        level.AddExp(100000f);
        for (int index = 0; index < 20; index++)
        {
            Choose();
            Tick();
        }
        Assert.That(level.CurrentDisplayLevel, Is.EqualTo(20));
        Assert.That(runtime.AppliedCount, Is.EqualTo(20));
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        Assert.That(level.IsWaitingForLevelUpChoice, Is.False);
        level.AddExp(100000f);
        Tick();
        Assert.That(runtime.AppliedCount, Is.EqualTo(20));
    }

    [Test]
    public void ExperienceAddedByALevelUpListenerQueuesTheNextChoiceWithoutReenteringClose()
    {
        FinishStartingChoices();
        bool added = false;
        level.LevelUp += _ =>
        {
            if (added)
                return;
            added = true;
            level.AddExp(130.5f);
        };
        level.AddExp(105f);
        Choose();
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        Assert.That(level.CurrentExp, Is.EqualTo(130.5f));
        Assert.That(state.IsPaused, Is.True);
        Tick();
        Choose();
        Assert.That(level.CurrentDisplayLevel, Is.EqualTo(5));
        Assert.That(level.CurrentExp, Is.EqualTo(0.5f));
    }

    [Test]
    public void DamageScaledDoublesPreservePartitionedExperienceAndRejectNonFiniteValues()
    {
        level.AddBossExperience(double.NaN);
        level.AddBossExperience(double.PositiveInfinity);
        level.AddBossExperience(-1d);
        Assert.That(level.CurrentExp, Is.Zero);
        double perHit = (double)1f * 0.01f;
        for (int index = 0; index < 10000; index++)
            level.AddBossExperience(perHit);
        float partitioned = level.CurrentExp;
        Assert.That(level.IsWaitingForLevelUpChoice, Is.True);

        level.ResetRuntimeState();
        level.ConfigureBossProgression(true);
        level.AddBossExperience((double)10000f * 0.01f);
        Assert.That(level.CurrentExp, Is.EqualTo(partitioned).Within(0.00000001f));
        Assert.That(level.IsWaitingForLevelUpChoice, Is.True);

        level.ConfigureBossProgression(false);
        level.AddBossExperience(123d);
        Assert.That(level.CurrentExp, Is.EqualTo(partitioned), "A terminal mode change keeps the last EXP display.");
    }

    [Test]
    public void CancellationCleansTheChoiceAndDoesNotCountItAsALevelUp()
    {
        using var cancellation = new CancellationTokenSource();
        Task<bool> task = level.GrantStartingLevelUpsAsync(3, cancellation.Token);
        Choose();
        Tick();
        cancellation.Cancel();
        Assert.That(task.IsCompletedSuccessfully && !task.Result, Is.True);
        Assert.That(level.CurrentDisplayLevel, Is.EqualTo(1));
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        Assert.That(level.IsWaitingForLevelUpChoice, Is.False);
        Assert.That(state.IsReady, Is.True);
    }

    [Test]
    public void ResetCancelsThePendingTaskAndRestoresOrdinaryStageExperienceRules()
    {
        Task<bool> task = level.GrantStartingLevelUpsAsync(3, CancellationToken.None);
        level.AddExp(999f);
        level.ResetRuntimeState();
        Assert.That(task.IsCompletedSuccessfully && !task.Result, Is.True);
        Assert.That(level.IsBossProgressionEnabled, Is.False);
        Assert.That(level.CurrentDisplayLevel, Is.Zero);
        Assert.That(level.CurrentExp, Is.Zero);
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        Set(level, "triggerChoiceEventOnLevelUp", false);
        level.AddExp(1000f);
        Assert.That(level.CurrentDisplayLevel, Is.EqualTo(1));
        Assert.That(level.CurrentExp, Is.Zero, "Ordinary stages retain their existing overflow behavior.");
    }

    [Test]
    public void MissingCandidatesAndExplicitCloseDoNotGrantStartingLevels()
    {
        runtime.HasCandidates = false;
        Task<bool> unavailable = level.GrantStartingLevelUpsAsync(3, CancellationToken.None);
        Assert.That(unavailable.IsCompletedSuccessfully && !unavailable.Result, Is.True);
        Assert.That(level.CurrentDisplayLevel, Is.Zero);
        Assert.That(choice.IsChoiceEventOpen, Is.False);

        runtime.HasCandidates = true;
        Task<bool> canceled = level.GrantStartingLevelUpsAsync(3, CancellationToken.None);
        choice.ClearFrames();
        Assert.That(canceled.IsCompletedSuccessfully && !canceled.Result, Is.True);
        Assert.That(level.CurrentDisplayLevel, Is.Zero);
    }

    [Test]
    public void TerminalStateCancellationNeverRestartsCombat()
    {
        level.AddExp(1000f);
        state.GameOver();
        level.ConfigureBossProgression(false);
        Tick();
        Assert.That(state.IsGameOver, Is.True);
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        Assert.That(level.IsWaitingForLevelUpChoice, Is.False);
    }

    void FinishStartingChoices()
    {
        Task<bool> task = level.GrantStartingLevelUpsAsync(3, CancellationToken.None);
        for (int index = 0; index < 3; index++)
        {
            Choose();
            Tick();
        }
        Assert.That(task.Result, Is.True);
    }

    void Choose()
    {
        Assert.That(choice.IsChoiceEventOpen, Is.True);
        Assert.That(upgrades.CurrentCandidates.Count, Is.GreaterThan(0));
        Assert.That(choice.ApplyCandidate(upgrades.CurrentCandidates[0]), Is.True);
    }

    void Tick() => typeof(HeroInGameLevel).GetMethod("Update", PrivateInstance).Invoke(level, null);

    T Create<T>() where T : Component
    {
        GameObject root = new(typeof(T).Name, typeof(RectTransform));
        root.SetActive(false);
        created.Add(root);
        return root.AddComponent<T>();
    }

    static void Set(object target, string field, object value) =>
        target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
}

#endif
