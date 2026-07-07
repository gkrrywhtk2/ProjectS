using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "ResultRewardProfile",
    menuName = "ProjectS/Stage/Result/Result Reward Profile")]
public class ResultRewardProfile : ScriptableObject
{
    [SerializeField] private ResultContentType contentType = ResultContentType.Survival;
    [SerializeField] private RewardEntry[] baseRewards;
    [SerializeField] private RewardEntry[] clearRewards;
    [SerializeField] private RewardEntry[] giveUpRewards;
    [SerializeField] private RewardEntry[] defeatRewards;

    public ResultContentType ContentType => contentType;

    public List<RewardItemStack> Calculate(ResultRewardContext context)
    {
        List<RewardItemStack> rewards = new();

        AddRewards(baseRewards, context, rewards);
        AddRewards(GetFinishRewards(context), context, rewards);

        return rewards;
    }

    private RewardEntry[] GetFinishRewards(ResultRewardContext context)
    {
        return context.FinishReason switch
        {
            ResultFinishReason.Clear => clearRewards,
            ResultFinishReason.GiveUp => giveUpRewards,
            _ => defeatRewards
        };
    }

    private static void AddRewards(
        RewardEntry[] entries,
        ResultRewardContext context,
        List<RewardItemStack> rewards)
    {
        if (entries == null)
        {
            return;
        }

        for (int i = 0; i < entries.Length; i++)
        {
            RewardEntry entry = entries[i];
            if (entry == null || !entry.TryBuildStack(context, out RewardItemStack stack))
            {
                continue;
            }

            AddOrMergeReward(rewards, stack);
        }
    }

    private static void AddOrMergeReward(List<RewardItemStack> rewards, RewardItemStack stack)
    {
        for (int i = 0; i < rewards.Count; i++)
        {
            RewardItemStack reward = rewards[i];
            if (reward.Item != stack.Item)
            {
                continue;
            }

            rewards[i] = new RewardItemStack(reward.Item, reward.Count + stack.Count);
            return;
        }

        rewards.Add(stack);
    }
}
