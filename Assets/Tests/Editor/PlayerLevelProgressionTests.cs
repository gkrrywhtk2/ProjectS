#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class PlayerLevelProgressionTests
{
    [Test]
    public async Task DevExpClicksStayLocalUntilLevelUpThenUseOneSave()
    {
        GameObject root = new("DEV level boundary test");
        root.SetActive(false);
        var manager = root.AddComponent<UserProfileManager>();
        try
        {
            typeof(UserProfileManager).GetField("cachedData", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(manager, new UserProfileData { level = 1, exp = 0 });
            typeof(UserProfileManager).GetField("isLoaded", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, true);
            int requests = 0;
            SetDevSave(manager, () =>
            {
                requests++;
                manager.ApplyAuthoritativeProfile(new RemotePlayerState { profile = new RemotePlayerProfile
                { level = manager.Level, exp = manager.Exp, progressionVersion = requests } });
                return Task.CompletedTask;
            });
            for (int i = 0; i < 9; i++) await AddDevExp(manager);
            Assert.That(manager.Exp, Is.EqualTo(90));
            Assert.That(requests, Is.Zero);
            Assert.That(manager.HasPendingDevProgression, Is.True);
            await AddDevExp(manager);
            Assert.That(manager.Level, Is.EqualTo(2));
            Assert.That(manager.Exp, Is.Zero);
            Assert.That(requests, Is.EqualTo(1));
            Assert.That(manager.HasPendingDevProgression, Is.False);
            for (int i = 0; i < 13; i++) await AddDevExp(manager);
            Assert.That(requests, Is.EqualTo(1));
            await AddDevExp(manager);
            Assert.That(manager.Level, Is.EqualTo(3));
            Assert.That(requests, Is.EqualTo(2));
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public async Task DevExpLevelBoundaryFailureRetainsPendingProgressAndCapDoesNotKeepSending()
    {
        GameObject root = new("DEV level sync failure test"); root.SetActive(false);
        var manager = root.AddComponent<UserProfileManager>();
        try
        {
            var data = new UserProfileData { level = 4, exp = 241 };
            typeof(UserProfileManager).GetField("cachedData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, data);
            typeof(UserProfileManager).GetField("isLoaded", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, true);
            SetDevSave(manager, () => throw new System.IO.IOException("offline"));
            Assert.ThrowsAsync<System.IO.IOException>(async () => await AddDevExp(manager));
            Assert.That(manager.Level, Is.EqualTo(5)); Assert.That(manager.Exp, Is.EqualTo(1));
            Assert.That(manager.HasPendingDevProgression, Is.True);
            int saves = 0;
            manager.ApplyAuthoritativeProfile(new RemotePlayerState { profile = new RemotePlayerProfile { level = 30, exp = 0 } });
            SetDevSave(manager, () => { saves++; return Task.CompletedTask; });
            for (int i = 0; i < 20; i++) await AddDevExp(manager);
            Assert.That(saves, Is.Zero); Assert.That(manager.HasPendingDevProgression, Is.False);
        }
        finally { Object.DestroyImmediate(root); }
    }

    static Task AddDevExp(UserProfileManager manager) => (Task)typeof(UserProfileManager)
        .GetMethod("AddOnlineTestExpCoreAsync", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(manager, null);
    static void SetDevSave(UserProfileManager manager, System.Func<Task> save) => typeof(UserProfileManager)
        .GetField("testDevProgressionSave", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, save);

    [TestCase(99, 1, 99)]
    [TestCase(100, 2, 0)]
    [TestCase(330, 3, 90)]
    public void ExperienceCrossesExactBoundariesAndKeepsRemainder(int amount, int level, int exp)
    {
        PlayerLevelChange result = PlayerLevelRules.Grant(1, 0, amount);
        Assert.That(result.afterLevel, Is.EqualTo(level));
        Assert.That(result.afterExp, Is.EqualTo(exp));
        Assert.That(result.appliedExp, Is.EqualTo(amount));
    }

    [Test]
    public void MaximumLevelDiscardsOverflowButPreservesLegacyLevel()
    {
        PlayerLevelChange result = PlayerLevelRules.Grant(29, 4990, 100);
        Assert.That(result.afterLevel, Is.EqualTo(30));
        Assert.That(result.afterExp, Is.Zero);
        Assert.That(result.appliedExp, Is.EqualTo(10));
        Assert.That(result.awardedExp, Is.EqualTo(100));
        PlayerLevelChange legacy = PlayerLevelRules.Grant(42, 999, 100);
        Assert.That(legacy.afterLevel, Is.EqualTo(42));
        Assert.That(legacy.afterExp, Is.Zero);
        Assert.That(legacy.appliedExp, Is.Zero);
        Assert.That(PlayerLevelRules.GetRequiredExp(42), Is.Zero);
    }

    [Test]
    public void ExcessiveOrInvalidExperienceCannotOverflowOrCreateExtraLevels()
    {
        PlayerLevelChange result = PlayerLevelRules.Grant(1, 0, int.MaxValue);
        Assert.That(result.afterLevel, Is.EqualTo(30));
        Assert.That(result.appliedExp, Is.EqualTo(55680));
        Assert.That(PlayerLevelRules.Grant(-1, -1, -1).afterLevel, Is.EqualTo(1));
        Assert.That(PlayerLevelRules.Grant(-1, -1, -1).afterExp, Is.Zero);
    }

    [Test]
    public void ContentBoundaryAndGrandfatheredRightsAreIndependentOfNotifications()
    {
        Assert.That(PlayerContentAccess.IsUnlocked(PlayerContentAccess.DailyGold, 1), Is.False);
        Assert.That(PlayerContentAccess.IsUnlocked(PlayerContentAccess.DailyGem, 1), Is.False);
        Assert.That(PlayerContentAccess.IsUnlocked(PlayerContentAccess.DailyGold, 2), Is.True);
        Assert.That(PlayerContentAccess.IsUnlocked(PlayerContentAccess.DailyGem, 2), Is.True);
        Assert.That(PlayerContentAccess.IsUnlocked(PlayerContentAccess.SeasonBoss, 4), Is.False);
        Assert.That(PlayerContentAccess.IsUnlocked(PlayerContentAccess.SeasonBoss, 5), Is.True);
        Assert.That(PlayerContentAccess.IsUnlocked(PlayerContentAccess.DailyGem, 1,
            new[] { PlayerContentAccess.DailyGem }), Is.True);
        Assert.That(PlayerContentAccess.IsUnlocked("unknown", int.MaxValue, new[] { "unknown" }), Is.False);
        Assert.That(PlayerContentAccess.GetNewlyUnlockedContentIds(1, 5),
            Is.EqualTo(new[] { PlayerContentAccess.DailyGold, PlayerContentAccess.DailyGem, PlayerContentAccess.SeasonBoss }));
        Assert.That(PlayerContentAccess.GetNewlyUnlockedContentIds(1, 2),
            Is.EqualTo(new[] { PlayerContentAccess.DailyGold, PlayerContentAccess.DailyGem }));
        Assert.That(PlayerContentAccess.GetNewlyUnlockedContentIds(4, 5),
            Is.EqualTo(new[] { PlayerContentAccess.SeasonBoss }));
    }

    [Test]
    public void LockedPiecesAccumulateUntilTheExactPlayerLevelAndExistingOwnershipSurvives()
    {
        SkillDefinitionSO tornado = ScriptableObject.CreateInstance<SkillDefinitionSO>();
        try
        {
            SerializedObject definition = new(tornado);
            definition.FindProperty("skillId").intValue = 9;
            definition.ApplyModifiedPropertiesWithoutUndo();
            UserSkillCollectionData data = new()
            {
                skills = new List<SkillProgressData>
                {
                    new() { skillId = 9, isOwned = false, level = 1, exp = 5 }
                }
            };
            SkillProgressService service = new(new Store(data));
            service.LoadAndInitialize(new[] { tornado });
            Assert.That(service.TryAddExp(new[] { tornado }, 9, 100), Is.True);
            Assert.That(data.skills[0].isOwned, Is.False);
            Assert.That(service.ApplyPlayerLevelUnlocks(new[] { tornado }, 2), Is.Empty);
            Assert.That(service.ApplyPlayerLevelUnlocks(new[] { tornado }, 3), Is.EqualTo(new[] { 9 }));
            Assert.That(data.skills[0].exp, Is.EqualTo(105));
            data.skills[0].level = 6;
            Assert.That(service.ApplyPlayerLevelUnlocks(new[] { tornado }, 1), Is.Empty);
            Assert.That(data.skills[0].isOwned, Is.True);
            Assert.That(data.skills[0].level, Is.EqualTo(6));
        }
        finally { Object.DestroyImmediate(tornado); }
    }

    [Test]
    public void HeroStartingSkillPermissionNeverPromotesCommonOwnership()
    {
        SkillManager.RuntimeSkillSlot slot = new();
        slot.SetState(false, false);
        slot.SetHeroStartingSkill();
        Assert.That(slot.IsUnlocked, Is.True);
        Assert.That(slot.IsActive, Is.True);
        Assert.That(slot.IsCommonUnlocked, Is.False);
        slot.SetState(false, false);
        Assert.That(slot.IsUnlocked, Is.False);
        Assert.That(slot.IsHeroStartingSkill, Is.False);
    }

    [Test]
    public void ReleasedCatalogMatchesTheDesignAndKeepsElectricShockHidden()
    {
        int[] initial = { 0, 1, 3, 4, 5, 6 };
        foreach (int id in initial) Assert.That(PlayerContentAccess.GetSkillRequiredLevel(id), Is.EqualTo(1));
        Assert.That(PlayerContentAccess.GetSkillRequiredLevel(9), Is.EqualTo(3));
        Assert.That(PlayerContentAccess.GetSkillRequiredLevel(7), Is.EqualTo(5));
        Assert.That(PlayerContentAccess.GetSkillRequiredLevel(8), Is.EqualTo(7));
        Assert.That(PlayerContentAccess.GetSkillRequiredLevel(10), Is.EqualTo(10));
        Assert.That(PlayerContentAccess.IsSkillReleased(2), Is.False);
    }

    [Test]
    public void AcquisitionCandidatesFillThreeChoicesWhenNoTraitsAreAvailable()
    {
        GameObject root = new("PlayerLevelChoiceTest");
        List<SkillDefinitionSO> definitions = new();
        Random.State originalRandom = Random.state;
        try
        {
            SkillManager manager = root.AddComponent<SkillManager>();
            BossLevelTestSkillRuntime runtime = root.AddComponent<BossLevelTestSkillRuntime>();
            runtime.HasCandidates = false;
            SkillTraitUpgradeManager choices = root.AddComponent<SkillTraitUpgradeManager>();
            List<SkillTraitState> states = new();
            foreach (int id in new[] { 0, 1, 3, 9 })
            {
                SkillDefinitionSO definition = ScriptableObject.CreateInstance<SkillDefinitionSO>();
                definitions.Add(definition);
                SetField(definition, "skillId", id);
                SkillManager.RuntimeSkillSlot slot = new();
                SetField(slot, "skillDefinition", definition);
                SetField(slot, "runtimeManager", runtime);
                slot.SetState(id != 9, false);
                Assert.That(manager.RegisterSkill(slot), Is.True);
                SkillTraitState state = new();
                SetField(state, "skillId", id);
                states.Add(state);
            }
            SetField(choices, "skillManager", manager);
            SetField(choices, "skillTraitStates", states);
            Random.InitState(1203);
            for (int index = 0; index < 25; index++)
            {
                IReadOnlyList<TraitUpgradeCandidate> candidates = choices.GenerateUpgradeCandidates();
                Assert.That(candidates.Count, Is.EqualTo(3));
                foreach (TraitUpgradeCandidate candidate in candidates)
                    Assert.That(candidate.SkillId, Is.Not.EqualTo(9));
            }
        }
        finally
        {
            Random.state = originalRandom;
            Object.DestroyImmediate(root);
            foreach (SkillDefinitionSO definition in definitions) Object.DestroyImmediate(definition);
        }
    }

    static void SetField(object target, string field, object value) => target.GetType()
        .GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);

    sealed class Store : ISkillProgressDataStore
    {
        readonly UserSkillCollectionData data;
        public Store(UserSkillCollectionData value) { data = value; }
        public Task<UserSkillCollectionData> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(data);
        public Task SaveAsync(UserSkillCollectionData value, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
#endif
