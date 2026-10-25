#if UNITY_INCLUDE_TESTS
using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

public sealed class RemoteUserProfileProjectionTests
{
    [Test]
    public void Projection_ContainsTheRuntimeProfileWithoutTheLocalUid()
    {
        UserProfileData local = new()
        {
            uid = "LOCAL-should-not-upload",
            userName = "  Internal Tester  ",
            level = 42,
            exp = 987,
            highestCombatPower = 123456,
            equippedProfileIconId = "  7  ",
            languageCode = "ko",
            countryCode = "LOCAL-UNTRUSTED",
            unlockedProfileIconIds = new() { "0", "7" }
        };

        RemotePlayerProfile projection = RemoteUserProfileProjection.FromLocal(
            local,
            new RemotePlayerProfile { tutorialComplete = true, countryCode = "KR" });

        Assert.That(projection.displayName, Is.EqualTo("Internal Tester"));
        Assert.That(projection.equippedProfileIconId, Is.EqualTo("7"));
        Assert.That(projection.tutorialComplete, Is.True);
        Assert.That(projection.languageCode, Is.EqualTo("ko"));
        Assert.That(projection.countryCode, Is.EqualTo("KR"));
        Assert.That(projection.level, Is.EqualTo(42));
        Assert.That(projection.exp, Is.EqualTo(987));
        Assert.That(projection.highestCombatPower, Is.EqualTo(123456));
        Assert.That(projection.unlockedProfileIconIds, Is.EqualTo(new[] { "0", "7" }));
        Assert.That(Array.Exists(projection.GetType().GetFields(), field => field.Name == "uid"), Is.False);
    }

    [Test]
    public void ApplyToLocalCache_UsesTheServerOwnedProgressAndUnlockedIcons()
    {
        UserProfileData local = new()
        {
            uid = "LOCAL-old",
            userName = "Local Name",
            level = 12,
            exp = 34,
            highestCombatPower = 5678,
            equippedProfileIconId = "1",
            unlockedProfileIconIds = new() { "0", "1", "5" }
        };
        RemotePlayerState state = new()
        {
            playerId = "server-player-id",
            profile = new RemotePlayerProfile
            {
                displayName = "Server Name",
                equippedProfileIconId = "5",
                tutorialComplete = false,
                countryCode = "KR",
                level = 8,
                exp = 10,
                highestCombatPower = 300,
                unlockedProfileIconIds = new[] { "0", "5" }
            }
        };

        RemoteUserProfileProjection.ApplyToLocalCache(local, state);

        Assert.That(local.uid, Is.EqualTo("server-player-id"));
        Assert.That(local.userName, Is.EqualTo("Server Name"));
        Assert.That(local.equippedProfileIconId, Is.EqualTo("5"));
        Assert.That(local.countryCode, Is.EqualTo("KR"));
        Assert.That(local.level, Is.EqualTo(8));
        Assert.That(local.exp, Is.EqualTo(10));
        Assert.That(local.highestCombatPower, Is.EqualTo(300));
        Assert.That(local.unlockedProfileIconIds, Is.EquivalentTo(new[] { "0", "5" }));
    }

    [Test]
    public void MigrationMarker_RequiresExactLegacyVersion()
    {
        RemotePlayerState complete = new()
        {
            profileMigrationVersion = RemoteUserProfileProjection.LegacyMigrationVersion
        };
        RemotePlayerState different = new()
        {
            profileMigrationVersion = "other-migration"
        };

        Assert.That(RemoteUserProfileProjection.IsMigrationComplete(complete), Is.True);
        Assert.That(RemoteUserProfileProjection.IsMigrationComplete(different), Is.False);
        Assert.That(RemoteUserProfileProjection.IsMigrationComplete(null), Is.False);
    }

    [Test]
    public void ProfileCommandOutbox_RetainsTheOriginalRequestIdUntilAcknowledged()
    {
        const string playerId = "editor-test-profile-command-player";
        RemotePlayerCommandOutbox.ClearProfileCommand(playerId);
        PendingRemotePlayerProfileCommand pending = new()
        {
            command = RemotePlayerCommandNames.SetUserProfile,
            requestId = "same-request-id-on-retry",
            expectedVersion = 7,
            profile = new RemotePlayerProfile
            {
                displayName = "Player",
                equippedProfileIconId = "0"
            }
        };

        try
        {
            RemotePlayerCommandOutbox.SaveProfileCommand(playerId, pending);
            PendingRemotePlayerProfileCommand loaded = RemotePlayerCommandOutbox.LoadProfileCommand(playerId);

            Assert.That(loaded.requestId, Is.EqualTo(pending.requestId));
            Assert.That(loaded.expectedVersion, Is.EqualTo(7));
            Assert.That(loaded.command, Is.EqualTo(RemotePlayerCommandNames.SetUserProfile));
            Assert.That(loaded.profile.equippedProfileIconId, Is.EqualTo("0"));
        }
        finally
        {
            RemotePlayerCommandOutbox.ClearProfileCommand(playerId);
        }
    }

    [Test]
    public async Task SaveProjectionAsync_PreservesTheLocalIntentBeforeApplyingTheServerCache()
    {
        const string playerId = "editor-test-profile-save-intent";
        RemotePlayerCommandOutbox.ClearProfileCommand(playerId);
        FakeRemotePlayerDataStore store = new(new RemotePlayerState
        {
            playerId = playerId,
            version = 2,
            profileMigrationVersion = RemoteUserProfileProjection.LegacyMigrationVersion,
            profile = new RemotePlayerProfile
            {
                displayName = "Server Name",
                equippedProfileIconId = "0"
            }
        });
        UserProfileData local = new()
        {
            userName = "Local New Name",
            equippedProfileIconId = "5"
        };

        try
        {
            using RemoteUserProfileSyncService service = new(store);
            await service.SaveProjectionAsync(local, store.State);

            Assert.That(store.LastSavedProfile.displayName, Is.EqualTo("Local New Name"));
            Assert.That(store.LastSavedProfile.equippedProfileIconId, Is.EqualTo("5"));
            Assert.That(local.userName, Is.EqualTo("Local New Name"));
            Assert.That(local.equippedProfileIconId, Is.EqualTo("5"));
        }
        finally
        {
            RemotePlayerCommandOutbox.ClearProfileCommand(playerId);
        }
    }

    sealed class FakeRemotePlayerDataStore : IRemotePlayerDataStore
    {
        public RemotePlayerState State { get; private set; }
        public RemotePlayerProfile LastSavedProfile { get; private set; }

        public FakeRemotePlayerDataStore(RemotePlayerState state)
        {
            State = state;
        }

        public Task<RemotePlayerBootstrapResponse> LoadBootstrapAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new RemotePlayerBootstrapResponse { state = State });
        }

        public Task<RemotePlayerProfileResponse> LoadProfileAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new RemotePlayerProfileResponse { state = State });
        }

        public Task<RemotePlayerMutationResponse> SaveProfileAsync(
            RemotePlayerProfile profile,
            int expectedVersion,
            string requestId = null,
            CancellationToken cancellationToken = default)
        {
            LastSavedProfile = profile;
            State = new RemotePlayerState
            {
                playerId = State.playerId,
                version = expectedVersion + 1,
                profileMigrationVersion = State.profileMigrationVersion,
                profile = new RemotePlayerProfile
                {
                    displayName = profile.displayName,
                    equippedProfileIconId = profile.equippedProfileIconId,
                    tutorialComplete = profile.tutorialComplete
                }
            };
            return Task.FromResult(new RemotePlayerMutationResponse { state = State });
        }

        public Task<RemotePlayerMutationResponse> MigrateLegacyUserProfileAsync(
            RemotePlayerProfile profile,
            int expectedVersion,
            string requestId = null,
            CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("This test starts from a migrated profile.");
        }
    }
}
#endif
