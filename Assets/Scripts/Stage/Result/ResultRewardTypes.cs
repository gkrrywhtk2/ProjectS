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

public enum SurvivalRewardTier
{
    Tier0 = 0,
    Tier1 = 1,
    Tier2 = 2,
    Tier3 = 3,
    Tier4 = 4,
    Tier5 = 5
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
        SurvivalTier = CalculateSurvivalTier(SurvivedSeconds);
        FinishReason = finishReason;
    }

    public ResultContentType ContentType { get; }
    public int StageId { get; }
    public int SurvivedSeconds { get; }
    public SurvivalRewardTier SurvivalTier { get; }
    public ResultFinishReason FinishReason { get; }
    public bool IsClear => FinishReason == ResultFinishReason.Clear;
    public bool IsGiveUp => FinishReason == ResultFinishReason.GiveUp;
    public bool IsDefeat => FinishReason == ResultFinishReason.Defeat;

    static SurvivalRewardTier CalculateSurvivalTier(int survivedSeconds)
    {
        if (survivedSeconds >= 720)
        {
            return SurvivalRewardTier.Tier0;
        }

        if (survivedSeconds >= 480)
        {
            return SurvivalRewardTier.Tier1;
        }

        if (survivedSeconds >= 360)
        {
            return SurvivalRewardTier.Tier2;
        }

        if (survivedSeconds >= 240)
        {
            return SurvivalRewardTier.Tier3;
        }

        if (survivedSeconds >= 120)
        {
            return SurvivalRewardTier.Tier4;
        }

        return SurvivalRewardTier.Tier5;
    }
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
    [SerializeField] private SurvivalRewardTier requiredSurvivalTier = SurvivalRewardTier.Tier5;
    [SerializeField, Range(0f, 100f)] private float dropChancePercent = 100f;

    public RewardItemData Item => item;
    public SurvivalRewardTier RequiredSurvivalTier => requiredSurvivalTier;
    public float DropChancePercent => Mathf.Clamp(dropChancePercent, 0f, 100f);

    public int GetCount(ResultRewardContext context)
    {
        int survivedMinutes = Mathf.Max(0, context.SurvivedSeconds / 60);
        return Mathf.Max(0, baseCount + countPerMinute * survivedMinutes);
    }

    public bool TryBuildStack(ResultRewardContext context, out RewardItemStack stack)
    {
        if (!CanDropForTier(context.SurvivalTier) || !RollDropChance())
        {
            stack = default;
            return false;
        }

        int rewardCount = GetCount(context);
        stack = new RewardItemStack(item, rewardCount);
        return stack.IsValid;
    }

    bool CanDropForTier(SurvivalRewardTier currentTier)
    {
        return currentTier <= requiredSurvivalTier;
    }

    bool RollDropChance()
    {
        float chance = DropChancePercent;

        if (chance <= 0f)
        {
            return false;
        }

        if (chance >= 100f)
        {
            return true;
        }

        return UnityEngine.Random.value * 100f < chance;
    }
}
