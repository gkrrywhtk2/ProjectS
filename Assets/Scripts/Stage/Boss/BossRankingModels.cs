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
    public string countryCode;
    public string profileIconId;
    public long score;
    public string seasonId;
    public string recordId;
    public long recordedAt;
    public BossRecordLoadout recordLoadout;
}

/// <summary>The hero at run start and in-game skill upgrades at run finish.</summary>
[Serializable]
public sealed class BossRecordLoadout
{
    public int schemaVersion = 1;
    public string heroId;
    public int heroLevel;
    public BossRecordSkill[] skills;

    public static BossRecordLoadout CopyOf(BossRecordLoadout source)
    {
        if (source == null) return null;
        BossRecordSkill[] skills = null;
        if (source.skills != null)
        {
            skills = new BossRecordSkill[source.skills.Length];
            for (int i = 0; i < skills.Length; i++)
            {
                BossRecordSkill skill = source.skills[i];
                skills[i] = skill == null ? null : new BossRecordSkill { skillId = skill.skillId, level = skill.level };
            }
        }
        return new BossRecordLoadout { schemaVersion = source.schemaVersion, heroId = source.heroId,
            heroLevel = source.heroLevel, skills = skills };
    }
}

[Serializable]
public sealed class BossRecordSkill
{
    public int skillId;
    // In-game trait upgrades, starting at zero; separate from permanent skill progression.
    public int level;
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

// Keep the original four-field request for retries created by older clients.
// Sending an added null field changes the server's idempotency payload hash.
[Serializable]
internal sealed class BossScoreWithLoadoutSubmitRequest
{
    public string seasonId;
    public string runId;
    public string requestId;
    public long score;
    public BossRecordLoadout recordLoadout;
}
