#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

public sealed class BossRankingCacheTests
{
    const string Owner = "dev.player-one";

    [Test]
    public void StartupHandoffPreservesReceiptTimeAndExpiresEvenAfterRepeatedOpens()
    {
        BossRankingCache cache = new();
        BossRankingResponse ranking = Ranking();
        Assert.That(cache.Store(Owner, ranking, 100), Is.True);

        Assert.That(cache.TryGet(Owner, 125, out BossRankingResponse loaded, out double receivedAt), Is.True);
        Assert.That(loaded, Is.SameAs(ranking));
        Assert.That(receivedAt, Is.EqualTo(100));
        Assert.That(loaded.serverNow + 125 - receivedAt, Is.EqualTo(1025));
        Assert.That(cache.TryGet(Owner, 159, out _, out receivedAt), Is.True);
        Assert.That(receivedAt, Is.EqualTo(100));
        Assert.That(cache.TryGet(Owner, 160, out _, out _), Is.False);
    }

    [TestCase("live.player-one")]
    [TestCase("dev.player-two")]
    [TestCase(null)]
    public void PreloadedPlayerRankingDoesNotCrossAccountOrEnvironment(string otherIdentity)
    {
        BossRankingCache cache = new();
        cache.Store(Owner, Ranking(), 100);
        Assert.That(cache.TryGet(otherIdentity, 101, out _, out _), Is.False);
    }

    [Test]
    public void SeasonBoundaryInvalidatesARecentlyLoadedRanking()
    {
        BossRankingCache cache = new();
        BossRankingResponse ranking = Ranking();
        ranking.endsAt = 1005;
        cache.Store(Owner, ranking, 100);
        Assert.That(cache.TryGet(Owner, 104, out _, out _), Is.True);
        Assert.That(cache.TryGet(Owner, 105, out _, out _), Is.False);
    }

    [TestCase(0, 20, 1100)]
    [TestCase(1, 1, 1100)]
    [TestCase(1, 2, 999)]
    public void LateResponsesCannotReplaceANewerSeasonSnapshot(int sequence, int version, long serverNow)
    {
        BossRankingCache cache = new();
        BossRankingResponse current = Ranking();
        cache.Store(Owner, current, 100);
        BossRankingResponse late = Ranking();
        late.sequence = sequence;
        late.version = version;
        late.serverNow = serverNow;

        Assert.That(cache.Store(Owner, late, 110), Is.False);
        Assert.That(cache.TryGet(Owner, 111, out BossRankingResponse loaded, out double receivedAt), Is.True);
        Assert.That(loaded, Is.SameAs(current));
        Assert.That(receivedAt, Is.EqualTo(100));
    }

    [Test]
    public void NewSeasonReplacesPreviousSeasonEvenWhenItsVersionStartsAtOne()
    {
        BossRankingCache cache = new();
        cache.Store(Owner, Ranking(), 100);
        BossRankingResponse next = Ranking();
        next.seasonId = "season-02";
        next.sequence = 2;
        next.version = 1;
        Assert.That(cache.Store(Owner, next, 110), Is.True);
        Assert.That(cache.TryGet(Owner, 111, out BossRankingResponse loaded, out _), Is.True);
        Assert.That(loaded.seasonId, Is.EqualTo("season-02"));
    }

    [Test]
    public void IncompleteResponseCannotReplaceAUsablePreload()
    {
        BossRankingCache cache = new();
        BossRankingResponse current = Ranking();
        cache.Store(Owner, current, 100);
        BossRankingResponse incomplete = Ranking();
        incomplete.rewardTiers = null;
        Assert.That(cache.Store(Owner, incomplete, 110), Is.False);
        Assert.That(cache.TryGet(Owner, 111, out BossRankingResponse loaded, out _), Is.True);
        Assert.That(loaded, Is.SameAs(current));
    }

    [Test]
    public void SessionResetOrScoreChangeClearsPreloadedRanking()
    {
        BossRankingCache cache = new();
        cache.Store(Owner, Ranking(), 100);
        cache.Clear();
        Assert.That(cache.TryGet(Owner, 101, out _, out _), Is.False);
    }

    [Test]
    public void ResetMonotonicClockCannotMakeOldDataFreshAgain()
    {
        BossRankingCache cache = new();
        cache.Store(Owner, Ranking(), 100);
        Assert.That(cache.TryGet(Owner, 0, out _, out _), Is.False);
    }

    static BossRankingResponse Ranking() => new()
    {
        seasonId = "season-01", contentId = "season-01", status = "ACTIVE",
        sequence = 1, version = 2, startsAt = 900, endsAt = 2000, serverNow = 1000,
        rewardTiers = new[] { new BossRewardTierResponse() },
        myEntry = new BossRankingEntry { playerId = "player-one", rank = 5, score = 50 }
    };
}
#endif
