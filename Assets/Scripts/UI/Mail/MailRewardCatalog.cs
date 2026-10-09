using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "MailRewardCatalog", menuName = "ProjectS/Mail/Reward Catalog")]
public sealed class MailRewardCatalog : ScriptableObject
{
    [SerializeField] private RewardItemData[] items = Array.Empty<RewardItemData>();
    [SerializeField] private SkillFrame_s skillFramePrefab;
    [SerializeField] private ItemFrameData rewardItemFramePrefab;
    private Dictionary<string, RewardItemData> byId;

    public SkillFrame_s SkillFramePrefab => skillFramePrefab;
    public ItemFrameData RewardItemFramePrefab => rewardItemFramePrefab;

    public RewardItemData Find(string itemId)
    {
        if (byId == null)
        {
            byId = new Dictionary<string, RewardItemData>(StringComparer.Ordinal);
            foreach (RewardItemData item in items)
            {
                if (item != null && !string.IsNullOrWhiteSpace(item.ItemId))
                {
                    byId[item.ItemId] = item;
                }
            }
        }
        return itemId != null && byId.TryGetValue(itemId, out RewardItemData value) ? value : null;
    }
}
