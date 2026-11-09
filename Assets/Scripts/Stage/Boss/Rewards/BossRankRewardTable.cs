using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class BossRankRewardTier
{
    [SerializeField, Min(1)] private int tierOrder;
    [SerializeField, Min(0)] private int rankMin;
    [SerializeField, Min(0)] private int rankMax;
    [SerializeField, Range(0, 100)] private int topPercent;
    [SerializeField] private List<RewardItemStack> rewards = new();

    public int TierOrder => tierOrder;
    public int RankMin => rankMin;
    public int RankMax => rankMax;
    public int TopPercent => topPercent;
    public IReadOnlyList<RewardItemStack> Rewards => rewards;
    public bool IsFixedRank => rankMin > 0;

    public BossRankRewardTier(int tierOrder, int rankMin, int rankMax, int topPercent,
        List<RewardItemStack> rewards)
    {
        this.tierOrder = tierOrder;
        this.rankMin = rankMin;
        this.rankMax = rankMax;
        this.topPercent = topPercent;
        this.rewards = rewards ?? new List<RewardItemStack>();
    }
}

/// <summary>Unity's imported copy of the Excel boss ranking reward table.</summary>
[CreateAssetMenu(fileName = "BossRankRewards", menuName = "ProjectS/Boss/Rank Rewards")]
public sealed class BossRankRewardTable : ScriptableObject
{
    [SerializeField] private string seasonId = "season-01";
    [SerializeField] private string sourceWorkbookPath;
    [SerializeField] private RewardItemData[] itemCatalog;
    [SerializeField] private List<BossRankRewardTier> tiers = new();

    public string SeasonId => seasonId;
    public string SourceWorkbookPath => sourceWorkbookPath;
    public IReadOnlyList<RewardItemData> ItemCatalog => itemCatalog;
    public IReadOnlyList<BossRankRewardTier> Tiers => tiers;
    public event Action Changed;

    public BossRankRewardTable CreateServerView(BossSeasonResponse season)
    {
        if (season?.rewardTiers == null || season.rewardTiers.Length == 0)
            return null;
        List<BossRankRewardTier> serverTiers = new();
        foreach (BossRewardTierResponse tier in season.rewardTiers)
        {
            if (tier?.rewards == null || tier.rewards.Length < 1 || tier.rewards.Length > 2)
                return null;
            List<RewardItemStack> stacks = new();
            foreach (BossRewardResponse reward in tier.rewards)
            {
                RewardItemData item = Array.Find(itemCatalog ?? Array.Empty<RewardItemData>(),
                    candidate => candidate != null && candidate.ItemId == reward?.itemId);
                if (item == null || reward.quantity < 0)
                    return null;
                if (reward.quantity > 0) stacks.Add(new RewardItemStack(item, reward.quantity));
            }
            if (stacks.Count == 0) return null;
            serverTiers.Add(new BossRankRewardTier(tier.tierOrder, tier.rankMin, tier.rankMax,
                tier.topPercent, stacks));
        }
        BossRankRewardTable view = CreateInstance<BossRankRewardTable>();
        view.hideFlags = HideFlags.DontSave;
        view.ReplaceImportedData(season.seasonId, serverTiers);
        return view;
    }

    /// <summary>Fixed places win; percentage tiers are checked in their table order.</summary>
    public BossRankRewardTier FindTier(int rank, int participantCount)
    {
        if (rank < 1 || participantCount < 1 || rank > participantCount)
            return null;

        foreach (BossRankRewardTier tier in tiers)
        {
            if (tier != null && tier.IsFixedRank && rank >= tier.RankMin && rank <= tier.RankMax)
                return tier;
        }

        foreach (BossRankRewardTier tier in tiers)
        {
            if (tier == null || tier.IsFixedRank || tier.TopPercent <= 0)
                continue;

            int maxRank = Mathf.CeilToInt(participantCount * tier.TopPercent / 100f);
            if (rank <= maxRank)
                return tier;
        }

        return null;
    }

    public void ReplaceImportedData(string importedSeasonId, List<BossRankRewardTier> importedTiers)
    {
        seasonId = importedSeasonId;
        tiers = importedTiers ?? new List<BossRankRewardTier>();
        Changed?.Invoke();
    }
}
