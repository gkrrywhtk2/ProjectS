using System;

[Serializable]
public sealed class PlayerProgressionReceipt
{
    public string receiptId;
    public string runId;
    public string contentId;
    public int beforeLevel;
    public int beforeExp;
    public int afterLevel;
    public int afterExp;
    public int earnedExp;
    public int appliedExp;
    public int basicExp;
    public int firstClearExp;
    public string bonusDayKey;
    public long progressionVersion;
    public RemoteGrantedBattleReward[] grantedRewards = Array.Empty<RemoteGrantedBattleReward>();
    public string[] newContentIds = Array.Empty<string>();
    public int[] newSkillIds = Array.Empty<int>();

    public string ReceiptId => receiptId;
    public int BeforeLevel => beforeLevel;
    public int BeforeExp => beforeExp;
    public int AfterLevel => afterLevel;
    public int AfterExp => afterExp;
    public int AppliedExp => appliedExp;
    public int AwardedExp => earnedExp;
    public string[] NewContentIds => newContentIds ?? Array.Empty<string>();
    public bool HasLevelUp => afterLevel > beforeLevel;
}

[Serializable]
public sealed class RemoteGrantedBattleReward
{
    public string itemId;
    public int count;
}

[Serializable]
public sealed class RemotePlayerProgressionState
{
    public long version;
    public string policyVersion;
    public int level = 1;
    public int exp;
    public int maxLevel = 30;
    public string[] unlockedContentIds;
    public int[] unlockedSkillIds;
}

[Serializable]
public sealed class RemoteBattleRun
{
    public string runId;
    public string contentId;
    public int stageNumber;
    public int stageLevel;
    public string status;
    public int durationSeconds;
    public int totalWaves;
    public string costType;
    public int costAmount;
}

[Serializable]
public sealed class RemotePlayerProgressionResponse
{
    public bool replayed;
    public RemoteBattleRun run;
    public RemotePlayerProgressionState progression;
    public PlayerProgressionReceipt receipt;
    public PlayerProgressionReceipt[] pendingReceipts;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteBattleRunRequest
{
    public string action;
    public string requestId;
    public string runId;
    public string contentId;
    public int stageNumber;
    public int stageLevel;
    public string bossRunId;
    public string seasonId;
    public string finishReason;
    public int elapsedSeconds;
    public int completedWaves;
    public int healthPermille;
    public int validDamageEvents;
    public string[] receiptIds;
}
