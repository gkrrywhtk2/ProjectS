using System.Collections.Generic;
using UnityEngine;

public enum ShopBoxGrade
{
    Normal,
    Epic
}

[CreateAssetMenu(
    fileName = "ShopBoxData",
    menuName = "ProjectS/Shop Box/Shop Box Data")]
public class ShopBoxData : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string boxId;
    [SerializeField] private ShopBoxGrade grade = ShopBoxGrade.Normal;

    [Header("Display")]
    [SerializeField] private string displayName;
    [TextArea]
    [SerializeField] private string description;
    [SerializeField] private TraitLocalizationEntry localizedName;
    [SerializeField] private TraitLocalizationEntry localizedDescription;
    [SerializeField] private Sprite icon;

    [Header("Purchase")]
    [SerializeField, Min(0)] private int gemPrice;

    [Header("Drop")]
    [SerializeField] private ShopBoxDropPool dropPool;

    public string BoxId => boxId;
    public ShopBoxGrade Grade => grade;
    public string DisplayName => ShopLocalization.Get(localizedName, displayName);
    public string Description => ShopLocalization.Get(localizedDescription, description);
    public TraitLocalizationEntry LocalizedName => localizedName;
    public TraitLocalizationEntry LocalizedDescription => localizedDescription;
    public Sprite Icon => icon;
    public int GemPrice => Mathf.Max(0, gemPrice);
    public ShopBoxDropPool DropPool => dropPool;
    public bool CanRoll => dropPool != null && dropPool.HasValidEntries;

    public List<RewardItemStack> RollRewards()
    {
        if (dropPool == null)
        {
            return new List<RewardItemStack>();
        }

        return dropPool.RollRewards();
    }

    public List<RewardItemStack> RollRewards(int drawCount)
    {
        if (dropPool == null)
        {
            return new List<RewardItemStack>();
        }

        return dropPool.RollRewards(drawCount);
    }

    public List<RewardItemStack> RollRewards(int drawCount, bool mergeDuplicateResults)
    {
        if (dropPool == null)
        {
            return new List<RewardItemStack>();
        }

        return dropPool.RollRewards(drawCount, mergeDuplicateResults);
    }

    public bool TryRollRewards(out List<RewardItemStack> rewards)
    {
        rewards = RollRewards();
        return rewards.Count > 0;
    }

    public bool TryRollRewards(int drawCount, out List<RewardItemStack> rewards)
    {
        rewards = RollRewards(drawCount);
        return rewards.Count > 0;
    }

    public bool TryRollRewards(int drawCount, bool mergeDuplicateResults, out List<RewardItemStack> rewards)
    {
        rewards = RollRewards(drawCount, mergeDuplicateResults);
        return rewards.Count > 0;
    }

    private void OnValidate()
    {
        gemPrice = Mathf.Max(0, gemPrice);
    }
}
