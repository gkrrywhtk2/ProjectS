#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class RemotePlayerBootstrapTests
{
    [Test]
    public void Validate_ServerOnlyBootstrapWithCompleteSnapshot_IsReady()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: "Player",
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
            displayName: NewPlayerBaselineV1.DefaultDisplayName,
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

    [Test]
    public void Validate_ExistingServerOnlyPlayer_DoesNotRetroactivelyApplyFreshBaseline()
    {
        RemotePlayerBootstrapResponse bootstrap = CreateBootstrap(
            displayName: "Player",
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
                newPlayerBaselineVersion = NewPlayerBaselineV1.Version,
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
                gold = NewPlayerBaselineV1.InitialGold,
                gem = NewPlayerBaselineV1.InitialGem
            },
            resources = new RemoteResourceState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.ResourceStateMigrationVersion,
                normalKey = NewPlayerBaselineV1.InitialNormalKey,
                epicKey = NewPlayerBaselineV1.InitialEpicKey,
                dungeonKey = NewPlayerBaselineV1.InitialDungeonKey,
                energy = NewPlayerBaselineV1.InitialEnergy,
                maxEnergy = NewPlayerBaselineV1.DefaultMaxEnergy,
                energyRecoverySeconds = NewPlayerBaselineV1.EnergyRecoverySeconds,
                nextEnergyRecoveryAt = 1_000,
                serverNow = 900,
                createdAt = 900,
                updatedAt = 900
            },
            heroes = new RemoteHeroState
            {
                version = 1,
                migrationVersion = RemoteEconomyProjection.LegacyHeroProgressMigrationVersion,
                selectedHeroId = NewPlayerBaselineV1.DefaultSelectedHeroId,
                heroes = new[]
                {
                    new RemoteHeroProgress
                    {
                        heroId = NewPlayerBaselineV1.DefaultSelectedHeroId,
                        isOwned = true,
                        level = NewPlayerBaselineV1.DefaultHeroLevel,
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
                        level = NewPlayerBaselineV1.MinimumSkillLevel,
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
                level = NewPlayerBaselineV1.InitialBoxLevel,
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
                version = 1,
                migrationVersion = RemoteEconomyProjection.LegacyRunesMigrationVersion,
                migrationStatus = "COMPLETE",
                totalCount = NewPlayerBaselineV1.InitialRuneInstanceCount
            },
            runeInstances = Array.Empty<RemoteRuneInstance>()
        };
    }

    sealed class BootstrapStore : IRemotePlayerDataStore, IRemoteEconomyDataStore
    {
        readonly RemotePlayerBootstrapResponse bootstrap;
        readonly RemoteEconomySnapshotResponse economySnapshot;

        public int BootstrapLoadCount { get; private set; }
        public int EconomyLoadCount { get; private set; }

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
    }
}
#endif
