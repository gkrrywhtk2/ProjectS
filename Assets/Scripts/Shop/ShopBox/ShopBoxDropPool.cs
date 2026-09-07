using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "ShopBoxDropPool",
    menuName = "ProjectS/Shop Box/Drop Pool")]
public class ShopBoxDropPool : ScriptableObject
{
    [SerializeField, Min(1)] private int drawCount = 1;
    [SerializeField] private bool mergeDuplicateItems = true;
    [SerializeField] private WeightedRewardEntry[] entries;

    public int DrawCount => Mathf.Max(1, drawCount);
    public bool MergeDuplicateItems => mergeDuplicateItems;
    public IReadOnlyList<WeightedRewardEntry> Entries => entries;
    public int TotalWeight => CalculateTotalWeight();
    public bool HasValidEntries => TotalWeight > 0;

    public List<RewardItemStack> RollRewards()
    {
        return RollRewards(DrawCount);
    }

    public List<RewardItemStack> RollRewards(int overrideDrawCount)
    {
        return RollRewards(overrideDrawCount, mergeDuplicateItems);
    }

    public List<RewardItemStack> RollRewards(int overrideDrawCount, bool mergeDuplicateResults)
    {
        List<RewardItemStack> rewards = new();
        int rollCount = Mathf.Max(1, overrideDrawCount);

        for (int i = 0; i < rollCount; i++)
        {
            if (!TryRoll(out RewardItemStack reward))
            {
                continue;
            }

            if (mergeDuplicateResults)
            {
                AddOrMerge(rewards, reward);
            }
            else
            {
                rewards.Add(reward);
            }
        }

        return rewards;
    }

    public bool TryRoll(out RewardItemStack reward)
    {
        reward = default;

        int totalWeight = TotalWeight;
        if (totalWeight <= 0)
        {
            return false;
        }

        int roll = UnityEngine.Random.Range(0, totalWeight);
        int accumulatedWeight = 0;

        for (int i = 0; i < entries.Length; i++)
        {
            WeightedRewardEntry entry = entries[i];
            if (entry == null || !entry.IsValid)
            {
                continue;
            }

            accumulatedWeight += entry.Weight;
            if (roll >= accumulatedWeight)
            {
                continue;
            }

            reward = entry.RollStack();
            return reward.IsValid;
        }

        return false;
    }

    private int CalculateTotalWeight()
    {
        if (entries == null)
        {
            return 0;
        }

        int total = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            WeightedRewardEntry entry = entries[i];
            if (entry == null || !entry.IsValid)
            {
                continue;
            }

            total += entry.Weight;
        }

        return total;
    }

    private static void AddOrMerge(List<RewardItemStack> rewards, RewardItemStack stack)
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

    private void OnValidate()
    {
        drawCount = Mathf.Max(1, drawCount);

        if (entries == null)
        {
            return;
        }

        for (int i = 0; i < entries.Length; i++)
        {
            entries[i]?.Normalize();
        }
    }
}

[Serializable]
public class WeightedRewardEntry
{
    [SerializeField] private RewardItemData item;
    [SerializeField, Min(1)] private int minCount = 1;
    [SerializeField, Min(1)] private int maxCount = 1;
    [SerializeField, Min(0)] private int weight = 1;

    public RewardItemData Item => item;
    public int MinCount => Mathf.Max(1, minCount);
    public int MaxCount => Mathf.Max(MinCount, maxCount);
    public int Weight => Mathf.Max(0, weight);
    public bool IsValid => item != null && Weight > 0 && MaxCount > 0;

    public RewardItemStack RollStack()
    {
        int count = UnityEngine.Random.Range(MinCount, MaxCount + 1);
        return new RewardItemStack(item, count);
    }

    public void Normalize()
    {
        minCount = Mathf.Max(1, minCount);
        maxCount = Mathf.Max(minCount, maxCount);
        weight = Mathf.Max(0, weight);
    }
}
