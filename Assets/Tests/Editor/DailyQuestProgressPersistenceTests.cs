#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class DailyQuestProgressPersistenceTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly FieldInfo InstanceField = typeof(DailyQuest_Root).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
    readonly List<UnityEngine.Object> created = new();
    object previousInstance;
    float previousTimeScale;
    DailyQuest_Root quests;
    GameStateManager gameState;
    DailyQuestStateData progress;
    RecordingStore store;

    [SetUp]
    public void SetUp()
    {
        previousInstance = InstanceField.GetValue(null);
        previousTimeScale = Time.timeScale;
        quests = Component<DailyQuest_Root>();
        gameState = Component<GameStateManager>();
        InstanceField.SetValue(null, quests);
        var catalog = Track(ScriptableObject.CreateInstance<DailyQuestCatalogSO>());
        var definitions = new DailyQuestDefinition[5];
        var entries = new DailyQuestProgressData[5];
        var ids = new string[5];
        var types = new[] { DailyQuestObjectiveType.NormalMonsterKills, DailyQuestObjectiveType.EliteKills,
            DailyQuestObjectiveType.BossKills, DailyQuestObjectiveType.PlayTimeSeconds, DailyQuestObjectiveType.StageClears };
        for (int i = 0; i < definitions.Length; i++)
        {
            ids[i] = types[i].ToString();
            definitions[i] = new DailyQuestDefinition();
            Set(definitions[i], "questId", ids[i]);
            Set(definitions[i], "title", ids[i]);
            Set(definitions[i], "objectiveType", types[i]);
            Set(definitions[i], "targetCount", 1000);
            entries[i] = new DailyQuestProgressData { questId = ids[i] };
        }
        Set(catalog, "quests", definitions);
        Set(quests, "questCatalog", catalog);
        progress = new DailyQuestStateData
        {
            dayKey = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow),
            selectedQuestIds = ids,
            questProgress = entries
        };
        store = new RecordingStore(progress);
        Set(quests, "currentState", progress);
        Set(quests, "stateStore", store);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
        created.Clear();
        InstanceField.SetValue(null, previousInstance);
        Time.timeScale = previousTimeScale;
    }

    [TestCase(DailyQuestObjectiveType.NormalMonsterKills)]
    [TestCase(DailyQuestObjectiveType.EliteKills)]
    [TestCase(DailyQuestObjectiveType.BossKills)]
    public void ThousandKillsIncludingCompletionStayInMemoryUntilFlushed(DailyQuestObjectiveType objective)
    {
        for (int i = 0; i < 1000; i++) DailyQuest_Root.ReportProgress(objective);

        Assert.That(Entry(progress, objective).progress, Is.EqualTo(1000));
        Assert.That(store.SaveCount, Is.Zero, "Individual kills and quest completion must not serialize the state.");
        Assert.That(Entry(store.SavedState, objective).progress, Is.Zero);
        DailyQuest_Root.FlushPendingProgress();
        Assert.That(store.SaveCount, Is.EqualTo(1));
        Assert.That(Entry(store.SavedState, objective).progress, Is.EqualTo(1000));
        DailyQuest_Root.FlushPendingProgress();
        Assert.That(store.SaveCount, Is.EqualTo(1));
    }

    [TestCase(GameState.Clear)]
    [TestCase(GameState.GameOver)]
    [TestCase(GameState.Ready)]
    public void StageExitFlushesOnceEvenWhenQuestPanelIsInactive(GameState terminalState)
    {
        gameState.SetState(GameState.Playing);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 25);
        bool savedBeforeNotification = false;
        gameState.StateChanged += _ => savedBeforeNotification = store.SaveCount == 1;

        gameState.SetState(terminalState);

        Assert.That(quests.gameObject.activeInHierarchy, Is.False);
        Assert.That(savedBeforeNotification, Is.True);
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.NormalMonsterKills).progress, Is.EqualTo(25));
        gameState.SetState(terminalState);
        gameState.ReadyGame();
        Call(quests, "OnDisable");
        Call(quests, "OnDestroy");
        Assert.That(store.SaveCount, Is.EqualTo(1), "Returning to the lobby and closing UI must not resave unchanged data.");
    }

    [Test]
    public void GameplayPauseAndResumeKeepKillsPending()
    {
        gameState.SetState(GameState.Playing);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 10);
        gameState.PauseGame();
        gameState.ResumeGame();
        Assert.That(store.SaveCount, Is.Zero);
        gameState.GameOver();
        Assert.That(store.SaveCount, Is.EqualTo(1));
    }

    [Test]
    public void ApplicationPauseFlushesInactivePanelWithoutDuplicateLifecycleSaves()
    {
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 10);
        Call(gameState, "OnApplicationPause", false);
        Assert.That(store.SaveCount, Is.Zero);
        Call(gameState, "OnApplicationPause", true);
        Call(quests, "OnApplicationPause", true);
        Call(gameState, "OnApplicationQuit");
        Call(quests, "OnApplicationQuit");
        Assert.That(store.SaveCount, Is.EqualTo(1));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.NormalMonsterKills).progress, Is.EqualTo(10));
    }

    [Test]
    public void StateManagerDestructionFlushesPendingKills()
    {
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.EliteKills, 4);
        Call(gameState, "OnDestroy");
        Assert.That(store.SaveCount, Is.EqualTo(1));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.EliteKills).progress, Is.EqualTo(4));
    }

    [Test]
    public void NewKillsAfterAnEarlierFlushAreSavedAtTheNextExit()
    {
        gameState.SetState(GameState.Playing);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 10);
        gameState.ClearGame();
        gameState.ReadyGame();
        gameState.SetState(GameState.Playing);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 20);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        gameState.GameOver();
        Assert.That(store.SaveCount, Is.EqualTo(2));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.NormalMonsterKills).progress, Is.EqualTo(30));
    }

    [Test]
    public void ExistingPlayTimeSaveIncludesPendingKillsAndPreventsDuplicateExitSave()
    {
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 10);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.PlayTimeSeconds, 4);
        Assert.That(store.SaveCount, Is.Zero);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.PlayTimeSeconds, 1);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.PlayTimeSeconds).progress, Is.EqualTo(5));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.NormalMonsterKills).progress, Is.EqualTo(10));
        gameState.ClearGame();
        Assert.That(store.SaveCount, Is.EqualTo(1));
    }

    [Test]
    public void StageClearProgressStillSavesImmediatelyWithPendingKills()
    {
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.BossKills);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.StageClears);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.BossKills).progress, Is.EqualTo(1));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.StageClears).progress, Is.EqualTo(1));
        gameState.ClearGame();
        Assert.That(store.SaveCount, Is.EqualTo(1));
    }

    [Test]
    public void CompletingPlayTimeQuestStillSavesBeforeItsFiveSecondInterval()
    {
        Entry(progress, DailyQuestObjectiveType.PlayTimeSeconds).progress = 999;
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.PlayTimeSeconds);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.PlayTimeSeconds).progress, Is.EqualTo(1000));
    }

    [Test]
    public void UnchangedOrInvalidProgressDoesNotScheduleASave()
    {
        Entry(progress, DailyQuestObjectiveType.NormalMonsterKills).progress = 1000;
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.EliteKills, 0);
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.BossKills, -1);
        gameState.ReadyGame();
        Assert.That(store.SaveCount, Is.Zero);
    }

    [Test]
    public void FailedSaveKeepsProgressPendingForRetry()
    {
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 10);
        store.FailSave = true;
        Assert.Throws<IOException>(() => DailyQuest_Root.FlushPendingProgress());
        store.FailSave = false;
        DailyQuest_Root.FlushPendingProgress();
        Assert.That(store.SaveCount, Is.EqualTo(1));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.NormalMonsterKills).progress, Is.EqualTo(10));
    }

    [Test]
    public void DailyResetReplacesOldPendingProgressAndNewKillsRemainDeferred()
    {
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 10);
        progress.dayKey = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow.AddDays(-1));
        store.SavedState.dayKey = progress.dayKey;
        quests.PrepareRewardNotifications();
        Assert.That(store.SaveCount, Is.EqualTo(1), "A new day's quest selection must still be persisted.");
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.NormalMonsterKills, 3);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        DailyQuest_Root.FlushPendingProgress();
        Assert.That(store.SaveCount, Is.EqualTo(2));
        Assert.That(Entry(store.SavedState, DailyQuestObjectiveType.NormalMonsterKills).progress, Is.EqualTo(3));
    }

    T Component<T>() where T : Component
    {
        var host = Track(new GameObject(typeof(T).Name));
        host.SetActive(false);
        return host.AddComponent<T>();
    }

    T Track<T>(T value) where T : UnityEngine.Object { created.Add(value); return value; }
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    static void Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Private).Invoke(target, args);
    static DailyQuestProgressData Entry(DailyQuestStateData state, DailyQuestObjectiveType objective)
        => Array.Find(state.questProgress, entry => entry.questId == objective.ToString());

    sealed class RecordingStore : IDailyQuestStateStore
    {
        public int SaveCount;
        public bool FailSave;
        public DailyQuestStateData SavedState;
        public RecordingStore(DailyQuestStateData state) => SavedState = Copy(state);
        public DailyQuestStateData Load() => Copy(SavedState);
        public void Save(DailyQuestStateData state)
        {
            if (FailSave) throw new IOException("Test save failure.");
            SavedState = Copy(state);
            SaveCount++;
        }
        static DailyQuestStateData Copy(DailyQuestStateData state)
            => JsonUtility.FromJson<DailyQuestStateData>(JsonUtility.ToJson(state));
    }
}
#endif
