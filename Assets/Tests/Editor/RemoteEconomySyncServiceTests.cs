#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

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
        RemoteLegacyRuneMigration localRunes = CreateLegacyRunes();

        try
        {
            using RemoteEconomySyncService service = new(store);
            RemoteEconomySyncResult initialization = await service.InitializeAsync(
                new CurrencyData { gold = 40, gem = 500 },
                localRunes);

            Assert.That(initialization.Status, Is.EqualTo(RemoteEconomySyncStatus.Migrated));
            Assert.That(initialization.Snapshot.wallet.gold, Is.EqualTo(40));
            Assert.That(initialization.Snapshot.wallet.gem, Is.EqualTo(500));
            Assert.That(RemoteEconomyProjection.IsWalletMigrationComplete(initialization.Snapshot.wallet), Is.True);
            Assert.That(RemoteEconomyProjection.IsRuneMigrationComplete(initialization.Snapshot.runes), Is.True);
            Assert.That(initialization.Snapshot.runeInstances, Has.Length.EqualTo(2));

            int expectedProfileVersion = initialization.Snapshot.profileState.version;
            int expectedWalletVersion = initialization.Snapshot.wallet.version;
            RemoteEconomyCommandResult rename = await service.RenameProfileAsync("Server Name");

            Assert.That(rename.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.RenameProfile));
            Assert.That(store.LastCommand.expectedProfileVersion, Is.EqualTo(expectedProfileVersion));
            Assert.That(store.LastCommand.expectedWalletVersion, Is.EqualTo(expectedWalletVersion));
            Assert.That(rename.Snapshot.profileState.profile.displayName, Is.EqualTo("Server Name"));
            Assert.That(rename.Snapshot.wallet.gem, Is.EqualTo(200));

            int expectedRuneVersion = rename.Snapshot.runes.version;
            RemoteEconomyCommandResult equip = await service.EquipRuneAsync("rune-inventory", "hero-a", 0);

            Assert.That(equip.IsSuccess, Is.True);
            Assert.That(store.LastCommand.command, Is.EqualTo(RemoteEconomyCommandNames.EquipRune));
            Assert.That(store.LastCommand.expectedRuneVersion, Is.EqualTo(expectedRuneVersion));
            Assert.That(equip.Snapshot.runes.version, Is.EqualTo(expectedRuneVersion + 1));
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
        RemoteLegacyRuneMigration localRunes = CreateLegacyRunes();

        try
        {
            using RemoteEconomySyncService service = new(store);
            await service.InitializeAsync(new CurrencyData { gold = 0, gem = 500 }, localRunes);

            // The first transient failure was consumed by migration. Make the
            // name command itself prove that its retry reused one request ID.
            store.FailFirstMutation = true;
            store.ObservedRequestIds.Clear();
            RemoteEconomyCommandResult result = await service.RenameProfileAsync("Retry Name");

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(store.ObservedRequestIds, Has.Count.EqualTo(2));
            Assert.That(store.ObservedRequestIds[0], Is.EqualTo(store.ObservedRequestIds[1]));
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
            new[]
            {
                new RemoteRuneHeroEligibility
                {
                    heroId = "hero-a",
                    isOwned = true,
                    level = 10
                }
            },
            "editor-test-fingerprint");
    }

    sealed class FakeEconomyStore : IRemoteEconomyDataStore
    {
        public RemoteEconomySnapshotResponse Snapshot { get; } = new()
        {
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
            runeInstances = Array.Empty<RemoteRuneInstance>()
        };

        public bool FailFirstMutation { get; set; }
        public PendingRemoteEconomyCommand LastCommand { get; private set; }
        public List<string> ObservedRequestIds { get; } = new();

        public Task<RemoteEconomySnapshotResponse> LoadEconomyAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Snapshot);
        }

        public Task<RemoteEconomyCommandResponse> ExecuteEconomyCommandAsync(
            PendingRemoteEconomyCommand command,
            CancellationToken cancellationToken = default)
        {
            ObservedRequestIds.Add(command.requestId);
            if (FailFirstMutation)
            {
                FailFirstMutation = false;
                throw new RemotePlayerApiException(0, "RETRY_LATER", string.Empty);
            }

            LastCommand = command;
            Apply(command);
            return Task.FromResult(new RemoteEconomyCommandResponse
            {
                requestId = command.requestId,
                command = command.command,
                profileState = Snapshot.profileState,
                wallet = Snapshot.wallet,
                runes = Snapshot.runes
            });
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
                    break;
                case RemoteEconomyCommandNames.UploadLegacyRunesBatchV1:
                    Snapshot.runeInstances = command.payload.runeInstances;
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
                case RemoteEconomyCommandNames.UnequipRune:
                case RemoteEconomyCommandNames.SellRune:
                    Snapshot.runes.version++;
                    break;
            }
        }
    }
}
#endif
