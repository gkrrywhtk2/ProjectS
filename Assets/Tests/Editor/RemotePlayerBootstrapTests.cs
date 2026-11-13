#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class RemotePlayerBootstrapTests
{
    [TestCase("Player")]
    [TestCase("Player#A000")]
    [TestCase("Player#A999")]
    [TestCase("Player#B000")]
    [TestCase("Player#Z999")]
    public void Validate_ServerOnlyBootstrapWithCompleteSnapshot_IsReady(string displayName)
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: displayName,
            created: true,
            version: 1,
            storageMode: RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);

        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            bootstrap,
            CreateCompleteEconomySnapshot(bootstrap.state));

        Assert.That(validation.Status, Is.EqualTo(RemoteBootstrapServerStateStatus.ServerStateReady));
        Assert.That(validation.IsServerOnlyStorage, Is.True);
        Assert.That(validation.IsReady, Is.True);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Player#A00")]
    [TestCase("Player#A0000")]
    [TestCase("Player#a000")]
    [TestCase("Player#@000")]
    [TestCase("Player#[000")]
    [TestCase("player#A000")]
    [TestCase("Player#1000")]
    [TestCase("Player#A00x")]
    [TestCase("Player#A０００")]
    [TestCase("Player#A000 ")]
    public void Validate_FreshPlayerWithInvalidAssignedName_FailsClosed(string displayName)
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName, true, 1, RemotePlayerState.ServerOnlyStorageMode,
            RemoteUserProfileProjection.LegacyMigrationVersion);

        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            bootstrap, CreateCompleteEconomySnapshot(bootstrap.state));

        Assert.That(validation.IsReady, Is.False);
        Assert.That(validation.FailureReason, Does.Contain("profile"));
    }

    [Test]
    public void Validate_FreshBootstrapAndSnapshotWithDifferentAssignedNames_FailsClosed()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            "Player#A000", true, 1, RemotePlayerState.ServerOnlyStorageMode,
            RemoteUserProfileProjection.LegacyMigrationVersion);
        RemoteEconomySnapshotResponse snapshot = CreateCompleteEconomySnapshot(bootstrap.state);
        snapshot.profileState = CreateBootstrap(
            "Player#A001", true, 1, RemotePlayerState.ServerOnlyStorageMode,
            RemoteUserProfileProjection.LegacyMigrationVersion).state;

        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            bootstrap, snapshot);

        Assert.That(validation.IsReady, Is.False);
        Assert.That(validation.FailureReason, Does.Contain("profile"));
    }

    [Test]
    public void Validate_ServerOnlyBootstrapWithMissingAggregate_FailsClosed()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: "Player",
            created: true,
            version: 1,
            storageMode: RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
        RemoteEconomySnapshotResponse incompleteSnapshot = CreateCompleteEconomySnapshot(bootstrap.state);
        incompleteSnapshot.runes = null;

        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            bootstrap,
            incompleteSnapshot);

        Assert.That(validation.Status, Is.EqualTo(RemoteBootstrapServerStateStatus.ServerStateIncomplete));
        Assert.That(validation.IsReady, Is.False);
    }

    [Test]
    public void Validate_ServerOnlyBootstrapWithMissingResourceState_FailsClosed()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: "Player",
            created: true,
            version: 1,
            storageMode: RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
        RemoteEconomySnapshotResponse incompleteSnapshot = CreateCompleteEconomySnapshot(bootstrap.state);
        incompleteSnapshot.resources = null;

        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            bootstrap,
            incompleteSnapshot);

        Assert.That(validation.Status, Is.EqualTo(RemoteBootstrapServerStateStatus.ServerStateIncomplete));
        Assert.That(validation.IsReady, Is.False);
    }

    [Test]
    public void Validate_ServerOnlyBootstrapWithWrongFreshBaseline_FailsClosed()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: NewPlayerBaselineV2.DefaultDisplayName,
            created: true,
            version: 1,
            storageMode: RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
        RemoteEconomySnapshotResponse invalidSnapshot = CreateCompleteEconomySnapshot(bootstrap.state);
        invalidSnapshot.heroes.selectedHeroId = "hero_funky";

        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            bootstrap,
            invalidSnapshot);

        Assert.That(validation.Status, Is.EqualTo(RemoteBootstrapServerStateStatus.ServerStateIncomplete));
        Assert.That(validation.IsReady, Is.False);
        Assert.That(validation.FailureReason, Does.Contain("hero selection"));
    }

    [TestCase("Player")]
    [TestCase("Player#C123")]
    [TestCase("My chosen name")]
    public void Validate_ExistingServerOnlyPlayer_DoesNotRetroactivelyApplyFreshBaseline(string displayName)
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: displayName,
            created: false,
            version: 1,
            storageMode: RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
        bootstrap.state.newPlayerBaselineVersion = 0;
        RemoteEconomySnapshotResponse existingSnapshot = CreateCompleteEconomySnapshot(bootstrap.state);
        existingSnapshot.heroes.selectedHeroId = string.Empty;
        existingSnapshot.heroes.heroes[0].isOwned = false;
        existingSnapshot.skills.skills[0].level = 0;

        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            bootstrap,
            existingSnapshot);

        Assert.That(validation.Status, Is.EqualTo(RemoteBootstrapServerStateStatus.ServerStateReady));
        Assert.That(validation.IsReady, Is.True);
    }

    [Test]
    public void ServerPlayerCacheDirectory_IsDistinctFromLegacyRoot()
    {
        string path = PlayerDataCacheDirectory.GetSaveDirectoryPathForServerPlayer(
            "player/one",
            "/tmp/projects");

        Assert.That(path, Does.Contain("server-player-cache"));
        Assert.That(path, Does.Not.EqualTo("/tmp/projects"));
        Assert.That(path, Does.Not.Contain("player/one"));
    }

    [Test]
    public void Handshake_UsesOnlyBootstrapAndServerSnapshot()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: "Player",
            created: true,
            version: 1,
            storageMode: RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
        BootstrapStore store = new(bootstrap, CreateCompleteEconomySnapshot(bootstrap.state));
        using RemoteGuestBootstrapService service = new(store, store);

        RemoteGuestBootstrapResult result = service.HandshakeAsync().GetAwaiter().GetResult();

        Assert.That(store.BootstrapLoadCount, Is.EqualTo(1));
        Assert.That(store.EconomyLoadCount, Is.EqualTo(1));
        Assert.That(result.ServerStateValidation.IsReady, Is.True);
    }

    [Test]
    public void Handshake_UsesCompleteSnapshotEmbeddedInBootstrap()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: "Player",
            created: true,
            version: 1,
            storageMode: RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
        bootstrap.economySnapshot = CreateCompleteEconomySnapshot(bootstrap.state);
        BootstrapStore store = new(bootstrap, null);
        using RemoteGuestBootstrapService service = new(store, store);

        RemoteGuestBootstrapResult result = service.HandshakeAsync().GetAwaiter().GetResult();

        Assert.That(store.BootstrapLoadCount, Is.EqualTo(1));
        Assert.That(store.EconomyLoadCount, Is.Zero);
        Assert.That(result.ServerStateValidation.IsReady, Is.True);
    }

    [Test]
    public void Handshake_ReplaysPendingSnapshotBeforeReturningGameplayState()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
                displayName: "Player", created: false, version: 2,
                storageMode: RemotePlayerState.ServerOnlyStorageMode,
                profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
            RemoteEconomySnapshotResponse before = CreateCompleteEconomySnapshot(bootstrap.state);
            before.snapshotVersion = 3;
            RemoteEconomySnapshotResponse after = CreateCompleteEconomySnapshot(bootstrap.state);
            after.snapshotVersion = 4;
            after.wallet.gold = 75;
            RemoteSnapshotSaveOutbox outbox = new(directory);
            outbox.Enqueue(bootstrap.state.playerId, new RemotePlayerSnapshotSaveRequest
            {
                requestId = "pending-bootstrap-save",
                trigger = RemotePlayerSnapshotSaveTrigger.ItemPurchased.ToString(),
                expectedSnapshotVersion = 3,
                snapshot = before
            });
            BootstrapStore store = new(bootstrap, before)
            {
                NextSnapshotSaveResponse = new RemotePlayerSnapshotSaveResponse
                {
                    requestId = "pending-bootstrap-save",
                    snapshotVersion = 4,
                    snapshot = after
                }
            };
            using RemoteGuestBootstrapService service = new(store, store, outbox);

            RemoteGuestBootstrapResult result = service.HandshakeAsync().GetAwaiter().GetResult();

            Assert.That(store.LastSnapshotSaveRequestId, Is.EqualTo("pending-bootstrap-save"));
            Assert.That(result.EconomySnapshot.snapshotVersion, Is.EqualTo(4));
            Assert.That(result.EconomySnapshot.wallet.gold, Is.EqualTo(75));
            Assert.That(result.Bootstrap.economySnapshot, Is.SameAs(result.EconomySnapshot));
            Assert.That(outbox.LoadAll(bootstrap.state.playerId), Is.Empty);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void Handshake_ConflictingPendingSnapshotRetainsFileAndBlocksEntry()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
                displayName: "Player", created: false, version: 2,
                storageMode: RemotePlayerState.ServerOnlyStorageMode,
                profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
            RemoteEconomySnapshotResponse snapshot = CreateCompleteEconomySnapshot(bootstrap.state);
            snapshot.snapshotVersion = 3;
            RemoteSnapshotSaveOutbox outbox = new(directory);
            outbox.Enqueue(bootstrap.state.playerId, new RemotePlayerSnapshotSaveRequest
            {
                requestId = "conflicting-save",
                trigger = RemotePlayerSnapshotSaveTrigger.StageEnded.ToString(),
                expectedSnapshotVersion = 3,
                snapshot = snapshot
            });
            BootstrapStore store = new(bootstrap, snapshot)
            {
                NextSnapshotSaveFailure = new RemotePlayerApiException(409, "STATE_REVISION_CONFLICT", "")
            };
            using RemoteGuestBootstrapService service = new(store, store, outbox);

            Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.HandshakeAsync());
            Assert.That(outbox.LoadAll(bootstrap.state.playerId), Has.Count.EqualTo(1));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void Handshake_ObsoleteProgressionSnapshotRestoresServerStateWithoutBlockingEntry()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2,
                RemotePlayerState.ServerOnlyStorageMode, RemoteUserProfileProjection.LegacyMigrationVersion);
            var oldSnapshot = CreateCompleteEconomySnapshot(bootstrap.state);
            oldSnapshot.snapshotVersion = 3;
            oldSnapshot.wallet.gold = 99999;
            var freshState = JsonUtility.FromJson<RemotePlayerState>(JsonUtility.ToJson(bootstrap.state));
            freshState.profile.level = 5;
            freshState.profile.exp = 40;
            freshState.profile.progressionVersion = 8;
            var fresh = CreateCompleteEconomySnapshot(freshState);
            fresh.snapshotVersion = 4;
            fresh.wallet.gold = 75;
            var outbox = new RemoteSnapshotSaveOutbox(directory);
            outbox.Enqueue(bootstrap.state.playerId, new RemotePlayerSnapshotSaveRequest
            {
                requestId = "obsolete-progression-bootstrap", expectedSnapshotVersion = 3,
                trigger = RemotePlayerSnapshotSaveTrigger.StageEnded.ToString(), snapshot = oldSnapshot
            });
            BootstrapStore store = new(bootstrap, oldSnapshot)
            {
                NextSnapshotSaveFailure = new RemotePlayerApiException(409, "PROGRESSION_REVISION_CONFLICT", ""),
                NextProgressionResponse = new RemotePlayerProgressionResponse
                {
                    progression = new RemotePlayerProgressionState { version = 8, level = 5, exp = 40 }, snapshot = fresh
                }
            };
            using var service = new RemoteGuestBootstrapService(store, store, outbox);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(result.ServerStateValidation.IsReady, Is.True);
            Assert.That(result.EconomySnapshot.wallet.gold, Is.EqualTo(75));
            Assert.That(result.Bootstrap.state.profile.level, Is.EqualTo(5));
            Assert.That(result.Bootstrap.state.profile.progressionVersion, Is.EqualTo(8));
            Assert.That(outbox.LoadAll(bootstrap.state.playerId), Is.Empty);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void Handshake_BlockedServiceControl_DoesNotLoadEconomy()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: "Player",
            created: false,
            version: 1,
            storageMode: RemotePlayerState.ServerOnlyStorageMode,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);
        bootstrap.serviceControl.access = RemoteServiceControl.AccessMaintenance;
        bootstrap.serviceControl.mode = "HARD_MAINTENANCE";
        BootstrapStore store = new(bootstrap, CreateCompleteEconomySnapshot(bootstrap.state));
        using RemoteGuestBootstrapService service = new(store, store);

        Assert.Throws<RemoteServiceAccessException>(
            () => service.HandshakeAsync().GetAwaiter().GetResult());
        Assert.That(store.BootstrapLoadCount, Is.EqualTo(1));
        Assert.That(store.EconomyLoadCount, Is.Zero);
    }

    [Test]
    public void SigV4Signer_UsesTemporarySessionTokenAndPayloadHash()
    {
        AwsTemporaryCredentials credentials = new(
            "ASIAEXAMPLE",
            "exampleSecret",
            "example-session-token",
            DateTimeOffset.UtcNow.AddHours(1));
        byte[] payload = Encoding.UTF8.GetBytes("{\"example\":true}");

        AwsSignedRequestHeaders signed = AwsSigV4Signer.Sign(
            "PUT",
            new Uri("https://example.execute-api.ap-northeast-2.amazonaws.com/dev/profile"),
            "ap-northeast-2",
            "execute-api",
            credentials,
            payload,
            new DateTime(2026, 9, 26, 0, 0, 0, DateTimeKind.Utc));

        Assert.That(signed.AmzDate, Is.EqualTo("20260926T000000Z"));
        Assert.That(signed.PayloadHash, Is.EqualTo(AwsSigV4Signer.ComputeSha256Hex(payload)));
        Assert.That(signed.SessionToken, Is.EqualTo("example-session-token"));
        Assert.That(signed.Authorization, Does.Contain("Credential=ASIAEXAMPLE/20260926/ap-northeast-2/execute-api/aws4_request"));
        Assert.That(signed.Authorization, Does.Contain("x-amz-security-token"));
    }

    [TestCase(RuntimePlatform.OSXEditor, ProjectSClientPlatform.MacOS)]
    [TestCase(RuntimePlatform.OSXPlayer, ProjectSClientPlatform.MacOS)]
    [TestCase(RuntimePlatform.IPhonePlayer, ProjectSClientPlatform.IOS)]
    [TestCase(RuntimePlatform.Android, ProjectSClientPlatform.Android)]
    [TestCase(RuntimePlatform.WindowsPlayer, ProjectSClientPlatform.Unknown)]
    public void ClientPlatform_MapsOnlySupportedRuntimePlatforms(
        RuntimePlatform runtimePlatform,
        string expectedPlatform)
    {
        Assert.That(ProjectSClientPlatform.Resolve(runtimePlatform), Is.EqualTo(expectedPlatform));
    }

    [Test]
    public void ClientPlatform_RequestHeaders_IncludeVersionAndIntegerBuild()
    {
        IReadOnlyDictionary<string, string> headers = ProjectSClientPlatform.CreateRequestHeaders(
            "1.2.3",
            42,
            "dev");

        Assert.That(headers[ProjectSClientPlatform.VersionHeaderName], Is.EqualTo("1.2.3"));
        Assert.That(headers[ProjectSClientPlatform.BuildHeaderName], Is.EqualTo("42"));
        Assert.That(headers[ProjectSClientPlatform.EnvironmentHeaderName], Is.EqualTo("dev"));
        Assert.That(headers[ProjectSClientPlatform.HeaderName], Is.Not.Empty);
        Assert.That(headers[ProjectSClientPlatform.DeviceModelHeaderName], Is.Not.Empty);
        Assert.That(headers[ProjectSClientPlatform.DeviceModelHeaderName], Does.Not.Contain("\r"));
        Assert.That(headers[ProjectSClientPlatform.DeviceModelHeaderName], Does.Not.Contain("\n"));
        Assert.That(headers[ProjectSClientPlatform.RegionHeaderName], Is.Not.Empty);
        Assert.That(headers[ProjectSClientPlatform.TextProtocolHeaderName], Is.EqualTo("keys-v1"));
    }

    [TestCase(0, true)]
    [TestCase(408, true)]
    [TestCase(425, true)]
    [TestCase(426, false)]
    [TestCase(429, true)]
    [TestCase(500, true)]
    [TestCase(503, true)]
    [TestCase(400, false)]
    public void NetworkRetryPolicy_RetriesOnlyTransientFailures(long statusCode, bool expected)
    {
        Assert.That(ProjectSNetworkRetryPolicy.IsTransientStatusCode(statusCode), Is.EqualTo(expected));
    }

    [Test]
    public void CognitoIdentityErrorClassifier_DoesNotRotateIdentityForGeneric400()
    {
        Assert.That(
            CognitoIdentityErrorClassifier.IsIdentityGone(
                "{\"__type\":\"TooManyRequestsException\",\"message\":\"slow down\"}"),
            Is.False);
        Assert.That(
            CognitoIdentityErrorClassifier.IsIdentityGone(
                "{\"__type\":\"com.amazonaws.cognito#ResourceNotFoundException\"}"),
            Is.True);
    }

    [Test]
    public void CognitoGuestIdentityStorage_PersistsSameIdentityAcrossProviderLifetimes()
    {
        string poolId = "ap-northeast-2:" + Guid.NewGuid().ToString("N");
        string key = CognitoGuestCredentialProvider.CreateIdentityStorageKey(poolId);
        string identityId = "ap-northeast-2:" + Guid.NewGuid().ToString("N");
        try
        {
            CognitoGuestIdentityStorage.Save(key, identityId);

            Assert.That(CognitoGuestIdentityStorage.Load(key), Is.EqualTo(identityId));
            Assert.That(
                CognitoGuestCredentialProvider.CreateIdentityStorageKey(poolId),
                Is.EqualTo(key));
        }
        finally
        {
            CognitoGuestIdentityStorage.Delete(key);
        }
    }

    [Test]
    public void SigV4Signer_IncludesBootstrapPlatformHeaderInSignedHeaders()
    {
        AwsTemporaryCredentials credentials = new(
            "ASIAEXAMPLE",
            "exampleSecret",
            "example-session-token",
            DateTimeOffset.UtcNow.AddHours(1));
        IReadOnlyDictionary<string, string> platformHeader = new Dictionary<string, string>
        {
            [ProjectSClientPlatform.HeaderName] = ProjectSClientPlatform.MacOS
        };

        AwsSignedRequestHeaders signed = AwsSigV4Signer.Sign(
            "GET",
            new Uri("https://example.execute-api.ap-northeast-2.amazonaws.com/dev/bootstrap"),
            "ap-northeast-2",
            "execute-api",
            credentials,
            Array.Empty<byte>(),
            new DateTime(2026, 9, 27, 0, 0, 0, DateTimeKind.Utc),
            platformHeader);

        Assert.That(
            signed.Authorization,
            Does.Contain("x-projects-client-platform"));
    }

    static RemotePlayerBootstrapResponse CreateBootstrap(
        string displayName,
        bool created,
        int version,
        string storageMode = null,
        string profileMigrationVersion = null)
    {
        return new RemotePlayerBootstrapResponse
        {
            created = created,
            serviceControl = new RemoteServiceControl
            {
                mode = "OPEN",
                access = RemoteServiceControl.AccessAllowed,
                message = new RemoteServiceControlMessage(),
                retryAfterSeconds = 300,
                serverNow = 1_000
            },
            state = new RemotePlayerState
            {
                playerId = "player-test",
                schemaVersion = 1,
                version = version,
                storageMode = storageMode,
                newPlayerBaselineVersion = NewPlayerBaselineV2.Version,
                profileMigrationVersion = profileMigrationVersion,
                profile = new RemotePlayerProfile
                {
                    displayName = displayName,
                    tutorialComplete = false
                }
            }
        };
    }

    static RemoteEconomySnapshotResponse CreateCompleteEconomySnapshot(RemotePlayerState state)
    {
        return new RemoteEconomySnapshotResponse
        {
            contentVersion = "bootstrap-test-content-v1",
            heroContentVersion = "bootstrap-test-hero-content-v1",
            skillContentVersion = "bootstrap-test-skill-content-v1",
            stageContentVersion = "bootstrap-test-stage-content-v1",
            boxContentVersion = "bootstrap-test-box-content-v1",
            profileState = state,
            wallet = new RemoteWalletState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.LegacyWalletMigrationVersion,
                gold = NewPlayerBaselineV2.InitialGold,
                gem = NewPlayerBaselineV2.InitialGem
            },
            resources = new RemoteResourceState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.ResourceStateMigrationVersion,
                normalKey = NewPlayerBaselineV2.InitialNormalKey,
                epicKey = NewPlayerBaselineV2.InitialEpicKey,
                dungeonKey = NewPlayerBaselineV2.InitialDungeonKey,
                energy = NewPlayerBaselineV2.InitialEnergy,
                maxEnergy = NewPlayerBaselineV2.DefaultMaxEnergy,
                energyRecoverySeconds = NewPlayerBaselineV2.EnergyRecoverySeconds,
                nextEnergyRecoveryAt = 0,
                serverNow = 900,
                createdAt = 900,
                updatedAt = 900
            },
            heroes = new RemoteHeroState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.LegacyHeroProgressMigrationVersion,
                selectedHeroId = NewPlayerBaselineV2.DefaultSelectedHeroId,
                heroes = new[]
                {
                    new RemoteHeroProgress
                    {
                        heroId = NewPlayerBaselineV2.DefaultSelectedHeroId,
                        isOwned = true,
                        level = NewPlayerBaselineV2.DefaultHeroLevel,
                        exp = 0
                    }
                }
            },
            skills = new RemoteSkillState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.LegacySkillsMigrationVersion,
                skills = new[]
                {
                    new RemoteSkillProgress
                    {
                        skillId = 0,
                        isOwned = true,
                        level = NewPlayerBaselineV2.MinimumSkillLevel,
                        exp = 0
                    }
                }
            },
            stages = new RemoteStageState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.LegacyStageProgressMigrationVersion,
                stages = Array.Empty<RemoteStageProgress>()
            },
            box = new RemoteBoxState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.BoxStateMigrationVersion,
                contentVersion = "bootstrap-test-box-content-v1",
                level = NewPlayerBaselineV2.InitialBoxLevel,
                selectedSkinId = NewPlayerBaselineV2.DefaultBoxSkinId,
                skins = new[]
                {
                    new RemoteBoxSkinProgress
                    {
                        skinId = NewPlayerBaselineV2.DefaultBoxSkinId,
                        isUnlocked = true
                    }
                }
            },
            runes = new RemoteRuneState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.LegacyRunesMigrationVersion,
                migrationStatus = "COMPLETE",
                totalCount = NewPlayerBaselineV2.InitialRuneInstanceCount
            },
            runeInstances = Array.Empty<RemoteRuneInstance>()
        };
    }

    sealed class BootstrapStore : IRemotePlayerDataStore, IRemoteEconomyDataStore, IRemotePlayerSnapshotDataStore,
        IRemotePlayerProgressionDataStore
    {
        readonly RemotePlayerBootstrapResponse bootstrap;
        readonly RemoteEconomySnapshotResponse economySnapshot;

        public int BootstrapLoadCount { get; private set; }
        public int EconomyLoadCount { get; private set; }
        public string LastSnapshotSaveRequestId { get; private set; }
        public RemotePlayerSnapshotSaveResponse NextSnapshotSaveResponse { get; set; }
        public Exception NextSnapshotSaveFailure { get; set; }
        public RemotePlayerProgressionResponse NextProgressionResponse { get; set; }

        public Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(NextProgressionResponse);

        public Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public BootstrapStore(
            RemotePlayerBootstrapResponse bootstrap,
            RemoteEconomySnapshotResponse economySnapshot)
        {
            this.bootstrap = bootstrap;
            this.economySnapshot = economySnapshot;
        }

        public Task<RemotePlayerBootstrapResponse> LoadBootstrapAsync(
            CancellationToken cancellationToken = default)
        {
            BootstrapLoadCount++;
            return Task.FromResult(bootstrap);
        }

        public Task<RemoteEconomySnapshotResponse> LoadEconomyAsync(
            CancellationToken cancellationToken = default)
        {
            EconomyLoadCount++;
            return Task.FromResult(economySnapshot);
        }

        public Task<RemotePlayerProfileResponse> LoadProfileAsync(
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<RemotePlayerMutationResponse> SaveProfileAsync(
            RemotePlayerProfile profile,
            int expectedVersion,
            string requestId = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<RemotePlayerMutationResponse> MigrateLegacyUserProfileAsync(
            RemotePlayerProfile profile,
            int expectedVersion,
            string requestId = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<RemoteEconomyCommandResponse> ExecuteEconomyCommandAsync(
            PendingRemoteEconomyCommand command,
            int clientAttempt,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(
            RemotePlayerSnapshotSaveRequest request,
            CancellationToken cancellationToken = default)
        {
            LastSnapshotSaveRequestId = request.requestId;
            if (NextSnapshotSaveFailure != null)
                return Task.FromException<RemotePlayerSnapshotSaveResponse>(NextSnapshotSaveFailure);
            return Task.FromResult(NextSnapshotSaveResponse
                ?? throw new NotSupportedException("No snapshot replay is configured."));
        }
    }
}
#endif
