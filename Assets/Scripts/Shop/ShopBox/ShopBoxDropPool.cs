using System;
using System.Collections.Generic;
using UnityEngine;

public enum ShopBoxRewardTier
{
    Tier1 = 1,
    Tier2 = 2,
    Tier3 = 3
}

[CreateAssetMenu(
    fileName = "ShopBoxDropPool",
    menuName = "ProjectS/Shop Box/Drop Pool")]
public class ShopBoxDropPool : ScriptableObject
{
    [SerializeField, Min(1)] private int drawCount = 1;
    [SerializeField] private bool mergeDuplicateItems = true;
    [SerializeField] private bool useTiers;
    [SerializeField] private ShopBoxRewardTier minTier = ShopBoxRewardTier.Tier1;
    [SerializeField] private ShopBoxRewardTier maxTier = ShopBoxRewardTier.Tier2;
    [Tooltip("Relative tier weights within minTier..maxTier. Entries inside each tier remain equally likely.")]
    [SerializeField, Min(1)] private int tier1Weight = 1;
    [SerializeField, Min(1)] private int tier2Weight = 1;
    [SerializeField, Min(1)] private int tier3Weight = 1;
    [SerializeField] private WeightedRewardEntry[] entries;

    public int DrawCount => Mathf.Max(1, drawCount);
    public bool MergeDuplicateItems => mergeDuplicateItems;
    public bool UseTiers => useTiers;
    public ShopBoxRewardTier MinTier => (ShopBoxRewardTier)Mathf.Clamp((int)minTier, 1, 3);
    public ShopBoxRewardTier MaxTier => (ShopBoxRewardTier)Mathf.Clamp((int)maxTier, (int)MinTier, 3);
    public int TierCount => (int)MaxTier - (int)MinTier + 1;
    public IReadOnlyList<WeightedRewardEntry> Entries => entries;
    public int TotalWeight => useTiers ? CalculateTierUnitWeight() * TierWeightTotal : CalculateTotalWeight();
    public bool HasValidEntries => TotalWeight > 0;

    // Integer weights equivalent to the two-step draw, shared by odds UI and server export.
    // Tiered pools choose a weighted tier, then valid entries uniformly (raw weights only disable at 0).
    public int GetSelectionWeight(WeightedRewardEntry entry)
    {
        if (entry == null || !entry.IsValid) return 0;
        if (!useTiers) return entry.Weight;
        if ((int)entry.Tier < (int)MinTier || (int)entry.Tier > (int)MaxTier) return 0;
        int count = CountTierEntries(entry.Tier);
        return count > 0 ? CalculateTierUnitWeight() / count * GetTierWeight(entry.Tier) : 0;
    }

    public int GetTierWeight(ShopBoxRewardTier tier)
    {
        if ((int)tier < (int)MinTier || (int)tier > (int)MaxTier) return 0;
        return tier switch
        {
            ShopBoxRewardTier.Tier1 => Mathf.Max(1, tier1Weight),
            ShopBoxRewardTier.Tier2 => Mathf.Max(1, tier2Weight),
            ShopBoxRewardTier.Tier3 => Mathf.Max(1, tier3Weight),
            _ => 0
        };
    }

    int TierWeightTotal
    {
        get
        {
            long total = 0;
            for (int tier = (int)MinTier; tier <= (int)MaxTier; tier++)
                total += GetTierWeight((ShopBoxRewardTier)tier);
            return total <= int.MaxValue ? (int)total : 0;
        }
    }

    int CountTierEntries(ShopBoxRewardTier tier)
    {
        int count = 0;
        if (entries != null)
            foreach (var entry in entries)
                if (entry != null && entry.IsValid && entry.Tier == tier) count++;
        return count;
    }

    int CalculateTierUnitWeight()
    {
        int tierWeightTotal = TierWeightTotal;
        if (tierWeightTotal <= 0) return 0;
        long common = 1;
        for (int tier = (int)MinTier; tier <= (int)MaxTier; tier++)
        {
            int count = CountTierEntries((ShopBoxRewardTier)tier);
            // An empty configured tier is invalid; never silently redistribute its probability.
            if (count == 0) return 0;
            long a = common, b = count;
            while (b != 0) { long remainder = a % b; a = b; b = remainder; }
            common = common / a * count;
            if (common > int.MaxValue / tierWeightTotal) return 0;
        }
        return (int)common;
    }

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

        if (useTiers)
        {
            int tierRoll = UnityEngine.Random.Range(0, TierWeightTotal);
            var tier = MinTier;
            for (int candidate = (int)MinTier; candidate <= (int)MaxTier; candidate++)
            {
                tier = (ShopBoxRewardTier)candidate;
                tierRoll -= GetTierWeight(tier);
                if (tierRoll < 0) break;
            }
            int index = UnityEngine.Random.Range(0, CountTierEntries(tier));
            foreach (var entry in entries)
            {
                if (entry == null || !entry.IsValid || entry.Tier != tier) continue;
                if (index-- != 0) continue;
                reward = entry.RollStack();
                return reward.IsValid;
            }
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
        tier1Weight = Mathf.Max(1, tier1Weight);
        tier2Weight = Mathf.Max(1, tier2Weight);
        tier3Weight = Mathf.Max(1, tier3Weight);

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
    [SerializeField] private ShopBoxRewardTier tier = ShopBoxRewardTier.Tier1;
    [SerializeField, Min(1)] private int minCount = 1;
    [SerializeField, Min(1)] private int maxCount = 1;
    [Tooltip("Legacy pools: relative weight. Tiered pools: 0 disables; positive entries within the same tier have equal probability.")]
    [SerializeField, Min(0)] private int weight = 1;

    public RewardItemData Item => item;
    public ShopBoxRewardTier Tier => tier;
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
