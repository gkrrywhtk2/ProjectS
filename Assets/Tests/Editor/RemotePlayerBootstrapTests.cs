#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class RemotePlayerBootstrapTests
{
    [TestCase("dev")]
    [TestCase("live")]
    public async Task ExplicitGuestSignIn_SavesSessionBeforeBootstrapAndKeepsPlayer(string environment)
    {
        string pool = "guest-withdrawal-" + Guid.NewGuid();
        string identityKey = CognitoGuestCredentialProvider.CreateIdentityStorageKey(pool);
        var guestTokenKey = typeof(GuestLoginSession).GetMethod("GuestTokenKey", BindingFlags.Static | BindingFlags.NonPublic);
        var guestToken = typeof(GuestLoginSession).GetMethod("GuestToken", BindingFlags.Static | BindingFlags.NonPublic);
        CognitoGuestIdentityStorage.Save(identityKey, "existing-guest");
        string tokenKey = (string)guestTokenKey.Invoke(null, new object[] { pool });
        try
        {
            var bootstrap = CreateBootstrap("Player#A000", false, 1, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            var store = new BootstrapStore(bootstrap, CreateCompleteEconomySnapshot(bootstrap.state))
            {
                NextGuestSession = "new-guest-session",
                BeforeBootstrap = () => Assert.That(guestToken.Invoke(null, new object[] { pool }), Is.EqualTo("new-guest-session"))
            };
            using var service = new RemoteGuestBootstrapService(store, store);
            var open = typeof(RemoteGuestBootstrapService).GetMethod("OpenGuestSessionForEnvironmentAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            await (Task)open.Invoke(service, new object[] { environment, pool, CancellationToken.None });
            RemoteGuestBootstrapResult result = await service.HandshakeAsync();
            Assert.That(store.GuestSignInCount, Is.EqualTo(1));
            Assert.That(result.Bootstrap.state.playerId, Is.EqualTo(bootstrap.state.playerId));
            Assert.That(CognitoGuestIdentityStorage.Load(identityKey), Is.EqualTo("existing-guest"));
        }
        finally
        {
            CognitoGuestIdentityStorage.Delete(tokenKey);
            CognitoGuestIdentityStorage.Delete(identityKey);
        }
    }

    [TestCase(403, "ACCOUNT_WITHDRAWAL_PENDING")]
    [TestCase(403, "ACCOUNT_RETIRED")]
    [TestCase(401, "ACCOUNT_SESSION_EXPIRED")]
    public async Task ExplicitGuestSignIn_PropagatesWithdrawalErrorWithoutChangingIdentity(int status, string code)
    {
        string pool = "guest-withdrawal-error-" + Guid.NewGuid();
        string identityKey = CognitoGuestCredentialProvider.CreateIdentityStorageKey(pool);
        CognitoGuestIdentityStorage.Save(identityKey, "existing-guest");
        try
        {
            var store = new BootstrapStore(null, null) { GuestSignInFailure = new RemotePlayerApiException(status, code, "") };
            using var service = new RemoteGuestBootstrapService(store, store);
            var open = typeof(RemoteGuestBootstrapService).GetMethod("OpenGuestSessionForEnvironmentAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            var error = Assert.ThrowsAsync<RemotePlayerApiException>(async () =>
                await (Task)open.Invoke(service, new object[] { "live", pool, CancellationToken.None }));
            Assert.That(error.ErrorCode, Is.EqualTo(code));
            Assert.That(CognitoGuestIdentityStorage.Load(identityKey), Is.EqualTo("existing-guest"));
            Assert.That(store.BootstrapLoadCount, Is.Zero);
        }
        finally { CognitoGuestIdentityStorage.Delete(identityKey); }
    }

    [Test]
    public async Task ExplicitGuestSignIn_DoesNotRunInUnknownEnvironment()
    {
        var store = new BootstrapStore(null, null);
        using var service = new RemoteGuestBootstrapService(store, store);
        var open = typeof(RemoteGuestBootstrapService).GetMethod("OpenGuestSessionForEnvironmentAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        await (Task)open.Invoke(service, new object[] { "unknown", "unused", CancellationToken.None });
        Assert.That(store.GuestSignInCount, Is.Zero);
    }

    [Test]
    public async Task ExplicitGuestSignIn_AllowsRollingDeployWithoutWithdrawalRoute()
    {
        var store = new BootstrapStore(null, null) { GuestSignInFailure = new RemotePlayerApiException(404, "route_not_found", "") };
        using var service = new RemoteGuestBootstrapService(store, store);
        var open = typeof(RemoteGuestBootstrapService).GetMethod("OpenGuestSessionForEnvironmentAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        await (Task)open.Invoke(service, new object[] { "live", "unused", CancellationToken.None });
        Assert.That(store.GuestSignInCount, Is.EqualTo(1));
    }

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
    public void Handshake_RecoversCommittedPlayPurchaseBeforeReturningWallet()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-play-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2,
                RemotePlayerState.ServerOnlyStorageMode, RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayIapTest = true };
            var before = CreateCompleteEconomySnapshot(bootstrap.state);
            before.snapshotVersion = 3;
            var after = CreateCompleteEconomySnapshot(bootstrap.state);
            after.snapshotVersion = 4;
            after.wallet.version++;
            after.wallet.gem += 120;
            var purchaseOutbox = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
            var entry = purchaseOutbox.GetOrCreate(bootstrap.state.playerId, "test-token");
            purchaseOutbox.Prepare(entry, before);
            var store = new BootstrapStore(bootstrap, after)
            {
                NextGoogleStatusResponse = new RemoteGooglePlayIapStatusResponse { granted = true, snapshot = after }
            };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), purchaseOutbox);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(store.OperationOrder, Is.Empty);
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(before.wallet.gem + 120));
            Assert.That(store.LastGooglePurchaseRequest, Is.Null);
            Assert.That(purchaseOutbox.Find(bootstrap.state.playerId, "test-token").granted, Is.True);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase("projects.gems.pouch", 330)]
    [TestCase("projects.gems.basket", 720)]
    [TestCase("projects.gems.chest", 1560)]
    [TestCase("projects.gems.vault", 4200)]
    public void Handshake_RecoversTheCorrectProductEvenAfterCheckoutIsDisabled(string productId, int gems)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-play-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayIapTest = true, googlePlayIapTestAllProducts = false };
            var before = CreateCompleteEconomySnapshot(bootstrap.state); before.snapshotVersion = 3;
            var after = CreateCompleteEconomySnapshot(bootstrap.state); after.snapshotVersion = 4;
            after.wallet.version++; after.wallet.gem += gems;
            var outbox = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
            outbox.Prepare(outbox.GetOrCreate(bootstrap.state.playerId, "multi-token", productId), before);
            var wrong = new BootstrapStore(bootstrap, after)
            { NextGoogleStatusResponse = new RemoteGooglePlayIapStatusResponse { granted = true,
                productId = "projects.gems.handful", gems = 120, snapshot = after } };
            using (var rejected = new RemoteGuestBootstrapService(wrong, wrong,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), outbox))
                Assert.Throws<InvalidOperationException>(() => rejected.HandshakeAsync().GetAwaiter().GetResult());
            Assert.That(outbox.Find(bootstrap.state.playerId, "multi-token").granted, Is.False);
            var store = new BootstrapStore(bootstrap, after)
            { NextGoogleStatusResponse = new RemoteGooglePlayIapStatusResponse { granted = true,
                productId = productId, gems = gems, snapshot = after } };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), outbox);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(before.wallet.gem + gems));
            Assert.That(outbox.Find(bootstrap.state.playerId, "multi-token").granted, Is.True);
            Assert.That(store.LastGooglePurchaseRequest, Is.Null);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void Handshake_RebasesUnpaidPlayPurchaseOntoNewerRefundSnapshot()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-play-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayIapTest = true };
            var old = CreateCompleteEconomySnapshot(bootstrap.state); old.snapshotVersion = 3; old.wallet.gem = 40;
            var latest = CreateCompleteEconomySnapshot(bootstrap.state); latest.snapshotVersion = 4;
            latest.wallet.version = old.wallet.version + 1; latest.wallet.gem = -80;
            var granted = CreateCompleteEconomySnapshot(bootstrap.state); granted.snapshotVersion = 5;
            granted.wallet.version = latest.wallet.version + 1; granted.wallet.gem = 40;
            var outbox = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
            outbox.Prepare(outbox.GetOrCreate(bootstrap.state.playerId, "test-token"), old);
            var store = new BootstrapStore(bootstrap, latest)
            { NextGooglePurchaseResponse = new RemoteGooglePlayIapClaimResponse { snapshot = granted } };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), outbox);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(store.LastGooglePurchaseRequest.expectedSnapshotVersion, Is.EqualTo(4));
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(40));
            Assert.That(outbox.Find(bootstrap.state.playerId, "test-token").granted, Is.True);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void Handshake_RepreparedPlayPurchaseSurvivesLostResponseAndRestart()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-play-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayIapTest = true };
            var old = CreateCompleteEconomySnapshot(bootstrap.state); old.snapshotVersion = 3; old.wallet.gem = 40;
            var latest = CreateCompleteEconomySnapshot(bootstrap.state); latest.snapshotVersion = 4;
            latest.wallet.version = old.wallet.version + 1; latest.wallet.gem = -80;
            var granted = CreateCompleteEconomySnapshot(bootstrap.state); granted.snapshotVersion = 5;
            granted.wallet.version = latest.wallet.version + 1; granted.wallet.gem = 40;
            var outbox = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
            outbox.Prepare(outbox.GetOrCreate(bootstrap.state.playerId, "test-token"), old);
            var store = new BootstrapStore(bootstrap, latest) { NextGooglePurchaseFailure = new IOException("lost response") };
            using (var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), outbox))
                Assert.Throws<IOException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
            Assert.That(outbox.Find(bootstrap.state.playerId, "test-token").expectedSnapshotVersion, Is.EqualTo(4));
            var replayStore = new BootstrapStore(bootstrap, granted)
            { NextGoogleStatusResponse = new RemoteGooglePlayIapStatusResponse { granted = true, snapshot = granted } };
            using var recovery = new RemoteGuestBootstrapService(replayStore, replayStore,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), outbox);
            var result = recovery.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(40));
            Assert.That(replayStore.LastGooglePurchaseRequest, Is.Null);
            Assert.That(outbox.Find(bootstrap.state.playerId, "test-token").granted, Is.True);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void Handshake_RecoversGrantedThenRefundedPlayPurchaseWithoutNewGrant()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-play-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayIapTest = true };
            var old = CreateCompleteEconomySnapshot(bootstrap.state); old.snapshotVersion = 3; old.wallet.gem = 40;
            var refunded = CreateCompleteEconomySnapshot(bootstrap.state); refunded.snapshotVersion = 5;
            refunded.wallet.version = old.wallet.version + 2; refunded.wallet.gem = 40;
            var outbox = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
            outbox.Prepare(outbox.GetOrCreate(bootstrap.state.playerId, "test-token"), old);
            var store = new BootstrapStore(bootstrap, refunded)
            { NextGoogleStatusResponse = new RemoteGooglePlayIapStatusResponse { granted = true, revoked = true, snapshot = refunded } };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), outbox);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(40));
            Assert.That(store.LastGooglePurchaseRequest, Is.Null);
            Assert.That(outbox.Find(bootstrap.state.playerId, "test-token").granted, Is.True);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase("PURCHASE_FINAL_CANCELLED", true)]
    [TestCase("PAYMENT_PENDING", false)]
    public void Handshake_RemovesOnlyDefinitivelyCancelledPlayPurchase(string code, bool removed)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-play-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayIapTest = true };
            var baseline = CreateCompleteEconomySnapshot(bootstrap.state); baseline.snapshotVersion = 3;
            var outbox = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
            outbox.Prepare(outbox.GetOrCreate(bootstrap.state.playerId, "test-token"), baseline);
            var store = new BootstrapStore(bootstrap, baseline) { NextGooglePurchaseFailure = new RemotePlayerApiException(409, code, "") };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), outbox);
            if (removed) Assert.That(service.HandshakeAsync().GetAwaiter().GetResult().EconomySnapshot.wallet.gem, Is.EqualTo(baseline.wallet.gem));
            else Assert.Throws<RemotePlayerApiException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
            Assert.That(outbox.LoadAll(bootstrap.state.playerId).Count, Is.EqualTo(removed ? 0 : 1));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void Handshake_DoesNotReplaySnapshotAfterAnUnsettledPreparedPlayPurchase()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-play-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2,
                RemotePlayerState.ServerOnlyStorageMode, RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayIapTest = true };
            var snapshot = CreateCompleteEconomySnapshot(bootstrap.state);
            snapshot.snapshotVersion = 3;
            var purchaseOutbox = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
            purchaseOutbox.Prepare(purchaseOutbox.GetOrCreate(bootstrap.state.playerId, "test-token"), snapshot);
            var snapshotOutbox = new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot"));
            snapshotOutbox.Enqueue(bootstrap.state.playerId, new RemotePlayerSnapshotSaveRequest {
                requestId = "pending-save", trigger = RemotePlayerSnapshotSaveTrigger.ItemPurchased.ToString(),
                expectedSnapshotVersion = 3, snapshot = snapshot });
            var store = new BootstrapStore(bootstrap, snapshot);
            using var service = new RemoteGuestBootstrapService(store, store, snapshotOutbox, purchaseOutbox);
            Assert.Throws<InvalidOperationException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
            Assert.That(store.LastSnapshotSaveRequestId, Is.Null);
            Assert.That(store.LastGooglePurchaseRequest, Is.Null);
            Assert.That(snapshotOutbox.LoadAll(bootstrap.state.playerId), Has.Count.EqualTo(1));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase(1, false, false)]
    [TestCase(2, false, false)]
    [TestCase(3, false, false)]
    [TestCase(3, true, false)]
    [TestCase(3, true, true)]
    public void Handshake_ReplaysPendingTestHeroBeforeGameplay(int schema, bool supportsPriceCheck, bool serverAdvanced)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-hero-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true,
                googlePlayTestHeroPurchase = true, googlePlayTestHeroPriceCheck = supportsPriceCheck };
            // Legacy journals must use their historical charges even when the current asset price has changed.
            string heroId = schema == 2 ? "hero_hook" : "hero_cozic";
            int cost = schema == 1 ? 1000 : schema == 2 ? 1500 : 713;
            var before = CreateCompleteEconomySnapshot(bootstrap.state);
            before.snapshotVersion = 3; before.wallet.gem = cost + 500; before.wallet.gold = 15;
            var after = CreateCompleteEconomySnapshot(bootstrap.state);
            after.snapshotVersion = serverAdvanced ? 5 : 4;
            after.wallet.version = 2; after.wallet.gem = serverAdvanced ? 380 : 500; after.wallet.gold = 15;
            after.heroes.version = 2;
            after.heroes.heroes = new[] { new RemoteHeroProgress { heroId = heroId, isOwned = true } };
            var heroOutbox = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "heroes"));
            var request = new RemoteHeroTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"), heroId = heroId, expectedGemCost = cost,
                contentVersion = "test-v1", expectedSnapshotVersion = 3, expectedWalletVersion = 1, expectedHeroVersion = 1 };
            var entry = heroOutbox.Save(bootstrap.state.playerId, request, before.wallet);
            if (schema < 3)
            {
                entry.schemaVersion = schema;
                entry.request.expectedGemCost = 0;
                entry.catalogVersion = schema == 2 ? 1 : 0;
                entry.expectedCost = schema == 2 ? cost : 0;
                string file = Directory.GetFiles(directory, "pending.json", SearchOption.AllDirectories)[0];
                File.WriteAllText(file, JsonUtility.ToJson(entry));
            }
            var store = new BootstrapStore(bootstrap, after)
            {
                NextHeroPurchaseResponse = new RemoteHeroTestPurchaseResponse { requestId = request.requestId,
                    heroId = schema == 1 ? null : heroId, command = "PurchaseHeroTest", replayed = true,
                    committedSnapshotVersion = 4, gemCost = cost, snapshot = after }
            };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), null, heroOutbox);
            if (schema == 3 && !supportsPriceCheck)
            {
                Assert.Throws<InvalidOperationException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
                Assert.That(store.LastHeroPurchaseRequest, Is.Null);
                Assert.That(heroOutbox.Load(bootstrap.state.playerId).request.expectedGemCost, Is.EqualTo(cost));
                return;
            }
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(store.LastHeroPurchaseRequest.requestId, Is.EqualTo(request.requestId));
            Assert.That(store.LastHeroPurchaseRequest.expectedGemCost, Is.EqualTo(schema == 3 ? cost : 0));
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(serverAdvanced ? 380 : 500));
            Assert.That(heroOutbox.Load(bootstrap.state.playerId), Is.Null);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase(false)] [TestCase(true)]
    public void Handshake_ReplaysPendingTestEnergyBeforeGameplay(bool serverAdvanced)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-energy-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true, googlePlayTestEnergyPurchase = true };
            var before = CreateCompleteEconomySnapshot(bootstrap.state);
            before.snapshotVersion = 3; before.wallet.gem = 120; before.wallet.gold = 15;
            before.resources.energy = 25; before.resources.energyPurchaseDayKey = "2026-11-16"; before.resources.energyPurchasesToday = 0;
            var after = CreateCompleteEconomySnapshot(bootstrap.state);
            after.snapshotVersion = serverAdvanced ? 5 : 4;
            after.wallet.version = serverAdvanced ? 3 : 2; after.wallet.gem = serverAdvanced ? -100 : 20; after.wallet.gold = 15;
            after.resources.version = 2; after.resources.energy = 45;
            after.resources.energyPurchaseDayKey = "2026-11-16"; after.resources.energyPurchasesToday = 1;
            var energyOutbox = new RemoteEnergyTestPurchaseOutbox(Path.Combine(directory, "energy"));
            var request = new RemoteEnergyTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
                expectedSnapshotVersion = 3, expectedWalletVersion = 1, expectedResourceVersion = 1 };
            energyOutbox.Save(bootstrap.state.playerId, request, before.wallet, before.resources);
            var store = new BootstrapStore(bootstrap, after)
            {
                NextEnergyPurchaseResponse = new RemoteEnergyTestPurchaseResponse { requestId = request.requestId,
                    command = "PurchaseEnergyTest", replayed = true, committedSnapshotVersion = 4, gemCost = 100,
                    energyGranted = 20, energyPurchaseDayKey = "2026-11-16", energyPurchasesToday = 1, snapshot = after }
            };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), null, null, energyOutbox);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(store.LastEnergyPurchaseRequest.requestId, Is.EqualTo(request.requestId));
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(serverAdvanced ? -100 : 20));
            Assert.That(result.EconomySnapshot.resources.energy, Is.EqualTo(45));
            Assert.That(energyOutbox.Load(bootstrap.state.playerId), Is.Null);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase("INSUFFICIENT_CURRENCY", false)] [TestCase("STATE_REVISION_CONFLICT", false)]
    [TestCase("TEST_ENERGY_FINAL_INSUFFICIENT_CURRENCY", true)] [TestCase("TEST_ENERGY_FINAL_DAILY_LIMIT", true)]
    [TestCase("TEST_ENERGY_FINAL_STORAGE_LIMIT", true)]
    public void Handshake_OnlyClearsAtomicFinalEnergyRejection(string reason, bool final)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-energy-reject-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true, googlePlayTestEnergyPurchase = true };
            var snapshot = CreateCompleteEconomySnapshot(bootstrap.state);
            snapshot.snapshotVersion = 3; snapshot.wallet.gem = 120;
            snapshot.resources.energyPurchaseDayKey = "2026-11-16";
            var energyOutbox = new RemoteEnergyTestPurchaseOutbox(Path.Combine(directory, "energy"));
            var request = new RemoteEnergyTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
                expectedSnapshotVersion = 3, expectedWalletVersion = 1, expectedResourceVersion = 1 };
            energyOutbox.Save(bootstrap.state.playerId, request, snapshot.wallet, snapshot.resources);
            var store = new BootstrapStore(bootstrap, snapshot) { NextEnergyPurchaseFailure = new RemotePlayerApiException(409, reason, "") };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), null, null, energyOutbox);
            if (final) Assert.Throws<InvalidOperationException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
            else Assert.Throws<RemotePlayerApiException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
            Assert.That(energyOutbox.Load(bootstrap.state.playerId) == null, Is.EqualTo(final));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase(false, true, false)] [TestCase(true, true, false)]
    [TestCase(false, false, false)] [TestCase(true, false, false)]
    [TestCase(false, true, true)] [TestCase(true, true, true)]
    public void Handshake_ReplaysProgressOnlyAfterDefinitivePurchaseConflict(bool hero, bool final, bool saveFails)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-command-save-recovery-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true,
                googlePlayTestHeroPurchase = true, googlePlayTestHeroPriceCheck = true, googlePlayTestEnergyPurchase = true };
            var before = CreateCompleteEconomySnapshot(bootstrap.state);
            before.snapshotVersion = 3; before.wallet.gem = 1500;
            before.resources.energyPurchaseDayKey = "2026-11-16";
            var after = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(before));
            after.snapshotVersion = 4; after.resources.energy = 20;
            var snapshots = new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshots"));
            var heroOutbox = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "heroes"));
            var energyOutbox = new RemoteEnergyTestPurchaseOutbox(Path.Combine(directory, "energy"));
            string saveId = Guid.NewGuid().ToString("N");
            snapshots.Enqueue(bootstrap.state.playerId, new RemotePlayerSnapshotSaveRequest
            {
                requestId = saveId, expectedSnapshotVersion = 3, snapshot = before,
                trigger = RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured.ToString(), allowRefundRebase = true
            });
            var store = new BootstrapStore(bootstrap, before);
            if (hero)
            {
                heroOutbox.Save(bootstrap.state.playerId, new RemoteHeroTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
                    heroId = "hero_cozic", expectedGemCost = 1000, contentVersion = "test-v1", expectedSnapshotVersion = 3,
                    expectedWalletVersion = before.wallet.version, expectedHeroVersion = before.heroes.version }, before.wallet);
                store.NextHeroPurchaseFailure = new RemotePlayerApiException(409, final ? "TEST_HERO_FINAL_STATE_REVISION_CONFLICT" : "STATE_REVISION_CONFLICT", "");
            }
            else
            {
                energyOutbox.Save(bootstrap.state.playerId, new RemoteEnergyTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
                    expectedSnapshotVersion = 3, expectedWalletVersion = before.wallet.version, expectedResourceVersion = before.resources.version }, before.wallet, before.resources);
                store.NextEnergyPurchaseFailure = new RemotePlayerApiException(409, final ? "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT" : "STATE_REVISION_CONFLICT", "");
            }
            store.NextSnapshotSaveResponse = new RemotePlayerSnapshotSaveResponse { requestId = saveId, snapshotVersion = 4, snapshot = after };
            if (saveFails) store.NextSnapshotSaveFailure = new IOException("Lost save response");
            using var service = new RemoteGuestBootstrapService(store, store, snapshots, null, heroOutbox, energyOutbox);
            if (final && saveFails)
            {
                Assert.Throws<IOException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
                Assert.That(snapshots.LoadAll(bootstrap.state.playerId).Count, Is.EqualTo(1));
                Assert.That(heroOutbox.Load(bootstrap.state.playerId), Is.Null);
                Assert.That(energyOutbox.Load(bootstrap.state.playerId), Is.Null);
                Assert.That(store.LastSnapshotSaveRequestId, Is.EqualTo(saveId));
            }
            else if (final)
            {
                var result = service.HandshakeAsync().GetAwaiter().GetResult();
                Assert.That(result.EconomySnapshot.resources.energy, Is.EqualTo(20));
                Assert.That(snapshots.LoadAll(bootstrap.state.playerId), Is.Empty);
                Assert.That(heroOutbox.Load(bootstrap.state.playerId), Is.Null);
                Assert.That(energyOutbox.Load(bootstrap.state.playerId), Is.Null);
            }
            else
            {
                Assert.Throws<RemotePlayerApiException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
                Assert.That(snapshots.LoadAll(bootstrap.state.playerId).Count, Is.EqualTo(1));
                Assert.That(hero ? heroOutbox.Load(bootstrap.state.playerId) != null : energyOutbox.Load(bootstrap.state.playerId) != null, Is.True);
                Assert.That(store.LastSnapshotSaveRequestId, Is.Null);
            }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase(false)] [TestCase(true)]
    public void Handshake_RefreshesSnapshotAfterFinalPurchaseRevisionConflict(bool hero)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-command-refresh-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true,
                googlePlayTestHeroPurchase = true, googlePlayTestHeroPriceCheck = true, googlePlayTestEnergyPurchase = true };
            var before = CreateCompleteEconomySnapshot(bootstrap.state);
            before.snapshotVersion = 3; before.wallet.gem = 1500; before.resources.energyPurchaseDayKey = "2026-11-16";
            var fresh = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(before));
            fresh.snapshotVersion = 4; fresh.wallet.gem = 1380;
            bootstrap.economySnapshot = before;
            var heroOutbox = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "heroes"));
            var energyOutbox = new RemoteEnergyTestPurchaseOutbox(Path.Combine(directory, "energy"));
            var store = new BootstrapStore(bootstrap, fresh);
            if (hero)
            {
                heroOutbox.Save(bootstrap.state.playerId, new RemoteHeroTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
                    heroId = "hero_cozic", expectedGemCost = 1000, contentVersion = "test-v1", expectedSnapshotVersion = 3,
                    expectedWalletVersion = before.wallet.version, expectedHeroVersion = before.heroes.version }, before.wallet);
                store.NextHeroPurchaseFailure = new RemotePlayerApiException(409, "TEST_HERO_FINAL_STATE_REVISION_CONFLICT", "");
            }
            else
            {
                energyOutbox.Save(bootstrap.state.playerId, new RemoteEnergyTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
                    expectedSnapshotVersion = 3, expectedWalletVersion = before.wallet.version, expectedResourceVersion = before.resources.version }, before.wallet, before.resources);
                store.NextEnergyPurchaseFailure = new RemotePlayerApiException(409, "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT", "");
            }
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshots")), null, heroOutbox, energyOutbox);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(1380));
            Assert.That(store.EconomyLoadCount, Is.EqualTo(1));
            Assert.That(heroOutbox.Load(bootstrap.state.playerId), Is.Null);
            Assert.That(energyOutbox.Load(bootstrap.state.playerId), Is.Null);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void Handshake_RetainsConflictingTestPurchaseJournals()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-test-conflict-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true,
                googlePlayTestEnergyPurchase = true, googlePlayTestHeroPurchase = true, googlePlayTestHeroPriceCheck = true };
            var snapshot = CreateCompleteEconomySnapshot(bootstrap.state);
            snapshot.snapshotVersion = 3; snapshot.wallet.gem = 1500;
            snapshot.resources.energyPurchaseDayKey = "2026-11-16";
            var energyOutbox = new RemoteEnergyTestPurchaseOutbox(Path.Combine(directory, "energy"));
            energyOutbox.Save(bootstrap.state.playerId, new RemoteEnergyTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
                expectedSnapshotVersion = 3, expectedWalletVersion = 1, expectedResourceVersion = 1 }, snapshot.wallet, snapshot.resources);
            var heroOutbox = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "hero"));
            heroOutbox.Save(bootstrap.state.playerId, new RemoteHeroTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
                heroId = "hero_cozic", expectedGemCost = 1000, contentVersion = "test-v1", expectedSnapshotVersion = 3,
                expectedWalletVersion = 1, expectedHeroVersion = 1 }, snapshot.wallet);
            var store = new BootstrapStore(bootstrap, snapshot);
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), null, heroOutbox, energyOutbox);
            Assert.Throws<InvalidOperationException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
            Assert.That(heroOutbox.Load(bootstrap.state.playerId), Is.Not.Null);
            Assert.That(energyOutbox.Load(bootstrap.state.playerId), Is.Not.Null);
            Assert.That(store.LastHeroPurchaseRequest, Is.Null);
            Assert.That(store.LastEnergyPurchaseRequest, Is.Null);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase("INSUFFICIENT_CURRENCY")] [TestCase("ALREADY_OWNED")] [TestCase("TEST_HERO_PRICE_MISMATCH")]
    public void Handshake_RetainsRejectedTestHeroWithoutAtomicDecision(string reason)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-hero-reject-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true, googlePlayTestHeroPurchase = true, googlePlayTestHeroPriceCheck = true };
            var snapshot = CreateCompleteEconomySnapshot(bootstrap.state);
            snapshot.snapshotVersion = 3; snapshot.wallet.gem = 1500;
            var heroOutbox = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "heroes"));
            var request = new RemoteHeroTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"), heroId = "hero_cozic", expectedGemCost = 1000,
                contentVersion = "test-v1", expectedSnapshotVersion = 3, expectedWalletVersion = 1, expectedHeroVersion = 1 };
            heroOutbox.Save(bootstrap.state.playerId, request, snapshot.wallet);
            var store = new BootstrapStore(bootstrap, snapshot)
                { NextHeroPurchaseFailure = new RemotePlayerApiException(409, reason, "") };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), null, heroOutbox);
            Assert.Throws<RemotePlayerApiException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
            Assert.That(heroOutbox.Load(bootstrap.state.playerId), Is.Not.Null);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase("TEST_HERO_FINAL_INSUFFICIENT_CURRENCY")] [TestCase("TEST_HERO_FINAL_ALREADY_OWNED")]
    [TestCase("TEST_HERO_FINAL_PRICE_MISMATCH")]
    public void Handshake_RemovesAtomicFinalRejectionAndRequiresFreshEntry(string reason)
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-hero-final-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true, googlePlayTestHeroPurchase = true, googlePlayTestHeroPriceCheck = true };
            var snapshot = CreateCompleteEconomySnapshot(bootstrap.state);
            snapshot.snapshotVersion = 3; snapshot.wallet.gem = 1500;
            var heroOutbox = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "heroes"));
            var request = new RemoteHeroTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"), heroId = "hero_cozic", expectedGemCost = 1000,
                contentVersion = "test-v1", expectedSnapshotVersion = 3, expectedWalletVersion = 1, expectedHeroVersion = 1 };
            heroOutbox.Save(bootstrap.state.playerId, request, snapshot.wallet);
            var store = new BootstrapStore(bootstrap, snapshot)
                { NextHeroPurchaseFailure = new RemotePlayerApiException(409, reason, "") };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), null, heroOutbox);
            Assert.Throws<InvalidOperationException>(() => service.HandshakeAsync().GetAwaiter().GetResult());
            Assert.That(heroOutbox.Load(bootstrap.state.playerId), Is.Null);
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

    [Test]
    public void HandshakeRecoversCommittedApplePurchaseBeforeProjectingTheWallet()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-apple-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { appleIapSandbox = true };
            var before = CreateCompleteEconomySnapshot(bootstrap.state); before.snapshotVersion = 3;
            var after = CreateCompleteEconomySnapshot(bootstrap.state); after.snapshotVersion = 4;
            after.wallet.version++; after.wallet.gem += 330;
            var purchases = new RemoteAppleIapOutbox(Path.Combine(directory, "purchases"));
            var entry = purchases.GetOrCreate(bootstrap.state.playerId, "signed.transaction", "projects.gems.pouch");
            purchases.Prepare(entry, before);
            var store = new BootstrapStore(bootstrap, after) { NextAppleStatusResponse = new RemoteAppleIapStatusResponse
                { granted = true, productId = "projects.gems.pouch", gems = 330, snapshot = after } };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), appleIapOutbox: purchases);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(before.wallet.gem + 330));
            Assert.That(store.LastApplePurchaseRequest, Is.Null);
            Assert.That(purchases.Find(bootstrap.state.playerId, "signed.transaction").granted, Is.True);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public void HandshakeClaimsUnpreparedApplePurchaseUsingTheCurrentServerSnapshot()
    {
        string directory = Path.Combine(Path.GetTempPath(), "project-s-apple-bootstrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bootstrap = CreateBootstrap("Player", false, 2, RemotePlayerState.ServerOnlyStorageMode,
                RemoteUserProfileProjection.LegacyMigrationVersion);
            bootstrap.state.playerId = "12345678-1234-4234-8234-123456789abc";
            bootstrap.capabilities = new RemotePlayerCapabilities { appleIapSandbox = true };
            var before = CreateCompleteEconomySnapshot(bootstrap.state); before.snapshotVersion = 3;
            var after = CreateCompleteEconomySnapshot(bootstrap.state); after.snapshotVersion = 4;
            after.wallet.version++; after.wallet.gem += 330;
            var purchases = new RemoteAppleIapOutbox(Path.Combine(directory, "purchases"));
            purchases.GetOrCreate(bootstrap.state.playerId, "signed.transaction", "projects.gems.pouch");
            var store = new BootstrapStore(bootstrap, before)
            {
                NextAppleStatusResponse = new RemoteAppleIapStatusResponse { productId = "projects.gems.pouch", gems = 330 },
                NextApplePurchaseResponse = new RemoteAppleIapClaimResponse { productId = "projects.gems.pouch", gems = 330, snapshot = after }
            };
            using var service = new RemoteGuestBootstrapService(store, store,
                new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot")), appleIapOutbox: purchases);
            var result = service.HandshakeAsync().GetAwaiter().GetResult();
            Assert.That(store.LastApplePurchaseRequest.expectedSnapshotVersion, Is.EqualTo(3));
            Assert.That(result.EconomySnapshot.wallet.gem, Is.EqualTo(before.wallet.gem + 330));
            Assert.That(purchases.Find(bootstrap.state.playerId, "signed.transaction").granted, Is.True);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    sealed class BootstrapStore : IRemotePlayerDataStore, IRemoteGuestSignInDataStore, IRemoteEconomyDataStore, IRemotePlayerSnapshotDataStore,
        IRemotePlayerProgressionDataStore, IRemoteGooglePlayIapDataStore, IRemoteAppleIapDataStore,
        IRemoteHeroTestPurchaseDataStore, IRemoteEnergyTestPurchaseDataStore
    {
        readonly RemotePlayerBootstrapResponse bootstrap;
        readonly RemoteEconomySnapshotResponse economySnapshot;

        public int BootstrapLoadCount { get; private set; }
        public int GuestSignInCount { get; private set; }
        public string NextGuestSession { get; set; }
        public Exception GuestSignInFailure { get; set; }
        public Action BeforeBootstrap { get; set; }
        public Task<string> SignInGuestAsync(CancellationToken cancellationToken = default)
        {
            GuestSignInCount++;
            return GuestSignInFailure == null ? Task.FromResult(NextGuestSession) : Task.FromException<string>(GuestSignInFailure);
        }
        public int EconomyLoadCount { get; private set; }
        public string LastSnapshotSaveRequestId { get; private set; }
        public RemotePlayerSnapshotSaveResponse NextSnapshotSaveResponse { get; set; }
        public Exception NextSnapshotSaveFailure { get; set; }
        public RemotePlayerProgressionResponse NextProgressionResponse { get; set; }
        public RemoteGooglePlayIapClaimRequest LastGooglePurchaseRequest { get; private set; }
        public RemoteGooglePlayIapClaimResponse NextGooglePurchaseResponse { get; set; }
        public RemoteGooglePlayIapStatusResponse NextGoogleStatusResponse { get; set; }
        public Exception NextGooglePurchaseFailure { get; set; }
        public RemoteAppleIapClaimRequest LastApplePurchaseRequest { get; private set; }
        public RemoteAppleIapClaimResponse NextApplePurchaseResponse { get; set; }
        public RemoteAppleIapStatusResponse NextAppleStatusResponse { get; set; }
        public Func<RemoteGooglePlayIapClaimRequest, Task<RemoteGooglePlayIapClaimResponse>> GooglePurchaseHandler { get; set; }
        public Func<int, RemoteEconomySnapshotResponse> EconomyLoader { get; set; }
        public RemoteHeroTestPurchaseRequest LastHeroPurchaseRequest { get; private set; }
        public RemoteHeroTestPurchaseResponse NextHeroPurchaseResponse { get; set; }
        public Exception NextHeroPurchaseFailure { get; set; }
        public RemoteEnergyTestPurchaseRequest LastEnergyPurchaseRequest { get; private set; }
        public RemoteEnergyTestPurchaseResponse NextEnergyPurchaseResponse { get; set; }
        public Exception NextEnergyPurchaseFailure { get; set; }
        public List<string> OperationOrder { get; } = new();

        public Task<RemoteHeroTestPurchaseResponse> PurchaseTestHeroAsync(
            RemoteHeroTestPurchaseRequest request, CancellationToken cancellationToken = default)
        {
            LastHeroPurchaseRequest = request;
            if (NextHeroPurchaseFailure != null) return Task.FromException<RemoteHeroTestPurchaseResponse>(NextHeroPurchaseFailure);
            return Task.FromResult(NextHeroPurchaseResponse ?? throw new NotSupportedException());
        }

        public Task<RemoteEnergyTestPurchaseResponse> PurchaseTestEnergyAsync(
            RemoteEnergyTestPurchaseRequest request, CancellationToken cancellationToken = default)
        {
            LastEnergyPurchaseRequest = request;
            if (NextEnergyPurchaseFailure != null) return Task.FromException<RemoteEnergyTestPurchaseResponse>(NextEnergyPurchaseFailure);
            return Task.FromResult(NextEnergyPurchaseResponse ?? throw new NotSupportedException());
        }

        public Task<RemoteGooglePlayIapStatusResponse> GetGooglePlayIapStatusAsync(
            RemoteGooglePlayIapStatusRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(NextGoogleStatusResponse ?? new RemoteGooglePlayIapStatusResponse { granted = false });

        public Task<RemoteAppleIapStatusResponse> GetAppleIapStatusAsync(
            RemoteAppleIapStatusRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(NextAppleStatusResponse ?? throw new NotSupportedException());

        public Task<RemoteAppleIapClaimResponse> ClaimAppleIapAsync(
            RemoteAppleIapClaimRequest request, CancellationToken cancellationToken = default)
        {
            LastApplePurchaseRequest = request;
            return Task.FromResult(NextApplePurchaseResponse ?? throw new NotSupportedException());
        }

        public Task<RemoteGooglePlayIapClaimResponse> ClaimGooglePlayIapAsync(
            RemoteGooglePlayIapClaimRequest request, CancellationToken cancellationToken = default)
        {
            OperationOrder.Add("purchase");
            LastGooglePurchaseRequest = request;
            if (GooglePurchaseHandler != null) return GooglePurchaseHandler(request);
            if (NextGooglePurchaseFailure != null) return Task.FromException<RemoteGooglePlayIapClaimResponse>(NextGooglePurchaseFailure);
            return Task.FromResult(NextGooglePurchaseResponse ?? throw new NotSupportedException());
        }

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
            BeforeBootstrap?.Invoke();
            return Task.FromResult(bootstrap);
        }

        public Task<RemoteEconomySnapshotResponse> LoadEconomyAsync(
            CancellationToken cancellationToken = default)
        {
            EconomyLoadCount++;
            return Task.FromResult(EconomyLoader?.Invoke(EconomyLoadCount) ?? economySnapshot);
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
            OperationOrder.Add("snapshot");
            LastSnapshotSaveRequestId = request.requestId;
            if (NextSnapshotSaveFailure != null)
                return Task.FromException<RemotePlayerSnapshotSaveResponse>(NextSnapshotSaveFailure);
            return Task.FromResult(NextSnapshotSaveResponse
                ?? throw new NotSupportedException("No snapshot replay is configured."));
        }
    }
}
#endif
