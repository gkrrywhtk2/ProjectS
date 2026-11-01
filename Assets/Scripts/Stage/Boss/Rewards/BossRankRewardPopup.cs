using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Binds the CasualUI0 ranking-reward popup to the season's Excel data.</summary>
public sealed class BossRankRewardPopup : MonoBehaviour
{
    private Transform rows;
    private System.Action close;

    public bool Initialize(BossRankRewardTable table, System.Action onClose)
    {
        rows = transform.Find("Popup04_TopBar/ScrollView/Viewport/Content");
        TMP_Text title = transform.Find("Popup04_TopBar/Top/Text_Title")?.GetComponent<TMP_Text>();
        Button closeButton = transform.Find("Button_Close03")?.GetComponent<Button>();
        if (table == null || rows == null || title == null || closeButton == null || rows.childCount == 0)
        {
            Debug.LogError("[BossRankRewardPopup] Popup prefab or reward table is incomplete.", this);
            return false;
        }

        close = onClose;
        closeButton.onClick.RemoveAllListeners();
        closeButton.onClick.AddListener(HandleClose);

        string locale = LocalizationSettings.SelectedLocale?.Identifier.Code;
        title.text = locale switch
        {
            "ko" => "보스 랭킹 보상",
            "ja" => "ボスランキング報酬",
            _ => "BOSS RANK REWARDS"
        };
        title.enableAutoSizing = true;
        title.fontSizeMin = 32f;
        UiTextStyle.SetRole(title, UiTextRole.Title);

        int existingRowCount = rows.childCount;
        for (int index = 0; index < table.Tiers.Count; index++)
        {
            Transform row = index < existingRowCount
                ? rows.GetChild(index)
                : Instantiate(rows.GetChild(existingRowCount - 1), rows);
            row.gameObject.SetActive(true);
            if (!BindRow(row, table.Tiers[index], locale))
                return false;
        }

        for (int index = table.Tiers.Count; index < existingRowCount; index++)
            rows.GetChild(index).gameObject.SetActive(false);

        LayoutRebuilder.ForceRebuildLayoutImmediate(rows as RectTransform);
        return true;
    }

    private bool BindRow(Transform row, BossRankRewardTier tier, string locale)
    {
        if (tier == null || tier.Rewards == null || tier.Rewards.Count < 1 || tier.Rewards.Count > 2)
            return false;

        TMP_Text label = row.Find("Text")?.GetComponent<TMP_Text>();
        Transform right = row.Find("Icon_Gem");
        Transform left = row.Find("Icon_Star") ?? row.Find("Icon_RewardExtra");
        if (label == null || right == null)
            return false;

        label.text = RankLabel(tier, locale);
        label.enableAutoSizing = true;
        label.fontSizeMin = 22f;
        UiTextStyle.SetRole(label, UiTextRole.Label);

        if (tier.Rewards.Count == 2)
        {
            if (left == null)
            {
                left = Instantiate(right, row);
                left.name = "Icon_RewardExtra";
                RectTransform rect = left as RectTransform;
                rect.anchoredPosition = new Vector2(-172f, rect.anchoredPosition.y);
                rect.sizeDelta = new Vector2(100f, 100f);
            }
            left.gameObject.SetActive(true);
            BindReward(left, tier.Rewards[0]);
            BindReward(right, tier.Rewards[1]);
        }
        else
        {
            if (left != null)
                left.gameObject.SetActive(false);
            BindReward(right, tier.Rewards[0]);
        }

        return true;
    }

    private static void BindReward(Transform slot, RewardItemStack reward)
    {
        Image image = slot.GetComponent<Image>();
        if (image != null && reward.Item != null && reward.Item.Icon != null)
        {
            image.sprite = reward.Item.Icon;
            image.preserveAspect = true;
        }

        TMP_Text quantity = slot.Find("Text_Num")?.GetComponent<TMP_Text>();
        if (quantity != null)
        {
            quantity.text = reward.Count.ToString("N0");
            quantity.enableAutoSizing = true;
            quantity.fontSizeMin = 18f;
            UiTextStyle.SetRole(quantity, UiTextRole.Numeric);
        }
    }

    private static string RankLabel(BossRankRewardTier tier, string locale)
    {
        if (tier.IsFixedRank)
            return tier.RankMin == tier.RankMax
                ? tier.RankMin.ToString()
                : $"{tier.RankMin}-{tier.RankMax}";

        return locale switch
        {
            "ko" => $"상위 {tier.TopPercent}%",
            "ja" => $"上位 {tier.TopPercent}%",
            _ => $"TOP {tier.TopPercent}%"
        };
    }

    private void HandleClose() => close?.Invoke();
}
