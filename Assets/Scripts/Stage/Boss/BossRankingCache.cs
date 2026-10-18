using System;

/// <summary>In-memory hand-off from the startup scene to the boss UI.</summary>
public sealed class BossRankingCache
{
    public const double FreshSeconds = 60;
    string identity;
    BossRankingResponse ranking;
    double receivedAt;

    public static bool IsComplete(BossSeasonResponse season) => season != null
        && !string.IsNullOrEmpty(season.seasonId) && season.endsAt > season.startsAt
        && season.serverNow > 0 && season.rewardTiers != null && season.rewardTiers.Length > 0;

    public bool Store(string ownerIdentity, BossRankingResponse response, double receivedTime)
    {
        if (string.IsNullOrEmpty(ownerIdentity) || !IsComplete(response)
            || double.IsNaN(receivedTime) || double.IsInfinity(receivedTime))
            return false;
        if (identity == ownerIdentity && ranking != null
            && (response.sequence < ranking.sequence || response.sequence == ranking.sequence
                && (response.version < ranking.version || response.serverNow < ranking.serverNow)))
            return false;
        identity = ownerIdentity;
        ranking = response;
        receivedAt = receivedTime;
        return true;
    }

    public bool TryGet(string ownerIdentity, double now, out BossRankingResponse response,
        out double receivedTime)
    {
        response = null;
        receivedTime = 0;
        double age = now - receivedAt;
        if (ranking == null || identity != ownerIdentity || double.IsNaN(age)
            || age < 0 || age >= FreshSeconds || ranking.serverNow + age >= ranking.endsAt)
            return false;
        response = ranking;
        receivedTime = receivedAt;
        return true;
    }

    public void Clear()
    {
        identity = null;
        ranking = null;
        receivedAt = 0;
    }
}
