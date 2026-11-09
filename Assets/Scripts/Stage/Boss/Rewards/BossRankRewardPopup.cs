using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Uses the assigned table for authoring, and the server's season snapshot during play.</summary>
public sealed class BossRankRewardPopup : MonoBehaviour
{
    public BossRankRewardTable rewardTable;
    public TMP_Text title;
    public RectTransform rows;
    public Button closeButton;
    public List<BossRankRewardRow> rowViews = new();
    BossRankRewardTable boundTable;
    System.Action close;

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        if (boundTable == null) boundTable = rewardTable;
        Subscribe();
        Refresh();
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        if (boundTable != null) boundTable.Changed -= HandleTableChanged;
    }

    void Subscribe()
    {
        if (boundTable == null) return;
        boundTable.Changed -= HandleTableChanged;
        if (isActiveAndEnabled) boundTable.Changed += HandleTableChanged;
    }

    public bool Initialize(BossRankRewardTable table, System.Action onClose)
    {
        if (table == null || rows == null || title == null || closeButton == null || rowViews.Count == 0)
        {
            Debug.LogError("[BossRankRewardPopup] Popup prefab or reward table is incomplete.", this);
            return false;
        }
        if (boundTable != null) boundTable.Changed -= HandleTableChanged;
        boundTable = table;
        close = onClose;
        Subscribe();
        closeButton.onClick.RemoveAllListeners();
        closeButton.onClick.AddListener(HandleClose);
        return Refresh();
    }

    void OnLocaleChanged(Locale locale) => Refresh();
    void HandleTableChanged() => Refresh();

    public bool Refresh()
    {
        var table = boundTable != null ? boundTable : rewardTable;
        if (table == null || rows == null || title == null || rowViews.Count == 0) return false;
        title.text = ProjectSLocalization.Runtime("boss.rewards_title");
        for (int index = 0; index < table.Tiers.Count; index++)
        {
            if (index >= rowViews.Count)
            {
                // Reuse the plain rank template; the first three medal rows are never cloned.
                var row = Instantiate(rowViews[Mathf.Min(3, rowViews.Count - 1)], rows);
                row.name = "RewardTier_" + (index + 1);
                rowViews.Add(row);
            }
            rowViews[index].gameObject.SetActive(true);
            if (!rowViews[index].Bind(table.Tiers[index])) return false;
        }
        for (int index = table.Tiers.Count; index < rowViews.Count; index++)
            rowViews[index].gameObject.SetActive(false);
        LayoutRebuilder.ForceRebuildLayoutImmediate(rows);
        return true;
    }

    void HandleClose() => close?.Invoke();
}
