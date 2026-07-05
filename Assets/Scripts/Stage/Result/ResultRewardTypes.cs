using System;
using UnityEngine;

public enum ResultContentType
{
    Survival,
    BossClear
}

public enum ResultFinishReason
{
    Defeat,
    GiveUp,
    Clear
}

public readonly struct ResultRewardContext
{
    public ResultRewardContext(
        ResultContentType contentType,
        int stageId,
        int survivedSeconds,
        ResultFinishReason finishReason)
    {
        ContentType = contentType;
        StageId = stageId;
        SurvivedSeconds = Mathf.Max(0, survivedSeconds);
        FinishReason = finishReason;
    }

    public ResultContentType ContentType { get; }
    public int StageId { get; }
    public int SurvivedSeconds { get; }
    public ResultFinishReason FinishReason { get; }
    public bool IsClear => FinishReason == ResultFinishReason.Clear;
    public bool IsGiveUp => FinishReason == ResultFinishReason.GiveUp;
    public bool IsDefeat => FinishReason == ResultFinishReason.Defeat;
}

[Serializable]
public struct RewardItemStack
{
    [SerializeField] private RewardItemData item;
    [SerializeField, Min(0)] private int count;

    public RewardItemStack(RewardItemData item, int count)
    {
        this.item = item;
        this.count = Mathf.Max(0, count);
    }

    public RewardItemData Item => item;
    public int Count => Mathf.Max(0, count);
    public bool IsValid => item != null && Count > 0;
}

[Serializable]
public class RewardEntry
{
    [SerializeField] private RewardItemData item;
    [SerializeField, Min(0)] private int baseCount;
    [SerializeField, Min(0)] private int countPerMinute;

    public RewardItemData Item => item;

    public int GetCount(ResultRewardContext context)
    {
        int survivedMinutes = Mathf.Max(0, context.SurvivedSeconds / 60);
        return Mathf.Max(0, baseCount + countPerMinute * survivedMinutes);
    }

    public bool TryBuildStack(ResultRewardContext context, out RewardItemStack stack)
    {
        int rewardCount = GetCount(context);
        stack = new RewardItemStack(item, rewardCount);
        return stack.IsValid;
    }
}

[Serializable]
public class TimeRewardTier
{
    [SerializeField, Min(0)] private int minSeconds;
    [SerializeField, Min(0)] private int maxSeconds;
    [SerializeField] private RewardEntry[] rewards;

    public bool Contains(int survivedSeconds)
    {
        int safeSeconds = Mathf.Max(0, survivedSeconds);
        return safeSeconds >= minSeconds && (maxSeconds <= 0 || safeSeconds < maxSeconds);
    }

    public RewardEntry[] Rewards => rewards;
}
