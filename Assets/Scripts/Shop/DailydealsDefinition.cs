using System;
using System.Collections.Generic;
using UnityEngine;

public enum DailyDealPaymentType
{
    Free,
    Gem,
    Gold
}

[Serializable]
public sealed class DailyDealItemDefinition
{
    [Header("Identity")]
    [SerializeField] private string itemId;
    [SerializeField] private RewardItemData rewardItem;

    [Header("Reward")]
    [SerializeField, Min(1)] private int rewardCount = 1;

    [Header("Visual")]
    [SerializeField] private Vector2 itemIconScale = Vector2.one;
    [SerializeField] private HeroData.Rank visualRank = HeroData.Rank.Normal;

    [Header("Purchase")]
    [SerializeField] private DailyDealPaymentType paymentType = DailyDealPaymentType.Gem;
    [SerializeField, Min(0)] private int price;

    [Header("Random Pool")]
    [SerializeField, Min(1)] private int weight = 1;
    [SerializeField] private bool enabled = true;

    public string ItemId => string.IsNullOrWhiteSpace(itemId)
        ? rewardItem != null ? rewardItem.ItemId : string.Empty
        : itemId;

    public RewardItemData RewardItem => rewardItem;
    public int RewardCount => Mathf.Max(1, rewardCount);
    public Vector2 ItemIconScale => itemIconScale;
    public HeroData.Rank VisualRank => visualRank;
    public DailyDealPaymentType PaymentType => paymentType;
    public int Price => paymentType == DailyDealPaymentType.Free ? 0 : Mathf.Max(0, price);
    public int Weight => Mathf.Max(1, weight);
    public bool IsEnabled => enabled;
    public bool IsFree => paymentType == DailyDealPaymentType.Free;
    public bool IsValid => enabled && rewardItem != null && !string.IsNullOrWhiteSpace(ItemId);
    public string DisplayName => rewardItem != null ? rewardItem.ItemName : string.Empty;

    public Sprite DisplayIcon
    {
        get
        {
            if (rewardItem == null)
            {
                return null;
            }

            if (rewardItem.Icon != null)
            {
                return rewardItem.Icon;
            }

            if (rewardItem.ItemType == RewardItemType.SkillPiece && rewardItem.SkillDefinition != null)
            {
                return rewardItem.SkillDefinition.Icon;
            }

            if (rewardItem.ItemType == RewardItemType.Rune && rewardItem.RuneData != null)
            {
                return GetRuneIcon(rewardItem.RuneData);
            }

            return null;
        }
    }

    public RewardItemStack CreateRewardStack()
    {
        return new RewardItemStack(rewardItem, RewardCount);
    }

    public string GetPriceLabel()
    {
        return IsFree ? "FREE" : Price.ToString();
    }

    private static Sprite GetRuneIcon(RuneData runeData)
    {
        if (runeData == null)
        {
            return null;
        }

        if (runeData.Icon_128 != null)
        {
            return runeData.Icon_128;
        }

        if (runeData.Icon_Ori != null)
        {
            return runeData.Icon_Ori;
        }

        if (runeData.Icon_64 != null)
        {
            return runeData.Icon_64;
        }

        if (runeData.Icon_256 != null)
        {
            return runeData.Icon_256;
        }

        return runeData.Icon_512;
    }
}

[CreateAssetMenu(
    fileName = "DailydealsDefinition",
    menuName = "ProjectS/Shop/Daily Deals Definition")]
public sealed class DailydealsDefinition : ScriptableObject
{
    public const int GuaranteedItemCount = 3;
    public const int RandomItemCount = 3;

    [Header("Guaranteed Items")]
    [SerializeField] private DailyDealItemDefinition[] guaranteedItems = new DailyDealItemDefinition[GuaranteedItemCount];

    [Header("Random Item Pool")]
    [SerializeField] private DailyDealItemDefinition[] randomItems = new DailyDealItemDefinition[0];

    [Header("Visual")]
    [SerializeField] private HeroRankColorPalette rankColorPalette;

    [Header("Payment Icons")]
    [SerializeField] private Sprite gemPriceIcon;
    [SerializeField] private Sprite goldPriceIcon;

    public IReadOnlyList<DailyDealItemDefinition> GuaranteedItems => guaranteedItems;
    public IReadOnlyList<DailyDealItemDefinition> RandomItems => randomItems;
    public HeroRankColorPalette RankColorPalette => rankColorPalette;

    public Sprite GetPriceIcon(DailyDealPaymentType paymentType)
    {
        switch (paymentType)
        {
            case DailyDealPaymentType.Gem:
                return gemPriceIcon;
            case DailyDealPaymentType.Gold:
                return goldPriceIcon;
            default:
                return null;
        }
    }

    public DailyDealItemDefinition GetGuaranteedItem(int index)
    {
        if (guaranteedItems == null || index < 0 || index >= guaranteedItems.Length)
        {
            return null;
        }

        return guaranteedItems[index];
    }

    public bool TryGetItem(string itemId, out DailyDealItemDefinition item)
    {
        item = null;
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        if (TryFindItem(guaranteedItems, itemId, out item))
        {
            return true;
        }

        return TryFindItem(randomItems, itemId, out item);
    }

    public bool AreRandomItemIdsValid(IReadOnlyList<string> itemIds)
    {
        int expectedItemCount = Mathf.Min(RandomItemCount, BuildRandomCandidates().Count);
        if (itemIds == null || itemIds.Count != expectedItemCount)
        {
            return false;
        }

        HashSet<string> selectedIds = new();
        HashSet<string> guaranteedIds = new(StringComparer.Ordinal);
        if (guaranteedItems != null)
        {
            for (int i = 0; i < guaranteedItems.Length; i++)
            {
                DailyDealItemDefinition guaranteedItem = guaranteedItems[i];
                if (guaranteedItem != null && !string.IsNullOrWhiteSpace(guaranteedItem.ItemId))
                {
                    guaranteedIds.Add(guaranteedItem.ItemId);
                }
            }
        }

        for (int i = 0; i < itemIds.Count; i++)
        {
            string itemId = itemIds[i];
            if (string.IsNullOrWhiteSpace(itemId)
                || guaranteedIds.Contains(itemId)
                || !selectedIds.Add(itemId))
            {
                return false;
            }

            if (!TryFindItem(randomItems, itemId, out DailyDealItemDefinition item) || item == null || !item.IsValid)
            {
                return false;
            }
        }

        return true;
    }

    public List<DailyDealItemDefinition> SelectRandomItems(int seed)
    {
        List<DailyDealItemDefinition> candidates = BuildRandomCandidates();
        List<DailyDealItemDefinition> selected = new();
        System.Random random = new(seed);

        while (selected.Count < RandomItemCount && candidates.Count > 0)
        {
            int selectedIndex = PickWeightedIndex(candidates, random);
            DailyDealItemDefinition selectedItem = candidates[selectedIndex];
            selected.Add(selectedItem);

            string selectedId = selectedItem.ItemId;
            for (int i = candidates.Count - 1; i >= 0; i--)
            {
                if (string.Equals(candidates[i].ItemId, selectedId, StringComparison.Ordinal))
                {
                    candidates.RemoveAt(i);
                }
            }
        }

        return selected;
    }

    private List<DailyDealItemDefinition> BuildRandomCandidates()
    {
        List<DailyDealItemDefinition> candidates = new();
        HashSet<string> guaranteedIds = new(StringComparer.Ordinal);
        HashSet<string> candidateIds = new(StringComparer.Ordinal);

        if (guaranteedItems != null)
        {
            for (int i = 0; i < guaranteedItems.Length; i++)
            {
                DailyDealItemDefinition item = guaranteedItems[i];
                if (item != null && !string.IsNullOrWhiteSpace(item.ItemId))
                {
                    guaranteedIds.Add(item.ItemId);
                }
            }
        }

        if (randomItems == null)
        {
            return candidates;
        }

        for (int i = 0; i < randomItems.Length; i++)
        {
            DailyDealItemDefinition item = randomItems[i];
            if (item == null || !item.IsValid || guaranteedIds.Contains(item.ItemId))
            {
                continue;
            }

            if (candidateIds.Add(item.ItemId))
            {
                candidates.Add(item);
            }
        }

        return candidates;
    }

    private static int PickWeightedIndex(IReadOnlyList<DailyDealItemDefinition> candidates, System.Random random)
    {
        int totalWeight = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            totalWeight += Mathf.Max(1, candidates[i].Weight);
        }

        if (totalWeight <= 0)
        {
            return random.Next(candidates.Count);
        }

        int roll = random.Next(totalWeight);
        int accumulatedWeight = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            accumulatedWeight += Mathf.Max(1, candidates[i].Weight);
            if (roll < accumulatedWeight)
            {
                return i;
            }
        }

        return candidates.Count - 1;
    }

    private static bool TryFindItem(
        IReadOnlyList<DailyDealItemDefinition> items,
        string itemId,
        out DailyDealItemDefinition item)
    {
        item = null;
        if (items == null)
        {
            return false;
        }

        for (int i = 0; i < items.Count; i++)
        {
            DailyDealItemDefinition candidate = items[i];
            if (candidate != null && string.Equals(candidate.ItemId, itemId, StringComparison.Ordinal))
            {
                item = candidate;
                return true;
            }
        }

        return false;
    }

    private void OnValidate()
    {
        if (guaranteedItems == null)
        {
            guaranteedItems = new DailyDealItemDefinition[GuaranteedItemCount];
        }
        else if (guaranteedItems.Length != GuaranteedItemCount)
        {
            Array.Resize(ref guaranteedItems, GuaranteedItemCount);
        }
    }
}
