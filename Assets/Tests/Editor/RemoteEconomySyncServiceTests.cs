#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class RemoteEconomySyncServiceTests
{
    const string PlayerId = "editor-test-economy-player";

    [Test]
    public void EconomyCommandOutbox_PreservesVersionsAndPayloadAcrossReload()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        PendingRemoteEconomyCommand command = new()
        {
            requestId = "same-request-id",
            command = RemoteEconomyCommandNames.EquipRune,
            expectedRuneVersion = 7,
            expectedBoxVersion = 8,
            expectedResourceVersion = 9,
            payload = new RemoteEconomyCommandPayload
            {
                ownedRuneId = "rune-a",
                heroId = "hero-a",
                slotIndex = 2
            }
        };

        try
        {
            RemoteEconomyCommandOutbox.Save(PlayerId, command);
            PendingRemoteEconomyCommand loaded = RemoteEconomyCommandOutbox.Load(PlayerId);

            Assert.That(loaded.requestId, Is.EqualTo("same-request-id"));
            Assert.That(loaded.expectedRuneVersion, Is.EqualTo(7));
            Assert.That(loaded.expectedBoxVersion, Is.EqualTo(8));
            Assert.That(loaded.expectedResourceVersion, Is.EqualTo(9));
            Assert.That(loaded.payload.ownedRuneId, Is.EqualTo("rune-a"));
            Assert.That(loaded.payload.slotIndex, Is.EqualTo(2));
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task InitializeAsync_MigratesWalletAndRunesThenUsesAggregateVersionsForCommands()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();
        RemoteLegacyHeroProgressMigration localHeroes = CreateLegacyHeroes();
        RemoteLegacyRuneMigration localRunes = CreateLegacyRunes();

        try
        {
            using RemoteEconomySyncService service = new(store);
            RemoteEconomySyncResult initialization = await service.InitializeAsync(
                new CurrencyData { gold = 40, gem = 500 },
                localHeroes,
                localRunes);

            Assert.That(initialization.Status, Is.EqualTo(RemoteEconomySyncStatus.Migrated));
            Assert.That(initialization.Snapshot.wallet.gold, Is.EqualTo(40));
            Assert.That(initialization.Snapshot.wallet.gem, Is.EqualTo(500));
            Assert.That(RemoteEconomyProjection.IsWalletMigrationComplete(initialization.Snapshot.wallet), Is.True);
            Assert.That(RemoteEconomyProjection.IsHeroMigrationComplete(initialization.Snapshot.heroes), Is.True);
            Assert.That(RemoteEconomyProjection.IsRuneMigrationComplete(initialization.Snapshot.runes), Is.True);
            Assert.That(initialization.Snapshot.runeInstances, Has.Length.EqualTo(2));
            int economyReadsAfterInitialization = store.EconomyLoadCount;
            Assert.That(economyReadsAfterInitialization, Is.EqualTo(1));

            int expectedProfileVersion = initialization.Snapshot.profileState.version;
            int expectedWalletVersion = initialization.Snapshot.wallet.version;
            RemoteEconomyCommandResult rename = await service.RenameProfileAsync("Server Name");

            Assert.That(rename.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.RenameProfile));
            Assert.That(store.LastCommand.expectedProfileVersion, Is.EqualTo(expectedProfileVersion));
            Assert.That(store.LastCommand.expectedWalletVersion, Is.EqualTo(expectedWalletVersion));
            Assert.That(rename.Snapshot.profileState.profile.displayName, Is.EqualTo("Server Name"));
            Assert.That(rename.Snapshot.wallet.gem, Is.EqualTo(200));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));

            int expectedRuneVersion = rename.Snapshot.runes.version;
            RemoteEconomyCommandResult equip = await service.EquipRuneAsync("rune-inventory", "hero-a", 0);

            Assert.That(equip.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.EquipRune));
            Assert.That(store.LastCommand.expectedRuneVersion, Is.EqualTo(expectedRuneVersion));
            Assert.That(equip.Snapshot.runes.version, Is.EqualTo(expectedRuneVersion + 1));
            Assert.That(equip.Snapshot.runeInstances.Single(rune => rune.ownedRuneId == "rune-inventory").location,
                Is.EqualTo(RemoteRuneLocation.Equipped));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));

            int expectedHeroVersion = equip.Snapshot.heroes.version;
            RemoteEconomyCommandResult select = await service.SelectHeroAsync("hero-a");

            Assert.That(select.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.SelectHero));
            Assert.That(store.LastCommand.expectedHeroVersion, Is.EqualTo(expectedHeroVersion));
            Assert.That(store.LastCommand.contentVersion, Is.EqualTo("editor-test-hero-content-v1"));
            Assert.That(select.Snapshot.heroes.selectedHeroId, Is.EqualTo("hero-a"));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task InitializeAsync_NormalizesUnityDefaultInstancesForUnmigratedAggregates()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();
        // Unity JsonUtility can deserialize a JSON null nested object as an
        // empty serializable instance. This is the exact wire shape returned
        // by a new server profile before an aggregate migration exists.
        store.Snapshot.wallet = new RemoteWalletState();
        store.Snapshot.heroes = new RemoteHeroState();
        store.Snapshot.runes = new RemoteRuneState();

        try
        {
            using RemoteEconomySyncService service = new(store);
            RemoteEconomySyncResult initialization = await service.InitializeAsync(
                new CurrencyData { gold = 40, gem = 500 },
                CreateLegacyHeroes(),
                CreateLegacyRunes());

            Assert.That(initialization.Status, Is.EqualTo(RemoteEconomySyncStatus.Migrated));
            Assert.That(RemoteEconomyProjection.IsWalletMigrationComplete(initialization.Snapshot.wallet), Is.True);
            Assert.That(RemoteEconomyProjection.IsHeroMigrationComplete(initialization.Snapshot.heroes), Is.True);
            Assert.That(RemoteEconomyProjection.IsRuneMigrationComplete(initialization.Snapshot.runes), Is.True);
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task InitializeAsync_MigratesSkillAndStageThenUsesServerCommandsForClearAndRewardClaim()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();

        try
        {
            using RemoteEconomySyncService service = new(store);
            RemoteEconomySyncResult initialization = await service.InitializeAsync(
                new CurrencyData { gold = 40, gem = 500 },
                CreateLegacyHeroes(),
                CreateLegacyRunes(),
                CreateLegacySkills(),
                CreateLegacyStages(),
                migrateSkills: true,
                migrateStages: true);

            Assert.That(initialization.Status, Is.EqualTo(RemoteEconomySyncStatus.Migrated));
            Assert.That(RemoteEconomyProjection.IsSkillMigrationComplete(initialization.Snapshot.skills), Is.True);
            Assert.That(RemoteEconomyProjection.IsStageMigrationComplete(initialization.Snapshot.stages), Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.MigrateLegacyStageProgressV1));
            int economyReadsAfterInitialization = store.EconomyLoadCount;
            Assert.That(economyReadsAfterInitialization, Is.EqualTo(1));

            int expectedStageVersion = initialization.Snapshot.stages.version;
            RemoteEconomyCommandResult start = await service.StartStageRunAsync(1, 1);

            Assert.That(start.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.StartStageRun));
            Assert.That(store.LastCommand.expectedStageVersion, Is.EqualTo(expectedStageVersion));
            Assert.That(start.ActiveStageRun, Is.Not.Null);
            Assert.That(start.ActiveStageRun.stageNumber, Is.EqualTo(1));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));

            int expectedWalletVersion = start.Snapshot.wallet.version;
            int expectedSkillVersion = start.Snapshot.skills.version;
            expectedStageVersion = start.Snapshot.stages.version;
            int expectedBoxVersion = start.Snapshot.box.version;
            int expectedResourceVersion = start.Snapshot.resources.version;
            RemoteEconomyCommandResult complete = await service.CompleteStageAsync(
                start.ActiveStageRun.runId,
                healthPermille: 1000);

            Assert.That(complete.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.CompleteStage));
            Assert.That(store.LastCommand.expectedWalletVersion, Is.EqualTo(expectedWalletVersion));
            Assert.That(store.LastCommand.expectedSkillVersion, Is.EqualTo(expectedSkillVersion));
            Assert.That(store.LastCommand.expectedStageVersion, Is.EqualTo(expectedStageVersion));
            Assert.That(store.LastCommand.expectedBoxVersion, Is.EqualTo(expectedBoxVersion));
            Assert.That(store.LastCommand.expectedResourceVersion, Is.EqualTo(expectedResourceVersion));
            Assert.That(complete.Snapshot.wallet.gold, Is.EqualTo(540));
            Assert.That(complete.Snapshot.stages.stages[0].cleared, Is.True);
            Assert.That(complete.Snapshot.stages.stages[0].rewardBoxes[2].unlocked, Is.True);
            Assert.That(complete.Snapshot.activeStageRun, Is.Null);
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));

            expectedWalletVersion = complete.Snapshot.wallet.version;
            expectedSkillVersion = complete.Snapshot.skills.version;
            expectedStageVersion = complete.Snapshot.stages.version;
            expectedResourceVersion = complete.Snapshot.resources.version;
            RemoteEconomyCommandResult claim = await service.ClaimStageRewardAsync(1, 1, 3);

            Assert.That(claim.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.ClaimStageReward));
            Assert.That(store.LastCommand.expectedWalletVersion, Is.EqualTo(expectedWalletVersion));
            Assert.That(store.LastCommand.expectedSkillVersion, Is.EqualTo(expectedSkillVersion));
            Assert.That(store.LastCommand.expectedStageVersion, Is.EqualTo(expectedStageVersion));
            Assert.That(store.LastCommand.expectedResourceVersion, Is.EqualTo(expectedResourceVersion));
            Assert.That(claim.GrantedRewards, Has.Length.EqualTo(2));
            Assert.That(claim.Snapshot.wallet.gold, Is.EqualTo(1540));
            Assert.That(claim.Snapshot.skills.skills[0].exp, Is.EqualTo(50));
            Assert.That(claim.Snapshot.stages.stages[0].rewardBoxes[2].claimed, Is.True);
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));

            RemoteEconomyCommandResult restartedRun = await service.StartStageRunAsync(1, 1);
            RemoteEconomyCommandResult abandon = await service.AbandonStageRunAsync(restartedRun.ActiveStageRun.runId);

            Assert.That(abandon.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.AbandonStageRun));
            Assert.That(abandon.Snapshot.activeStageRun, Is.Null);
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task BoxCommands_UseAuthoritativePatchesWithoutExtraEconomyReads()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();

        try
        {
            using RemoteEconomySyncService service = new(store);
            RemoteEconomySyncResult initialization = await service.InitializeAsync(
                new CurrencyData { gold = 2_000, gem = 500 },
                CreateLegacyHeroes(),
                CreateLegacyRunes());
            int economyReadsAfterInitialization = store.EconomyLoadCount;
            int expectedWalletVersion = initialization.Snapshot.wallet.version;
            int expectedBoxVersion = initialization.Snapshot.box.version;

            RemoteEconomyCommandResult upgrade = await service.UpgradeBoxAsync();

            Assert.That(upgrade.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.UpgradeBox));
            Assert.That(store.LastCommand.expectedWalletVersion, Is.EqualTo(expectedWalletVersion));
            Assert.That(store.LastCommand.expectedBoxVersion, Is.EqualTo(expectedBoxVersion));
            Assert.That(store.LastCommand.contentVersion, Is.EqualTo("editor-test-box-content-v1"));
            Assert.That(upgrade.Snapshot.wallet.gold, Is.EqualTo(1_000));
            Assert.That(upgrade.Snapshot.box.level, Is.EqualTo(2));
            Assert.That(upgrade.Snapshot.box.version, Is.EqualTo(expectedBoxVersion + 1));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));

            expectedBoxVersion = upgrade.Snapshot.box.version;
            RemoteEconomyCommandResult select = await service.SelectBoxSkinAsync("4001");

            Assert.That(select.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.SelectBoxSkin));
            Assert.That(store.LastCommand.expectedBoxVersion, Is.EqualTo(expectedBoxVersion));
            Assert.That(select.Snapshot.box.selectedSkinId, Is.EqualTo("4001"));
            Assert.That(select.Snapshot.box.version, Is.EqualTo(expectedBoxVersion + 1));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task CommandRetry_RetainsTheSameRequestIdAfterTransientFailure()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new() { FailFirstMutation = true };
        RemoteLegacyHeroProgressMigration localHeroes = CreateLegacyHeroes();
        RemoteLegacyRuneMigration localRunes = CreateLegacyRunes();

        try
        {
            using RemoteEconomySyncService service = new(store);
            await service.InitializeAsync(
                new CurrencyData { gold = 0, gem = 500 },
                localHeroes,
                localRunes);

            // The first transient failure was consumed by migration. Make the
            // name command itself prove that its retry reused one request ID.
            store.FailFirstMutation = true;
            store.ObservedRequestIds.Clear();
            store.ObservedClientAttempts.Clear();
            RemoteEconomyCommandResult result = await service.RenameProfileAsync("Retry Name");

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(store.ObservedRequestIds, Has.Count.EqualTo(2));
            Assert.That(store.ObservedRequestIds[0], Is.EqualTo(store.ObservedRequestIds[1]));
            Assert.That(store.ObservedClientAttempts, Is.EqualTo(new[] { 1, 2 }));
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task ServiceControlRejection_DoesNotRetryAndClearsOutbox()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();

        try
        {
            using RemoteEconomySyncService service = new(store);
            await service.InitializeAsync(
                new CurrencyData { gold = 0, gem = 500 },
                CreateLegacyHeroes(),
                CreateLegacyRunes());
            store.ObservedRequestIds.Clear();
            store.ObservedClientAttempts.Clear();
            store.NextMutationErrorCode = "SERVICE_MAINTENANCE";

            RemoteEconomyCommandResult result = await service.RenameProfileAsync("Blocked Name");

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo("SERVICE_MAINTENANCE"));
            Assert.That(store.ObservedRequestIds, Has.Count.EqualTo(1));
            Assert.That(store.ObservedClientAttempts, Is.EqualTo(new[] { 1 }));
            Assert.That(RemoteEconomyCommandOutbox.Load(PlayerId), Is.Null);
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task SuccessfulRunePatch_RemovesTheSoldInstanceWithoutAFullEconomyRead()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();

        try
        {
            using RemoteEconomySyncService service = new(store);
            await service.InitializeAsync(
                new CurrencyData { gold = 40, gem = 500 },
                CreateLegacyHeroes(),
                CreateLegacyRunes());
            int economyReadsAfterInitialization = store.EconomyLoadCount;

            RemoteEconomyCommandResult sell = await service.SellRuneAsync("rune-inventory");

            Assert.That(sell.IsSuccess, Is.True);
            Assert.That(sell.Snapshot.runeInstances, Has.Length.EqualTo(1));
            Assert.That(sell.Snapshot.runeInstances[0].ownedRuneId, Is.EqualTo("rune-equipped"));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization));
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task SynchronizeAsync_PerformsTheExplicitFullEconomyRead()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();

        try
        {
            using RemoteEconomySyncService service = new(store);
            await service.InitializeAsync(
                new CurrencyData { gold = 40, gem = 500 },
                CreateLegacyHeroes(),
                CreateLegacyRunes());
            int economyReadsAfterInitialization = store.EconomyLoadCount;

            RemoteEconomySnapshotResponse snapshot = await service.SynchronizeAsync();

            Assert.That(snapshot, Is.Not.Null);
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization + 1));
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task RevisionConflict_PerformsOneFullReadBeforeReturningFailure()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();

        try
        {
            using RemoteEconomySyncService service = new(store);
            await service.InitializeAsync(
                new CurrencyData { gold = 40, gem = 500 },
                CreateLegacyHeroes(),
                CreateLegacyRunes());
            int economyReadsAfterInitialization = store.EconomyLoadCount;
            store.NextMutationErrorCode = "STATE_REVISION_CONFLICT";

            RemoteEconomyCommandResult result = await service.RenameProfileAsync("Stale Name");

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo("STATE_REVISION_CONFLICT"));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization + 1));
            Assert.That(RemoteEconomyCommandOutbox.Load(PlayerId), Is.Null);
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    [Test]
    public async Task PendingOutboxRecovery_PerformsOneFullReadBeforeReplayingTheSameRequest()
    {
        RemoteEconomyCommandOutbox.Clear(PlayerId);
        FakeEconomyStore store = new();

        try
        {
            using RemoteEconomySyncService service = new(store);
            RemoteEconomySyncResult initialization = await service.InitializeAsync(
                new CurrencyData { gold = 40, gem = 500 },
                CreateLegacyHeroes(),
                CreateLegacyRunes());
            int economyReadsAfterInitialization = store.EconomyLoadCount;
            PendingRemoteEconomyCommand pendingRename = new()
            {
                requestId = Guid.NewGuid().ToString("N"),
                command = RemoteEconomyCommandNames.RenameProfile,
                expectedProfileVersion = initialization.Snapshot.profileState.version,
                expectedWalletVersion = initialization.Snapshot.wallet.version,
                payload = new RemoteEconomyCommandPayload { displayName = "Recovered Name" }
            };
            RemoteEconomyCommandOutbox.Save(PlayerId, pendingRename);

            RemoteEconomyCommandResult nextCommand = await service.SelectHeroAsync("hero-a");

            Assert.That(nextCommand.IsSuccess, Is.True);
            Assert.That(nextCommand.Snapshot.profileState.profile.displayName, Is.EqualTo("Recovered Name"));
            Assert.That(RemoteEconomyCommandOutbox.Load(PlayerId), Is.Null);
            Assert.That(store.EconomyLoadCount, Is.EqualTo(economyReadsAfterInitialization + 1));
        }
        finally
        {
            RemoteEconomyCommandOutbox.Clear(PlayerId);
        }
    }

    static RemoteLegacyRuneMigration CreateLegacyRunes()
    {
        return new RemoteLegacyRuneMigration(
            new[]
            {
                new RemoteRuneInstance
                {
                    ownedRuneId = "rune-inventory",
                    runeDefinitionId = "100101",
                    location = RemoteRuneLocation.Inventory,
                    equippedSlotIndex = -1
                },
                new RemoteRuneInstance
                {
                    ownedRuneId = "rune-equipped",
                    runeDefinitionId = "100102",
                    location = RemoteRuneLocation.Equipped,
                    equippedHeroId = "hero-a",
                    equippedSlotIndex = 0
                }
            },
            "editor-test-fingerprint");
    }

    static RemoteLegacyHeroProgressMigration CreateLegacyHeroes()
    {
        return new RemoteLegacyHeroProgressMigration(
            new[]
            {
                new RemoteHeroProgress
                {
                    heroId = "hero-a",
                    isOwned = true,
                    level = 10,
                    exp = 0
                }
            },
            "hero-a");
    }

    static RemoteLegacySkillProgressMigration CreateLegacySkills()
    {
        List<RemoteSkillProgress> skills = new();
        for (int skillId = 0; skillId <= 10; skillId++)
        {
            bool ownedOnFirstLaunch = skillId == 0
                || skillId == 1
                || skillId == 3
                || skillId == 4
                || skillId == 5
                || skillId == 6;
            skills.Add(new RemoteSkillProgress
            {
                skillId = skillId,
                isOwned = ownedOnFirstLaunch,
                level = 0,
                exp = 0
            });
        }

        return new RemoteLegacySkillProgressMigration(skills.ToArray());
    }

    static RemoteLegacyStageProgressMigration CreateLegacyStages()
    {
        return new RemoteLegacyStageProgressMigration(
            new[]
            {
                new RemoteStageProgress
                {
                    stageNumber = 1,
                    stageLevel = 1,
                    cleared = false,
                    rewardBoxes = new[]
                    {
                        new RemoteStageRewardBox { boxIndex = 1 },
                        new RemoteStageRewardBox { boxIndex = 2 },
                        new RemoteStageRewardBox { boxIndex = 3 }
                    }
                }
            });
    }

    sealed class FakeEconomyStore : IRemoteEconomyDataStore
    {
        public RemoteEconomySnapshotResponse Snapshot { get; } = new()
        {
            contentVersion = "editor-test-content-v1",
            heroContentVersion = "editor-test-hero-content-v1",
            skillContentVersion = "editor-test-skill-content-v1",
            stageContentVersion = "editor-test-stage-content-v1",
            boxContentVersion = "editor-test-box-content-v1",
            profileState = new RemotePlayerState
            {
                playerId = PlayerId,
                version = 2,
                profileMigrationVersion = RemoteUserProfileProjection.LegacyMigrationVersion,
                profile = new RemotePlayerProfile
                {
                    displayName = "Player",
                    equippedProfileIconId = "0"
                }
            },
            resources = new RemoteResourceState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.ResourceStateMigrationVersion,
                normalKey = 0,
                epicKey = 0,
                dungeonKey = 0,
                energy = 0,
                maxEnergy = NewPlayerBaselineV1.DefaultMaxEnergy,
                energyRecoverySeconds = NewPlayerBaselineV1.EnergyRecoverySeconds,
                nextEnergyRecoveryAt = 1_300,
                serverNow = 1_000,
                createdAt = 900,
                updatedAt = 1_000
            },
            box = new RemoteBoxState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.BoxStateMigrationVersion,
                contentVersion = "editor-test-box-content-v1",
                level = 1,
                selectedSkinId = "4000",
                skins = new[]
                {
                    new RemoteBoxSkinProgress { skinId = "4000", isUnlocked = true },
                    new RemoteBoxSkinProgress { skinId = "4001", isUnlocked = true }
                }
            },
            runeInstances = Array.Empty<RemoteRuneInstance>()
        };

        public bool FailFirstMutation { get; set; }
        public string NextMutationErrorCode { get; set; }
        public PendingRemoteEconomyCommand LastCommand { get; private set; }
        public List<string> ObservedRequestIds { get; } = new();
        public List<int> ObservedClientAttempts { get; } = new();
        public int EconomyLoadCount { get; private set; }

        public Task<RemoteEconomySnapshotResponse> LoadEconomyAsync(
            CancellationToken cancellationToken = default)
        {
            EconomyLoadCount++;
            return Task.FromResult(Clone(Snapshot));
        }

        public Task<RemoteEconomyCommandResponse> ExecuteEconomyCommandAsync(
            PendingRemoteEconomyCommand command,
            int clientAttempt,
            CancellationToken cancellationToken = default)
        {
            ObservedRequestIds.Add(command.requestId);
            ObservedClientAttempts.Add(clientAttempt);
            if (FailFirstMutation)
            {
                FailFirstMutation = false;
                throw new RemotePlayerApiException(0, "RETRY_LATER", string.Empty);
            }

            if (!string.IsNullOrWhiteSpace(NextMutationErrorCode))
            {
                string errorCode = NextMutationErrorCode;
                NextMutationErrorCode = null;
                throw new RemotePlayerApiException(
                    string.Equals(errorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal)
                        ? 409
                        : string.Equals(errorCode, "SERVICE_MAINTENANCE", StringComparison.Ordinal)
                            ? 503
                            : 400,
                    errorCode,
                    string.Empty);
            }

            LastCommand = command;
            Apply(command);
            return Task.FromResult(Clone(CreateResponse(command)));
        }

        RemoteEconomyCommandResponse CreateResponse(PendingRemoteEconomyCommand command)
        {
            RemoteGrantedReward[] grantedRewards = command.command switch
            {
                RemoteEconomyCommandNames.CompleteStage => new[]
                {
                    new RemoteGrantedReward { itemId = "gold", count = 500 }
                },
                RemoteEconomyCommandNames.ClaimStageReward => new[]
                {
                    new RemoteGrantedReward { itemId = "gold", count = 1000 },
                    new RemoteGrantedReward { itemId = "skill_0_piece", count = 50 }
                },
                _ => Array.Empty<RemoteGrantedReward>()
            };
            RemoteEconomyCommandResponse response = new()
            {
                requestId = command.requestId,
                command = command.command,
                contentVersion = Snapshot.contentVersion,
                heroContentVersion = Snapshot.heroContentVersion,
                skillContentVersion = Snapshot.skillContentVersion,
                stageContentVersion = Snapshot.stageContentVersion,
                boxContentVersion = Snapshot.boxContentVersion,
                grantedRewards = grantedRewards
            };

            switch (command.command)
            {
                case RemoteEconomyCommandNames.MigrateLegacyWalletV1:
                    response.includesWallet = true;
                    response.wallet = Clone(Snapshot.wallet);
                    break;
                case RemoteEconomyCommandNames.MigrateLegacyHeroProgressV1:
                    response.includesHeroes = true;
                    response.heroes = Clone(Snapshot.heroes);
                    break;
                case RemoteEconomyCommandNames.MigrateLegacySkillsV1:
                    response.includesSkills = true;
                    response.skills = Clone(Snapshot.skills);
                    break;
                case RemoteEconomyCommandNames.MigrateLegacyStageProgressV1:
                    response.includesStages = true;
                    response.stages = Clone(Snapshot.stages);
                    break;
                case RemoteEconomyCommandNames.BeginLegacyRunesMigrationV1:
                case RemoteEconomyCommandNames.FinalizeLegacyRunesMigrationV1:
                    response.includesRunes = true;
                    response.runes = Clone(Snapshot.runes);
                    break;
                case RemoteEconomyCommandNames.UploadLegacyRunesBatchV1:
                    response.includesRunes = true;
                    response.runes = Clone(Snapshot.runes);
                    response.includesRuneInstancePatch = true;
                    response.runeInstanceUpserts = CloneRuneInstances(command.payload.runeInstances);
                    response.runeInstanceRemovals = Array.Empty<string>();
                    break;
                case RemoteEconomyCommandNames.RenameProfile:
                    response.includesProfileState = true;
                    response.profileState = Clone(Snapshot.profileState);
                    response.includesWallet = true;
                    response.wallet = Clone(Snapshot.wallet);
                    break;
                case RemoteEconomyCommandNames.PurchaseHero:
                case RemoteEconomyCommandNames.UpgradeHero:
                    response.includesWallet = true;
                    response.wallet = Clone(Snapshot.wallet);
                    response.includesHeroes = true;
                    response.heroes = Clone(Snapshot.heroes);
                    break;
                case RemoteEconomyCommandNames.SelectHero:
                    response.includesHeroes = true;
                    response.heroes = Clone(Snapshot.heroes);
                    break;
                case RemoteEconomyCommandNames.SellRune:
                    response.includesWallet = true;
                    response.wallet = Clone(Snapshot.wallet);
                    response.includesRunes = true;
                    response.runes = Clone(Snapshot.runes);
                    response.includesRuneInstancePatch = true;
                    response.runeInstanceUpserts = Array.Empty<RemoteRuneInstance>();
                    response.runeInstanceRemovals = new[] { command.payload.ownedRuneId };
                    break;
                case RemoteEconomyCommandNames.EquipRune:
                case RemoteEconomyCommandNames.UnequipRune:
                    response.includesRunes = true;
                    response.runes = Clone(Snapshot.runes);
                    response.includesRuneInstancePatch = true;
                    response.runeInstanceUpserts = CloneRuneInstances(Snapshot.runeInstances);
                    response.runeInstanceRemovals = Array.Empty<string>();
                    break;
                case RemoteEconomyCommandNames.StartStageRun:
                    response.includesStages = true;
                    response.stages = Clone(Snapshot.stages);
                    response.includesActiveStageRun = true;
                    response.activeStageRun = Clone(Snapshot.activeStageRun);
                    break;
                case RemoteEconomyCommandNames.CompleteStage:
                    response.includesWallet = true;
                    response.wallet = Clone(Snapshot.wallet);
                    response.includesResources = true;
                    response.resources = Clone(Snapshot.resources);
                    response.includesSkills = true;
                    response.skills = Clone(Snapshot.skills);
                    response.includesStages = true;
                    response.stages = Clone(Snapshot.stages);
                    response.includesBox = true;
                    response.box = Clone(Snapshot.box);
                    response.includesActiveStageRun = true;
                    break;
                case RemoteEconomyCommandNames.UpgradeBox:
                    response.includesWallet = true;
                    response.wallet = Clone(Snapshot.wallet);
                    response.includesBox = true;
                    response.box = Clone(Snapshot.box);
                    break;
                case RemoteEconomyCommandNames.SelectBoxSkin:
                    response.includesBox = true;
                    response.box = Clone(Snapshot.box);
                    break;
                case RemoteEconomyCommandNames.AbandonStageRun:
                    response.includesActiveStageRun = true;
                    break;
                case RemoteEconomyCommandNames.ClaimStageReward:
                    response.includesWallet = true;
                    response.wallet = Clone(Snapshot.wallet);
                    response.includesResources = true;
                    response.resources = Clone(Snapshot.resources);
                    response.includesSkills = true;
                    response.skills = Clone(Snapshot.skills);
                    response.includesStages = true;
                    response.stages = Clone(Snapshot.stages);
                    break;
            }

            return response;
        }

        void Apply(PendingRemoteEconomyCommand command)
        {
            switch (command.command)
            {
                case RemoteEconomyCommandNames.MigrateLegacyWalletV1:
                    Snapshot.wallet = new RemoteWalletState
                    {
                        version = 1,
                        migrationVersion = RemoteEconomyProjection.LegacyWalletMigrationVersion,
                        gold = command.payload.gold,
                        gem = command.payload.gem
                    };
                    break;
                case RemoteEconomyCommandNames.MigrateLegacyHeroProgressV1:
                    Snapshot.heroes = new RemoteHeroState
                    {
                        version = 1,
                        migrationVersion = RemoteEconomyProjection.LegacyHeroProgressMigrationVersion,
                        contentVersion = Snapshot.heroContentVersion,
                        selectedHeroId = command.payload.selectedHeroId,
                        heroes = command.payload.heroProgress
                    };
                    break;
                case RemoteEconomyCommandNames.MigrateLegacySkillsV1:
                    Snapshot.skills = new RemoteSkillState
                    {
                        version = 1,
                        migrationVersion = RemoteEconomyProjection.LegacySkillsMigrationVersion,
                        contentVersion = Snapshot.skillContentVersion,
                        skills = command.payload.skillProgress
                    };
                    break;
                case RemoteEconomyCommandNames.MigrateLegacyStageProgressV1:
                    Snapshot.stages = new RemoteStageState
                    {
                        version = 1,
                        migrationVersion = RemoteEconomyProjection.LegacyStageProgressMigrationVersion,
                        contentVersion = Snapshot.stageContentVersion,
                        stages = command.payload.stageProgress
                    };
                    break;
                case RemoteEconomyCommandNames.BeginLegacyRunesMigrationV1:
                    Snapshot.runes = new RemoteRuneState
                    {
                        version = 1,
                        migrationStatus = "UPLOADING",
                        migrationId = "test-migration",
                        sourceFingerprint = command.payload.sourceFingerprint,
                        expectedCount = command.payload.expectedRuneCount,
                        heroEligibility = command.payload.heroEligibility,
                        equipment = Array.Empty<RemoteRuneEquipment>()
                    };
                    Snapshot.runeInstances = Array.Empty<RemoteRuneInstance>();
                    break;
                case RemoteEconomyCommandNames.UploadLegacyRunesBatchV1:
                    Snapshot.runeInstances = AppendRuneInstances(
                        Snapshot.runeInstances,
                        command.payload.runeInstances);
                    Snapshot.runes.uploadedCount += command.payload.runeInstances.Length;
                    Snapshot.runes.totalCount += command.payload.runeInstances.Length;
                    Snapshot.runes.version++;
                    break;
                case RemoteEconomyCommandNames.FinalizeLegacyRunesMigrationV1:
                    Snapshot.runes.version++;
                    Snapshot.runes.migrationVersion = RemoteEconomyProjection.LegacyRunesMigrationVersion;
                    Snapshot.runes.migrationStatus = "COMPLETE";
                    break;
                case RemoteEconomyCommandNames.RenameProfile:
                    Snapshot.profileState.version++;
                    Snapshot.profileState.profile.displayName = command.payload.displayName;
                    Snapshot.wallet.version++;
                    Snapshot.wallet.gem -= 300;
                    break;
                case RemoteEconomyCommandNames.EquipRune:
                {
                    RemoteRuneInstance target = FindRune(command.payload.ownedRuneId);
                    if (target != null)
                    {
                        foreach (RemoteRuneInstance rune in Snapshot.runeInstances)
                        {
                            if (rune != target
                                && rune.location == RemoteRuneLocation.Equipped
                                && rune.equippedHeroId == command.payload.heroId
                                && rune.equippedSlotIndex == command.payload.slotIndex)
                            {
                                rune.location = RemoteRuneLocation.Inventory;
                                rune.equippedHeroId = string.Empty;
                                rune.equippedSlotIndex = -1;
                            }
                        }

                        target.location = RemoteRuneLocation.Equipped;
                        target.equippedHeroId = command.payload.heroId;
                        target.equippedSlotIndex = command.payload.slotIndex;
                    }

                    Snapshot.runes.version++;
                    break;
                }
                case RemoteEconomyCommandNames.UnequipRune:
                    foreach (RemoteRuneInstance rune in Snapshot.runeInstances)
                    {
                        if (rune.location == RemoteRuneLocation.Equipped
                            && rune.equippedHeroId == command.payload.heroId
                            && rune.equippedSlotIndex == command.payload.slotIndex)
                        {
                            rune.location = RemoteRuneLocation.Inventory;
                            rune.equippedHeroId = string.Empty;
                            rune.equippedSlotIndex = -1;
                        }
                    }

                    Snapshot.runes.version++;
                    break;
                case RemoteEconomyCommandNames.SellRune:
                {
                    List<RemoteRuneInstance> remaining = new();
                    foreach (RemoteRuneInstance rune in Snapshot.runeInstances)
                    {
                        if (!string.Equals(
                                rune.ownedRuneId,
                                command.payload.ownedRuneId,
                                StringComparison.Ordinal))
                        {
                            remaining.Add(rune);
                        }
                    }

                    Snapshot.runeInstances = remaining.ToArray();
                    Snapshot.runes.version++;
                    Snapshot.runes.totalCount = Math.Max(0, Snapshot.runes.totalCount - 1);
                    Snapshot.runes.uploadedCount = Math.Max(0, Snapshot.runes.uploadedCount - 1);
                    break;
                }
                case RemoteEconomyCommandNames.SelectHero:
                    Snapshot.heroes.version++;
                    Snapshot.heroes.selectedHeroId = command.payload.heroId;
                    break;
                case RemoteEconomyCommandNames.StartStageRun:
                    Snapshot.activeStageRun = new RemoteStageRun
                    {
                        runId = "stage-run-1",
                        stageNumber = command.payload.stageNumber,
                        stageLevel = command.payload.stageLevel,
                        startedAt = 100,
                        minCompleteAt = 200,
                        expiresAt = 1000
                    };
                    Snapshot.stages.version++;
                    break;
                case RemoteEconomyCommandNames.CompleteStage:
                    RemoteStageProgress completedStage = Snapshot.stages.stages[0];
                    completedStage.cleared = true;
                    completedStage.rewardBoxes[0].unlocked = true;
                    completedStage.rewardBoxes[1].unlocked = true;
                    completedStage.rewardBoxes[2].unlocked = true;
                    Snapshot.stages.version++;
                    Snapshot.wallet.version++;
                    Snapshot.wallet.gold += 500;
                    Snapshot.box.version++;
                    Snapshot.activeStageRun = null;
                    break;
                case RemoteEconomyCommandNames.UpgradeBox:
                    Snapshot.wallet.version++;
                    Snapshot.wallet.gold -= 1_000;
                    Snapshot.box.version++;
                    Snapshot.box.level++;
                    break;
                case RemoteEconomyCommandNames.SelectBoxSkin:
                    Snapshot.box.version++;
                    Snapshot.box.selectedSkinId = command.payload.boxSkinId;
                    break;
                case RemoteEconomyCommandNames.AbandonStageRun:
                    Snapshot.activeStageRun = null;
                    break;
                case RemoteEconomyCommandNames.ClaimStageReward:
                    Snapshot.stages.stages[0].rewardBoxes[2].claimed = true;
                    Snapshot.stages.version++;
                    Snapshot.wallet.version++;
                    Snapshot.wallet.gold += 1000;
                    Snapshot.skills.version++;
                    Snapshot.skills.skills[0].exp += 50;
                    break;
            }
        }

        RemoteRuneInstance FindRune(string ownedRuneId)
        {
            foreach (RemoteRuneInstance rune in Snapshot.runeInstances)
            {
                if (string.Equals(rune.ownedRuneId, ownedRuneId, StringComparison.Ordinal))
                {
                    return rune;
                }
            }

            return null;
        }

        static RemoteRuneInstance[] AppendRuneInstances(
            RemoteRuneInstance[] existing,
            RemoteRuneInstance[] added)
        {
            List<RemoteRuneInstance> result = new();
            if (existing != null)
            {
                result.AddRange(CloneRuneInstances(existing));
            }

            if (added != null)
            {
                result.AddRange(CloneRuneInstances(added));
            }

            return result.ToArray();
        }

        static RemoteRuneInstance[] CloneRuneInstances(RemoteRuneInstance[] source)
        {
            if (source == null || source.Length == 0)
            {
                return Array.Empty<RemoteRuneInstance>();
            }

            RemoteRuneInstance[] copy = new RemoteRuneInstance[source.Length];
            for (int index = 0; index < source.Length; index++)
            {
                RemoteRuneInstance rune = source[index];
                copy[index] = rune == null
                    ? null
                    : new RemoteRuneInstance
                    {
                        ownedRuneId = rune.ownedRuneId,
                        runeDefinitionId = rune.runeDefinitionId,
                        location = rune.location,
                        equippedHeroId = rune.equippedHeroId,
                        equippedSlotIndex = rune.equippedSlotIndex
                    };
            }

            return copy;
        }

        static T Clone<T>(T source) where T : class
        {
            return source == null
                ? null
                : JsonUtility.FromJson<T>(JsonUtility.ToJson(source));
        }
    }
}
#endif
