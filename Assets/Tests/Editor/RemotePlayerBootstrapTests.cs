#if UNITY_INCLUDE_TESTS
using System;
using System.Text;
using NUnit.Framework;

public sealed class RemotePlayerBootstrapTests
{
    [Test]
    public void Compare_LocalCacheWithEmptyServerProfile_RequiresExplicitMigration()
    {
        LocalPlayerCacheSnapshot localCache = new(8, true, "Player");
        RemotePlayerBootstrapResponse remote = CreateBootstrap(displayName: null, created: true, version: 1);

        RemoteBootstrapCacheComparison comparison = RemoteBootstrapCacheComparator.Compare(localCache, remote);

        Assert.That(comparison.Status, Is.EqualTo(RemoteBootstrapCacheComparisonStatus.ServerProfileUninitialized));
        Assert.That(comparison.RequiresExplicitMigration, Is.True);
        Assert.That(comparison.ServerStateCreated, Is.True);
        Assert.That(comparison.LocalCacheFileCount, Is.EqualTo(8));
    }

    [Test]
    public void Compare_MatchingSharedDisplayName_DoesNotRequestMigration()
    {
        LocalPlayerCacheSnapshot localCache = new(8, true, "Internal Tester");
        RemotePlayerBootstrapResponse remote = CreateBootstrap(
            "Internal Tester",
            created: false,
            version: 4,
            profileMigrationVersion: RemoteUserProfileProjection.LegacyMigrationVersion);

        RemoteBootstrapCacheComparison comparison = RemoteBootstrapCacheComparator.Compare(localCache, remote);

        Assert.That(comparison.Status, Is.EqualTo(RemoteBootstrapCacheComparisonStatus.SharedDisplayNameMatches));
        Assert.That(comparison.RequiresExplicitMigration, Is.False);
        Assert.That(comparison.ServerStateCreated, Is.False);
        Assert.That(comparison.RemoteStateVersion, Is.EqualTo(4));
    }

    [Test]
    public void Compare_LegacyServerProfileWithoutMigrationMarker_RequiresManualReconciliation()
    {
        LocalPlayerCacheSnapshot localCache = new(8, true, "Internal Tester");
        RemotePlayerBootstrapResponse remote = CreateBootstrap(
            "Internal Tester",
            created: false,
            version: 4);

        RemoteBootstrapCacheComparison comparison = RemoteBootstrapCacheComparator.Compare(localCache, remote);

        Assert.That(
            comparison.Status,
            Is.EqualTo(RemoteBootstrapCacheComparisonStatus.ServerProfileMigrationConflict));
        Assert.That(comparison.RequiresExplicitMigration, Is.True);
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

    static RemotePlayerBootstrapResponse CreateBootstrap(
        string displayName,
        bool created,
        int version,
        string profileMigrationVersion = null)
    {
        return new RemotePlayerBootstrapResponse
        {
            created = created,
            state = new RemotePlayerState
            {
                playerId = "player-test",
                schemaVersion = 1,
                version = version,
                profileMigrationVersion = profileMigrationVersion,
                profile = new RemotePlayerProfile
                {
                    displayName = displayName,
                    tutorialComplete = false
                }
            }
        };
    }
}
#endif
