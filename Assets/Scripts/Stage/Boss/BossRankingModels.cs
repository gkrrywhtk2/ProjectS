using System;
using System.Threading;
using System.Threading.Tasks;

public interface IRemoteBossRankingReader
{
    Task<BossRankingResponse> LoadBossRankingAsync(CancellationToken cancellationToken = default);
}

[Serializable]
public sealed class BossRankingEntry
{
    public int rank;
    public string playerId;
    public string displayName;
    public string languageCode;
    public string profileIconId;
    public long score;
}

[Serializable]
public class BossSeasonResponse
{
    public string seasonId;
    public string displayName;
    public string contentId;
    public string status;
    public long startsAt;
    public long endsAt;
    public long serverNow;
    public int version;
    public int sequence;
    public int durationSeconds;
    public int minimumClientBuild;
    public string rewardTableVersion;
    public string rewardTableHash;
    public BossRewardTierResponse[] rewardTiers;
    public BossSeasonResponse nextSeason;
}

[Serializable]
public sealed class BossRewardTierResponse
{
    public int tierOrder;
    public int rankMin;
    public int rankMax;
    public int topPercent;
    public BossRewardResponse[] rewards;
}

[Serializable]
public sealed class BossRewardResponse
{
    public string itemId;
    public int quantity;
}

[Serializable]
public sealed class BossRunStartResponse
{
    public string seasonId;
    public string contentId;
    public string runId;
    public long startsAt;
    public long endsAt;
    public long serverNow;
    public bool replayed;
}

[Serializable]
internal sealed class BossRunStartRequest
{
    public string seasonId;
    public string contentId;
    public string requestId;
}

[Serializable]
public sealed class BossRankingResponse : BossSeasonResponse
{
    public BossRankingEntry[] entries;
    public BossRankingEntry myEntry;
    public bool hasMore;
}

[Serializable]
public sealed class BossScoreSubmitResponse
{
    public string seasonId;
    public long bestScore;
    public bool replayed;
}

[Serializable]
internal sealed class BossScoreSubmitRequest
{
    public string seasonId;
    public string runId;
    public string requestId;
    public long score;
}
