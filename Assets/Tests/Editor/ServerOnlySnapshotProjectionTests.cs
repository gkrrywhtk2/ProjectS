#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ServerOnlySnapshotProjectionTests
{
    readonly List<UnityEngine.Object> createdObjects = new();

    [SetUp]
    public void SetUp()
    {
        ResetBackendSession();
        MarkServerOnlySessionReady(CreateServerOnlyHandshakeResult());
    }

    [TearDown]
    public void TearDown()
    {
        for (int index = createdObjects.Count - 1; index >= 0; index--)
        {
            if (createdObjects[index] != null)
            {
                UnityEngine.Object.DestroyImmediate(createdObjects[index]);
            }
        }

        createdObjects.Clear();
        ResetBackendSession();
    }

    [Test]
    public async Task ServerOnlySnapshot_ProjectsManagersWithoutReadingOrWritingInjectedLocalStores()
    {
        CountingCurrencyStore currencyStore = new();
        CurrencyManager currencyManager = CreateComponent<CurrencyManager>();
        currencyManager.SetDataStore(currencyStore);
        await currencyManager.LoadAsync();

        CountingUserProfileStore profileStore = new();
        UserProfileManager profileManager = CreateComponent<UserProfileManager>();
        profileManager.SetDataStore(profileStore);
        await profileManager.LoadAsync();

        HeroData shuri = CreateHero(NewPlayerBaselineV1.DefaultSelectedHeroId);
        CountingHeroProgressStore heroStore = new();
        HeroProgressManager heroProgressManager = CreateComponent<HeroProgressManager>();
        heroProgressManager.SetDataStore(heroStore);
        UserHeroCollectionData heroes = heroProgressManager.EnsureLoaded(new[] { shuri });

        CountingSkillProgressStore skillStore = new();
        SkillProgressManager skillProgressManager = CreateComponent<SkillProgressManager>();
        skillProgressManager.SetDataStore(skillStore);
        UserSkillCollectionData skills = skillProgressManager.EnsureLoaded(null);

        CountingStageProgressStore stageStore = new();
        StageProgressManager stageProgressManager = CreateComponent<StageProgressManager>();
        stageProgressManager.SetDataStore(stageStore);
        UserStageProgressData stages = await stageProgressManager.EnsureLoadedAsync();

        CountingRuneEquipStore runeEquipStore = new();
        CountingRuneInventoryStore runeInventoryStore = new();
        RuneManager runeManager = CreateComponent<RuneManager>();
        runeManager.runeDatas = Array.Empty<RuneData>();
        runeManager.SetDataStores(runeEquipStore, runeInventoryStore);
        await runeManager.LoadAsync();

        CountingBoxProgressStore boxStore = new();
        BoxProgressManager boxProgressManager = CreateComponent<BoxProgressManager>();
        boxProgressManager.SetDataStore(boxStore);
        await boxProgressManager.LoadAsync(fillHealth: false);

        Assert.That(currencyManager.Gold, Is.EqualTo(123));
        Assert.That(currencyManager.Gem, Is.EqualTo(45));
        Assert.That(currencyManager.NormalKey, Is.EqualTo(7));
        Assert.That(currencyManager.EpicKey, Is.EqualTo(8));
        Assert.That(currencyManager.DungeonKey, Is.EqualTo(9));
        Assert.That(currencyManager.NowEnerge, Is.EqualTo(10));
        Assert.That(currencyManager.MaxEnerge, Is.EqualTo(NewPlayerBaselineV1.DefaultMaxEnergy));
        Assert.That(profileManager.Uid, Is.EqualTo("server-only-test-player"));
        Assert.That(profileManager.UserName, Is.EqualTo("Server Player"));
        Assert.That(heroes.selectedHeroId, Is.EqualTo(NewPlayerBaselineV1.DefaultSelectedHeroId));
        Assert.That(heroes.heroes, Has.Count.EqualTo(1));
        Assert.That(heroes.heroes[0].isOwned, Is.True);
        Assert.That(heroes.heroes[0].level, Is.EqualTo(3));
        Assert.That(skills.skills, Has.Count.EqualTo(1));
        Assert.That(skills.skills[0].level, Is.EqualTo(2));
        Assert.That(stages.stages, Has.Count.EqualTo(1));
        Assert.That(stages.stages[0].stageNumber, Is.EqualTo(2));
        Assert.That(runeManager.InventoryCount, Is.Zero);
        Assert.That(boxProgressManager.Level, Is.EqualTo(4));
        Assert.That(boxProgressManager.SelectedSkinId, Is.EqualTo(NewPlayerBaselineV1.DefaultBoxSkinId));

        await currencyManager.SaveAsync();
        await profileManager.SaveAsync();
        await heroProgressManager.SaveAsync(new[] { shuri });
        await skillProgressManager.SaveAsync(null);
        await stageProgressManager.SaveAsync();
        await runeManager.SaveAsync();
        await boxProgressManager.SaveAsync();

        AssertStoreWasNeverUsed(currencyStore);
        AssertStoreWasNeverUsed(profileStore);
        AssertStoreWasNeverUsed(heroStore);
        AssertStoreWasNeverUsed(skillStore);
        AssertStoreWasNeverUsed(stageStore);
        Assert.That(stageStore.ExistsCount, Is.Zero, "CountingStageProgressStore unexpectedly inspected local data.");
        AssertStoreWasNeverUsed(runeEquipStore);
        AssertStoreWasNeverUsed(runeInventoryStore);
        AssertStoreWasNeverUsed(boxStore);
    }

    [Test]
    public void ServerOnlySnapshotAccessor_RejectsNonServerOnlySessions()
    {
        ResetBackendSession();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => BackendSession.GetServerOnlyEconomySnapshotOrThrow());

        Assert.That(exception.Message, Does.Contain("server-only"));
    }

    [Test]
    public void ProfileIconEditsRemainLocalAndSurviveOlderSnapshotsUntilConfirmed()
    {
        var manager = CreateComponent<UserProfileManager>();
        var coordinatorBefore = RemoteEconomyCoordinator.Existing;
        manager.CurrentProfile.unlockedProfileIconIds.Add("0");
        Assert.That(manager.UnlockProfileIcon("7"), Is.True);
        Assert.That(manager.EquipProfileIcon("7"), Is.True);
        Assert.That(RemoteEconomyCoordinator.Existing, Is.SameAs(coordinatorBefore),
            "An icon edit must not start an immediate snapshot save.");

        RemoteEconomySnapshotResponse sent = IconSnapshot(manager.CurrentProfile);
        Assert.That(manager.UnlockProfileIcon("8"), Is.True);
        Assert.That(manager.EquipProfileIcon("8"), Is.True);
        UserProfileManager.ConfirmSavedProfileIcons(sent, sent);

        var olderState = IconSnapshot(new UserProfileData
        {
            equippedProfileIconId = "0", unlockedProfileIconIds = new List<string> { "0", "9" },
            highestCombatPower = 50
        }).profileState;
        manager.ApplyAuthoritativeProfile(olderState);
        Assert.That(manager.EquippedProfileIconId, Is.EqualTo("8"));
        Assert.That(manager.CurrentProfile.unlockedProfileIconIds, Is.EquivalentTo(new[] { "0", "7", "8", "9" }));
        Assert.That(manager.CurrentProfile.highestCombatPower, Is.EqualTo(50));

        // A scene-owned replacement manager must recover the same pending edits.
        var replacement = CreateComponent<UserProfileManager>();
        Assert.That(replacement.EquippedProfileIconId, Is.EqualTo("8"));
        Assert.That(replacement.CurrentProfile.unlockedProfileIconIds, Does.Contain("9"));

        var latest = IconSnapshot(replacement.CurrentProfile);
        UserProfileManager.ConfirmSavedProfileIcons(latest, new RemoteEconomySnapshotResponse { profileState = olderState });
        replacement.ApplyAuthoritativeProfile(olderState);
        Assert.That(replacement.EquippedProfileIconId, Is.EqualTo("8"),
            "A response that does not contain the edit must not acknowledge it.");
        UserProfileManager.ConfirmSavedProfileIcons(latest, latest);
        replacement.ApplyAuthoritativeProfile(olderState);
        Assert.That(replacement.EquippedProfileIconId, Is.EqualTo("0"),
            "After confirmation, a later authoritative snapshot may be applied.");
    }

    [Test]
    public void ProfileIconEditsNeverCarryOverToAnotherSession()
    {
        var manager = CreateComponent<UserProfileManager>();
        Assert.That(manager.UnlockProfileIcon("7"), Is.True);
        Assert.That(manager.EquipProfileIcon("7"), Is.True);

        MarkServerOnlySessionReady(CreateServerOnlyHandshakeResult());
        var replacement = CreateComponent<UserProfileManager>();
        Assert.That(replacement.EquippedProfileIconId, Is.Not.EqualTo("7"));
        Assert.That(replacement.CurrentProfile.unlockedProfileIconIds, Does.Not.Contain("7"));
    }

    static RemoteEconomySnapshotResponse IconSnapshot(UserProfileData profile) => new()
    {
        profileState = new RemotePlayerState
        {
            playerId = "server-only-test-player",
            profile = RemoteUserProfileProjection.FromLocal(profile, null)
        }
    };

    [TestCase(false)]
    [TestCase(true)]
    public async Task ServerBootstrapCoordinator_ProjectsSnapshotWithoutWritingLocalStores(bool previousSceneUnloaded)
    {
        HeroData shuri = CreateHero(NewPlayerBaselineV1.DefaultSelectedHeroId);
        HeroData funky = CreateHero("hero_funky");

        CountingCurrencyStore currencyStore = new();
        CurrencyManager currencyManager = CreateComponent<CurrencyManager>();
        currencyManager.SetDataStore(currencyStore);

        CountingUserProfileStore profileStore = new();
        UserProfileManager profileManager = CreateComponent<UserProfileManager>();
        profileManager.SetDataStore(profileStore);

        CountingHeroProgressStore heroStore = new();
        HeroProgressManager heroProgressManager = CreateComponent<HeroProgressManager>();
        heroProgressManager.SetDataStore(heroStore);

        HeroManager heroManager = CreateComponent<HeroManager>();
        SetPrivateField(heroManager, "heroDataSO", new[] { funky, shuri });

        CountingRuneEquipStore runeEquipStore = new();
        CountingRuneInventoryStore runeInventoryStore = new();
        RuneManager runeManager = CreateComponent<RuneManager>();
        runeManager.runeDatas = Array.Empty<RuneData>();
        runeManager.SetDataStores(runeEquipStore, runeInventoryStore);

        CountingSkillProgressStore skillStore = new();
        SkillProgressManager skillProgressManager = CreateComponent<SkillProgressManager>();
        skillProgressManager.SetDataStore(skillStore);
        SkillManager skillManager = CreateComponent<SkillManager>();

        CountingStageProgressStore stageStore = new();
        StageProgressManager stageProgressManager = CreateComponent<StageProgressManager>();
        stageProgressManager.SetDataStore(stageStore);

        CountingBoxProgressStore boxStore = new();
        BoxProgressManager boxProgressManager = CreateComponent<BoxProgressManager>();
        boxProgressManager.SetDataStore(boxStore);

        ProjectSBackendSettings settings = CreateScriptableObject<ProjectSBackendSettings>();
        SetPrivateField(settings, "developmentRegion", "ap-northeast-2");
        SetPrivateField(settings, "developmentIdentityPoolId", "ap-northeast-2:00000000-0000-0000-0000-000000000000");
        SetPrivateField(settings, "developmentApiEndpoint", "https://example.invalid/dev");

        RemoteEconomyCoordinator coordinator = CreateComponent<RemoteEconomyCoordinator>();
        SetPrivateField(coordinator, "settings", settings);

        if (previousSceneUnloaded)
        {
            // Direct Main entry can create the persistent coordinator before the
            // startup gate unloads Main. Its old Unity objects compare equal to
            // null, but are still non-null CLR references when Main is reloaded.
            GameObject previousManagers = new("Previous Main managers");
            previousManagers.SetActive(false);
            createdObjects.Add(previousManagers);
            foreach (Component manager in new Component[] { currencyManager, heroManager,
                heroProgressManager, runeManager, profileManager, skillManager,
                skillProgressManager, stageProgressManager, boxProgressManager })
            {
                FieldInfo field = typeof(RemoteEconomyCoordinator).GetField(
                    char.ToLowerInvariant(manager.GetType().Name[0]) + manager.GetType().Name.Substring(1),
                    BindingFlags.Instance | BindingFlags.NonPublic);
                field.SetValue(coordinator, previousManagers.AddComponent(manager.GetType()));
            }
            UnityEngine.Object.DestroyImmediate(previousManagers);
        }

        RemoteEconomySyncResult result = await coordinator.InitializeFromServerBootstrapAsync(
            BackendSession.GetServerOnlyEconomySnapshotOrThrow(),
            currencyManager,
            heroManager,
            heroProgressManager,
            runeManager,
            profileManager,
            skillManager,
            skillProgressManager,
            stageProgressManager,
            boxProgressManager);

        Assert.That(result.Status, Is.EqualTo(RemoteEconomySyncStatus.Ready));
        Assert.That(currencyManager.Gold, Is.EqualTo(123));
        Assert.That(profileManager.UserName, Is.EqualTo("Server Player"));
        Assert.That(heroManager.GetSelectedHeroData(), Is.SameAs(shuri));
        Assert.That(stageProgressManager.IsStageCleared(2, 1), Is.True);
        Assert.That(boxProgressManager.Level, Is.EqualTo(4));
        Assert.That(boxProgressManager.SelectedSkinId, Is.EqualTo(NewPlayerBaselineV1.DefaultBoxSkinId));

        AssertStoreWasNeverUsed(currencyStore);
        AssertStoreWasNeverUsed(profileStore);
        AssertStoreWasNeverUsed(heroStore);
        AssertStoreWasNeverUsed(skillStore);
        AssertStoreWasNeverUsed(stageStore);
        Assert.That(stageStore.ExistsCount, Is.Zero);
        AssertStoreWasNeverUsed(runeEquipStore);
        AssertStoreWasNeverUsed(runeInventoryStore);
        AssertStoreWasNeverUsed(boxStore);
    }

    async Task<(RemoteEconomyCoordinator coordinator, CurrencyManager wallet, SkillProgressManager skills,
        StageProgressManager stages, BoxProgressManager box, Box_Health health)> BootstrapManagersAsync()
    {
        var initial = BackendSession.EconomySnapshot;
        var health = CreateComponent<Box_Health>();
        var wallet = CreateComponent<CurrencyManager>();
        var profile = CreateComponent<UserProfileManager>();
        var heroes = CreateComponent<HeroProgressManager>();
        var heroManager = CreateComponent<HeroManager>();
        SetPrivateField(heroManager, "heroDataSO", new[] { CreateHero(NewPlayerBaselineV1.DefaultSelectedHeroId) });
        var runes = CreateComponent<RuneManager>();
        runes.runeDatas = Array.Empty<RuneData>();
        var skills = CreateComponent<SkillProgressManager>();
        var skillManager = CreateComponent<SkillManager>();
        var stages = CreateComponent<StageProgressManager>();
        var box = CreateComponent<BoxProgressManager>();
        SetPrivateField(box, "boxHealth", health);
        var settings = CreateScriptableObject<ProjectSBackendSettings>();
        SetPrivateField(settings, "developmentRegion", "ap-northeast-2");
        SetPrivateField(settings, "developmentIdentityPoolId", "ap-northeast-2:00000000-0000-0000-0000-000000000000");
        SetPrivateField(settings, "developmentApiEndpoint", "https://example.invalid/dev");
        var coordinator = CreateComponent<RemoteEconomyCoordinator>();
        SetPrivateField(coordinator, "settings", settings);
        await coordinator.InitializeFromServerBootstrapAsync(initial, wallet, heroManager, heroes,
            runes, profile, skillManager, skills, stages, box);
        return (coordinator, wallet, skills, stages, box, health);
    }

    [Test]
    public async Task PendingBoxUpgrade_SurvivesBattleSnapshotsAndIsCapturedForSaveAll()
    {
        var initial = BackendSession.EconomySnapshot;
        initial.box.level = 1;
        initial.wallet.gold = 10000;
        var (coordinator, wallet, _, _, box, health) = await BootstrapManagersAsync();

        int firstCost = box.NextUpgradeCost;
        Assert.That(box.TryUpgradeWithGold(wallet), Is.True);
        int secondCost = box.NextUpgradeCost;
        Assert.That(box.TryUpgradeWithGold(wallet), Is.True);
        int remaining = 10000 - firstCost - secondCost;
        Assert.That(health.MaxHealth, Is.EqualTo(3200));
        Assert.That(health.CurrentHealth, Is.EqualTo(3200));

        var start = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(initial));
        start.resources.energy -= 5;
        await coordinator.ApplyProgressionSnapshotAsync(start, preservePendingBoxUpgrade: true);
        health.ResetHealth();
        Assert.That(box.Level, Is.EqualTo(3));
        Assert.That(health.CurrentHealth, Is.EqualTo(3200));
        Assert.That(wallet.Gold, Is.EqualTo(remaining));
        Assert.That(wallet.NowEnerge, Is.EqualTo(initial.resources.energy - 5));

        var conflicting = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(start));
        conflicting.box.level = 2;
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await coordinator.ApplyProgressionSnapshotAsync(conflicting, preservePendingBoxUpgrade: true));
        Assert.That(box.Level, Is.EqualTo(3));
        Assert.That(wallet.Gold, Is.EqualTo(remaining));

        var settlement = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(start));
        settlement.wallet.gold += 500;
        settlement.box.skins = new[] { settlement.box.skins[0],
            new RemoteBoxSkinProgress { skinId = "server-unlocked-skin", isUnlocked = true } };
        await coordinator.ApplyProgressionSnapshotAsync(settlement, preservePendingBoxUpgrade: true);
        Assert.That(wallet.Gold, Is.EqualTo(remaining + 500));
        Assert.That(box.IsSkinUnlocked("server-unlocked-skin"), Is.True);
        Assert.That(health.CurrentHealth, Is.EqualTo(3200));

        var capture = typeof(RemoteEconomyCoordinator).GetMethod("CreateRuntimeSnapshot",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var saved = (RemoteEconomySnapshotResponse)capture.Invoke(coordinator, new object[] { settlement });
        Assert.That(saved.box.level, Is.EqualTo(3));
        Assert.That(saved.wallet.gold, Is.EqualTo(remaining + 500));
        Assert.That(RemoteEconomyProjection.CreateAuthoritativeBoxProgress(saved.box).level, Is.EqualTo(3));

        // SAVE ALL acknowledges this snapshot as the new baseline. A later
        // progression response must not subtract the same upgrade cost again.
        var sync = (RemoteEconomySyncService)typeof(RemoteEconomyCoordinator)
            .GetField("syncService", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(coordinator);
        sync.AdoptServerBootstrapSnapshot(saved);
        var afterSave = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(saved));
        afterSave.wallet.gold += 300;
        await coordinator.ApplyProgressionSnapshotAsync(afterSave, preservePendingBoxUpgrade: true);
        Assert.That(box.Level, Is.EqualTo(3));
        Assert.That(wallet.Gold, Is.EqualTo(remaining + 800));
    }

    public enum RewardSavePoint
    {
        BattleStart, Timer, InFlight, MenuClosed, RetryAfterFailure, RetryWithNewClaim, IncompleteAcknowledgement
    }

    [TestCase(3, RewardSavePoint.BattleStart)]
    [TestCase(3, RewardSavePoint.Timer)]
    [TestCase(3, RewardSavePoint.InFlight)]
    [TestCase(3, RewardSavePoint.RetryAfterFailure)]
    [TestCase(3, RewardSavePoint.RetryWithNewClaim)]
    [TestCase(3, RewardSavePoint.IncompleteAcknowledgement)]
    [TestCase(2, RewardSavePoint.MenuClosed)]
    [TestCase(1, RewardSavePoint.BattleStart)]
    public async Task StageRewardBoxes_SaveTogetherAndSurviveNextBattle(int count, RewardSavePoint savePoint)
    {
        var initial = BackendSession.EconomySnapshot;
        initial.stages.stages[0].stageNumber = 1;
        initial.stages.stages[0].rewardBoxes = new[]
        {
            new RemoteStageRewardBox { boxIndex = 1, unlocked = true },
            new RemoteStageRewardBox { boxIndex = 2, unlocked = true },
            new RemoteStageRewardBox { boxIndex = 3, unlocked = true }
        };
        initial.skills.skills[0].skillId = 0; // 1-1's third chest includes shuriken pieces.
        var table = AssetDatabase.LoadAssetAtPath<StageRewardBoxTable>(
            "Assets/Scripts/Stage/StageLevelBoxRewardTable/StageRewardBoxTable.asset");
        var next = CreateScriptableObject<StageSpawnProfile>();
        SetPrivateField(next, "stageLevel", 2);
        var previousCoordinator = RemoteEconomyCoordinator.Existing;
        var previousClient = PlayerProgressionClient.Existing;
        string directory = Path.Combine(Path.GetTempPath(), "stage-rewards-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (coordinator, wallet, skills, stages, _, _) = await BootstrapManagersAsync();
            var grant = CreateComponent<ResultRewardGrantService>();
            SetPrivateField(grant, "currencyManager", wallet);
            SetPrivateField(grant, "skillProgressManager", skills);
            var server = new RewardServer(initial, savePoint);
            var outbox = new RemoteSnapshotSaveOutbox(Path.Combine(directory, "saves"));
            SetPrivateField(coordinator, "snapshotSaveOutbox", outbox);
            SetPrivateField(coordinator, "snapshotSaveService", new RemoteSnapshotSaveService(server, outbox));
            var client = CreateComponent<PlayerProgressionClient>();
            client.ConfigureForTesting(server, "dev", initial.profileState.playerId, Path.Combine(directory, "battle"),
                projection: response => coordinator.ApplyProgressionSnapshotAsync(response.snapshot, preservePendingBoxUpgrade: true));
            SetInstance(coordinator);
            SetInstance(client);

            bool Claim(int index) => stages.TryGrantAndClaimRewardBox(1, 1, index,
                () => grant.TryGrant(table.GetRewards(1, 1, index)), out _);
            int expectedGold = initial.wallet.gold + count * 1000;
            int expectedExp = initial.skills.skills[0].exp + (count == 3 ? 50 : 0);
            void AssertRewards(int extraGold = 0)
            {
                var stage = stages.PeekProgress(1, 1);
                for (int i = 1; i <= 3; i++)
                    Assert.That(StageProgressManager.FindRewardBox(stage, i).claimed, Is.EqualTo(i <= count), $"Chest {i}");
                Assert.That(wallet.Gold, Is.EqualTo(expectedGold + extraGold));
                Assert.That(skills.GetProgress(null, 0).exp, Is.EqualTo(expectedExp));
            }

            if (savePoint == RewardSavePoint.MenuClosed)
            {
                var mail = outbox.Enqueue(initial.profileState.playerId, new RemotePlayerSnapshotSaveRequest
                {
                    requestId = "mail-before-stage", trigger = "ExplicitlyConfigured", snapshot = initial,
                    expectedSnapshotVersion = initial.snapshotVersion, mailIds = new[] { "pending-mail" }
                });
                Assert.That(Claim(1), Is.False, "A pending server grant must be projected before new claims.");
                outbox.Remove(initial.profileState.playerId, mail.RequestId);
            }
            for (int i = 1; i <= count; i++)
            {
                Assert.That(Claim(i), Is.True);
                if (i < 3 || savePoint == RewardSavePoint.Timer) await ExpireSaveTimerAsync(coordinator);
                if (i < 3) Assert.That(server.SaveIds, Is.Empty, "Other unlocked chests are still available.");
                if (i == 2 && savePoint == RewardSavePoint.RetryWithNewClaim)
                    Assert.That(await coordinator.FlushLoadoutSaveAsync(), Is.False);
            }
            Assert.That(Claim(1), Is.False, "A claimed chest cannot pay out twice.");
            AssertRewards();
            if (savePoint == RewardSavePoint.MenuClosed)
            {
                var menu = CreateComponent<SelectLEVEL>();
                typeof(SelectLEVEL).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, null);
                await ExpireSaveTimerAsync(coordinator);
            }
            if (savePoint == RewardSavePoint.Timer || savePoint == RewardSavePoint.MenuClosed)
                Assert.That(server.SaveIds, Has.Count.EqualTo(1));

            bool failed = savePoint == RewardSavePoint.RetryAfterFailure;
            bool incomplete = savePoint == RewardSavePoint.IncompleteAcknowledgement;
            if (failed || incomplete)
            {
                try
                {
                    await client.StartAsync(next);
                    Assert.Fail("A failed chest save must block battle entry.");
                }
                catch (InvalidOperationException) { }
                Assert.That(server.SaveIds, Has.Count.EqualTo(1));
                Assert.That(server.Starts, Is.Zero);
                Assert.That(coordinator.HasUnacknowledgedSnapshot, Is.EqualTo(failed));
                AssertRewards();
            }

            Task<bool> saving = null;
            if (savePoint == RewardSavePoint.InFlight)
            {
                saving = coordinator.FlushLoadoutSaveAsync();
                await Task.WhenAny(server.Saving.Task, saving);
                Assert.That(server.Saving.Task.IsCompleted, Is.True);
            }
            var entry = client.StartAsync(next);
            if (saving != null)
            {
                Assert.That(entry.IsCompleted, Is.False);
                Assert.That(server.Starts, Is.Zero);
                server.Resume.TrySetResult(true);
                Assert.That(await saving, Is.True);
            }
            var run = await entry;
            Assert.That(run.stageNumber, Is.EqualTo(1));
            Assert.That(run.stageLevel, Is.EqualTo(2));
            Assert.That(server.Starts, Is.EqualTo(1));
            Assert.That(server.Saved.wallet.gold, Is.EqualTo(expectedGold));
            Assert.That(server.Saved.skills.skills[0].exp, Is.EqualTo(expectedExp));
            foreach (var box in server.Saved.stages.stages[0].rewardBoxes)
                Assert.That(box.claimed, Is.EqualTo(box.boxIndex <= count));
            Assert.That(wallet.NowEnerge, Is.EqualTo(5), "The next battle's snapshot must actually be applied.");
            AssertRewards();
            await client.BeginAsync();
            var receipt = await client.SettleAsync(next, ResultFinishReason.Clear, 400, 20, 1000, 0);
            if (count < 3) Assert.That(Claim(3), Is.False, "Wait for the previous battle receipt.");
            await client.AcknowledgeAsync(receipt);
            AssertRewards(RewardServer.ClearGold);
            Assert.That(Claim(1), Is.False);
            Assert.That(coordinator.HasUnacknowledgedSnapshot, Is.False);
            if (count < 3) Assert.That(Claim(3), Is.True, "Claiming resumes once the receipt is acknowledged.");
            if (failed || savePoint == RewardSavePoint.RetryWithNewClaim)
            {
                Assert.That(server.SaveIds, Has.Count.EqualTo(failed ? 2 : 3));
                Assert.That(server.SaveIds[1], Is.EqualTo(server.SaveIds[0]), "Replay the pending request first.");
                Assert.That(server.Saved.snapshotVersion, Is.EqualTo(failed ? 1 : 2));
            }
            else
                Assert.That(server.SaveIds, Has.Count.EqualTo(incomplete ? 2 : 1));
        }
        finally
        {
            SetInstance(previousClient);
            SetInstance(previousCoordinator);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    static void SetInstance<T>(T value) => typeof(T).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic)
        .SetValue(null, value);

    static async Task ExpireSaveTimerAsync(RemoteEconomyCoordinator coordinator)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        SetPrivateField(coordinator, "loadoutSaveAt", 0d);
        typeof(RemoteEconomyCoordinator).GetMethod("Update", flags).Invoke(coordinator, null);
        if (typeof(RemoteEconomyCoordinator).GetField("loadoutSaveTask", flags).GetValue(coordinator) is Task<bool> saving)
            Assert.That(await saving, Is.True);
    }

    sealed class RewardServer : IRemotePlayerSnapshotDataStore, IRemotePlayerProgressionDataStore
    {
        public const int ClearGold = 500;
        public readonly TaskCompletionSource<bool> Saving = new();
        public readonly TaskCompletionSource<bool> Resume = new();
        public readonly List<string> SaveIds = new();
        public int Starts;
        public RemoteEconomySnapshotResponse Saved { get; private set; }
        readonly RewardSavePoint savePoint;

        public RewardServer(RemoteEconomySnapshotResponse initial, RewardSavePoint savePoint)
        {
            Saved = Copy(initial);
            this.savePoint = savePoint;
        }

        static RemoteEconomySnapshotResponse Copy(RemoteEconomySnapshotResponse source) =>
            JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(source));

        public async Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(RemotePlayerSnapshotSaveRequest request,
            CancellationToken cancellationToken = default)
        {
            SaveIds.Add(request.requestId);
            if (savePoint == RewardSavePoint.InFlight)
            {
                Saving.TrySetResult(true);
                await Resume.Task;
            }
            if (SaveIds.Count == 1 && (savePoint == RewardSavePoint.RetryAfterFailure
                || savePoint == RewardSavePoint.RetryWithNewClaim))
                throw new RemotePlayerApiException(503, "UNAVAILABLE", "{}");
            Assert.That(request.expectedSnapshotVersion, Is.EqualTo(Saved.snapshotVersion));
            Saved = Copy(request.snapshot);
            if (SaveIds.Count == 1 && savePoint == RewardSavePoint.IncompleteAcknowledgement)
                Saved.stages.stages[0].rewardBoxes[2].claimed = false;
            Saved.snapshotVersion++;
            return new RemotePlayerSnapshotSaveResponse
            {
                requestId = request.requestId, snapshotVersion = Saved.snapshotVersion, snapshot = Copy(Saved)
            };
        }

        public Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("The test client is already initialized.");

        public Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request.action == "begin" || request.action == "acknowledge")
                return Task.FromResult(new RemotePlayerProgressionResponse());
            if (request.action == "settle")
            {
                Saved.wallet.gold += ClearGold;
                return Task.FromResult(new RemotePlayerProgressionResponse
                {
                    snapshot = Copy(Saved),
                    receipt = new PlayerProgressionReceipt { runId = request.runId, receiptId = request.requestId }
                });
            }
            Assert.That(request.action, Is.EqualTo("start"));
            Starts++;
            Saved.resources.energy -= 5;
            return Task.FromResult(new RemotePlayerProgressionResponse
            {
                snapshot = Copy(Saved),
                run = new RemoteBattleRun { runId = request.requestId, status = "PREPARING",
                    contentId = request.contentId, stageNumber = request.stageNumber, stageLevel = request.stageLevel }
            });
        }
    }

    T CreateComponent<T>() where T : Component
    {
        GameObject gameObject = new(typeof(T).Name);
        createdObjects.Add(gameObject);
        return gameObject.AddComponent<T>();
    }

    HeroData CreateHero(string heroId)
    {
        HeroData hero = ScriptableObject.CreateInstance<HeroData>();
        createdObjects.Add(hero);
        SerializedObject serializedHero = new(hero);
        serializedHero.FindProperty("heroId").stringValue = heroId;
        serializedHero.ApplyModifiedPropertiesWithoutUndo();
        return hero;
    }

    T CreateScriptableObject<T>() where T : ScriptableObject
    {
        T item = ScriptableObject.CreateInstance<T>();
        createdObjects.Add(item);
        return item;
    }

    static void SetPrivateField<T>(object target, string fieldName, T value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing field '{fieldName}' on {target.GetType().Name}.");
        field.SetValue(target, value);
    }

    static RemoteGuestBootstrapResult CreateServerOnlyHandshakeResult()
    {
        RemotePlayerState state = new()
        {
            playerId = "server-only-test-player",
            schemaVersion = 1,
            version = 3,
            storageMode = RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion = RemoteUserProfileProjection.LegacyMigrationVersion,
            profile = new RemotePlayerProfile
            {
                displayName = "Server Player",
                equippedProfileIconId = string.Empty,
                tutorialComplete = false
            }
        };

        RemoteEconomySnapshotResponse snapshot = new()
        {
            contentVersion = "server-only-test-content-v1",
            heroContentVersion = "server-only-test-hero-content-v1",
            skillContentVersion = "server-only-test-skill-content-v1",
            stageContentVersion = "server-only-test-stage-content-v1",
            boxContentVersion = "server-only-test-box-content-v1",
            profileState = state,
            wallet = new RemoteWalletState
            {
                version = 4,
                migrationVersion = RemoteEconomyProjection.LegacyWalletMigrationVersion,
                gold = 123,
                gem = 45
            },
            resources = new RemoteResourceState
            {
                version = 3,
                migrationVersion = RemoteEconomyProjection.ResourceStateMigrationVersion,
                normalKey = 7,
                epicKey = 8,
                dungeonKey = 9,
                energy = 10,
                maxEnergy = NewPlayerBaselineV1.DefaultMaxEnergy,
                energyRecoverySeconds = NewPlayerBaselineV1.EnergyRecoverySeconds,
                nextEnergyRecoveryAt = 1_300,
                serverNow = 1_000,
                createdAt = 900,
                updatedAt = 1_000
            },
            heroes = new RemoteHeroState
            {
                version = 5,
                migrationVersion = RemoteEconomyProjection.LegacyHeroProgressMigrationVersion,
                selectedHeroId = NewPlayerBaselineV1.DefaultSelectedHeroId,
                heroes = new[]
                {
                    new RemoteHeroProgress
                    {
                        heroId = NewPlayerBaselineV1.DefaultSelectedHeroId,
                        isOwned = true,
                        level = 3,
                        exp = 20
                    }
                }
            },
            skills = new RemoteSkillState
            {
                version = 6,
                migrationVersion = RemoteEconomyProjection.LegacySkillsMigrationVersion,
                skills = new[]
                {
                    new RemoteSkillProgress
                    {
                        skillId = 7,
                        isOwned = true,
                        level = 2,
                        exp = 9
                    }
                }
            },
            stages = new RemoteStageState
            {
                version = 7,
                migrationVersion = RemoteEconomyProjection.LegacyStageProgressMigrationVersion,
                stages = new[]
                {
                    new RemoteStageProgress
                    {
                        stageNumber = 2,
                        stageLevel = 1,
                        cleared = true,
                        rewardBoxes = new[]
                        {
                            new RemoteStageRewardBox { boxIndex = 1, unlocked = true, claimed = true }
                        }
                    }
                }
            },
            box = new RemoteBoxState
            {
                version = 9,
                migrationVersion = RemoteEconomyProjection.BoxStateMigrationVersion,
                contentVersion = "server-only-test-box-content-v1",
                level = 4,
                selectedSkinId = NewPlayerBaselineV1.DefaultBoxSkinId,
                skins = new[]
                {
                    new RemoteBoxSkinProgress
                    {
                        skinId = NewPlayerBaselineV1.DefaultBoxSkinId,
                        isUnlocked = true
                    }
                }
            },
            runes = new RemoteRuneState
            {
                version = 8,
                migrationVersion = RemoteEconomyProjection.LegacyRunesMigrationVersion,
                migrationStatus = "COMPLETE",
                totalCount = 0,
                equipment = Array.Empty<RemoteRuneEquipment>()
            },
            runeInstances = Array.Empty<RemoteRuneInstance>()
        };

        RemotePlayerBootstrapResponse bootstrap = new()
        {
            state = state,
            created = false
        };
        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            bootstrap,
            snapshot);
        Assert.That(validation.IsReady, Is.True, validation.FailureReason);

        return new RemoteGuestBootstrapResult(bootstrap, snapshot, validation);
    }

    static void MarkServerOnlySessionReady(RemoteGuestBootstrapResult result)
    {
        InvokeBackendSessionMethod("MarkReady", result);
    }

    static void ResetBackendSession()
    {
        InvokeBackendSessionMethod("ResetForApplicationLaunch");
    }

    static void InvokeBackendSessionMethod(string methodName, params object[] arguments)
    {
        MethodInfo method = typeof(BackendSession).GetMethod(
            methodName,
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, $"BackendSession.{methodName} was not found.");
        method.Invoke(null, arguments);
    }

    static void AssertStoreWasNeverUsed(CountingStore store)
    {
        Assert.That(store.LoadCount, Is.Zero, $"{store.GetType().Name} unexpectedly read local data.");
        Assert.That(store.SaveCount, Is.Zero, $"{store.GetType().Name} unexpectedly wrote local data.");
    }

    abstract class CountingStore
    {
        public int LoadCount { get; protected set; }
        public int SaveCount { get; protected set; }
    }

    sealed class CountingCurrencyStore : CountingStore, ICurrencyDataStore
    {
        public Task<CurrencyData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new CurrencyData { gold = 9999, gem = 9999 });
        }

        public Task SaveAsync(CurrencyData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class CountingUserProfileStore : CountingStore, IUserProfileDataStore
    {
        public Task<UserProfileData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new UserProfileData { uid = "legacy-player", userName = "Legacy Player" });
        }

        public Task SaveAsync(UserProfileData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class CountingHeroProgressStore : CountingStore, IHeroProgressDataStore
    {
        public Task<UserHeroCollectionData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new UserHeroCollectionData());
        }

        public Task SaveAsync(UserHeroCollectionData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class CountingSkillProgressStore : CountingStore, ISkillProgressDataStore
    {
        public Task<UserSkillCollectionData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new UserSkillCollectionData());
        }

        public Task SaveAsync(UserSkillCollectionData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class CountingStageProgressStore : CountingStore, IStageProgressDataStore
    {
        public int ExistsCount { get; private set; }

        public Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
        {
            ExistsCount++;
            return Task.FromResult(true);
        }

        public Task<UserStageProgressData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new UserStageProgressData());
        }

        public Task SaveAsync(UserStageProgressData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class CountingRuneEquipStore : CountingStore, IRuneEquipDataStore
    {
        public Task<RuneEquipCollectionData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new RuneEquipCollectionData());
        }

        public Task SaveAsync(RuneEquipCollectionData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class CountingRuneInventoryStore : CountingStore, IRuneInventoryDataStore
    {
        public Task<RuneInventoryCollectionData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new RuneInventoryCollectionData());
        }

        public Task SaveAsync(RuneInventoryCollectionData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class CountingBoxProgressStore : CountingStore, IBoxProgressDataStore
    {
        public Task<BoxProgressData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new BoxProgressData { level = BoxProgressManager.MaxLevel });
        }

        public Task SaveAsync(BoxProgressData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
#endif
