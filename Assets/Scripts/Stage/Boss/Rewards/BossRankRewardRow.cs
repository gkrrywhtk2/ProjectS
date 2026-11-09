using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The rank label keeps the authored font; reward quantities remain localized.</summary>
public sealed class BossRankRewardRow : MonoBehaviour
{
    public TMP_Text rankLabel;
    public Image firstIcon;
    public TMP_Text firstQuantity;
    public Image secondIcon;
    public TMP_Text secondQuantity;

    public bool Bind(BossRankRewardTier tier, CultureInfo culture = null)
    {
        if (tier == null || tier.Rewards == null || tier.Rewards.Count < 1 || tier.Rewards.Count > 2)
            return false;
        rankLabel.text = tier.IsFixedRank
            ? (tier.RankMin == tier.RankMax ? tier.RankMin.ToString(CultureInfo.InvariantCulture)
                : string.Concat(tier.RankMin.ToString(CultureInfo.InvariantCulture), "-", tier.RankMax.ToString(CultureInfo.InvariantCulture)))
            : ProjectSLocalization.Runtime("boss.top_percent", tier.TopPercent); // Older server snapshots remain readable.
        // Keep the remaining reward in the right slot when an optional item is zero.
        int first = -1, last = -1;
        for (int index = 0; index < tier.Rewards.Count; index++)
            if (tier.Rewards[index].Count > 0) { first = last; last = index; }
        culture ??= ProjectSLocalization.CultureFor();
        BindReward(firstIcon, firstQuantity, first >= 0 ? tier.Rewards[first] : default, culture);
        BindReward(secondIcon, secondQuantity, last >= 0 ? tier.Rewards[last] : default, culture);
        return true;
    }

    static void BindReward(Image icon, TMP_Text quantity, RewardItemStack reward, CultureInfo culture)
    {
        bool visible = reward.Count > 0;
        icon.gameObject.SetActive(visible);
        icon.sprite = visible && reward.Item != null ? reward.Item.Icon : null;
        icon.enabled = icon.sprite != null;
        icon.preserveAspect = true;
        quantity.text = visible ? reward.Count.ToString("N0", culture) : string.Empty;
    }
}
