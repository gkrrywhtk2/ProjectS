using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

// Presentation only: mail and energy purchases share Reward_Open. Never grants items.
public sealed class MailRewardOpenView : MonoBehaviour
{
    const float CardWidth = 200f;
    const float CardHeight = 214f;
    const float ColumnSpacing = 15f;
    const float RowSpacing = 65f;

    readonly List<ItemFrameData> cards = new();
    readonly List<RewardItemStack> rewards = new();
    readonly List<GameObject> originalCards = new();
    readonly List<bool> originalCardStates = new();

    Transform group;
    RectTransform content;
    GridLayoutGroup contentGrid;
    GridLayoutGroup originalGrid;
    RectMask2D mask;
    ScrollRect scroll;
    TMP_Text title;
    string originalTitle;
    bool originalGridEnabled;
    bool originalMaskEnabled;
    bool originalScrollEnabled;
    bool initialized;
    bool showingMail;
    UiAudioTicket rewardAudioTicket;

    void OnEnable()
    {
        if (!showingMail) return;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        RefreshText();
    }

    void OnDisable()
    {
        if (!showingMail) return;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        ClearCards();
        content.gameObject.SetActive(false);
        scroll.enabled = originalScrollEnabled;
        mask.enabled = originalMaskEnabled;
        originalGrid.enabled = originalGridEnabled;
        for (int index = 0; index < originalCards.Count; index++)
            if (originalCards[index] != null)
                originalCards[index].SetActive(originalCardStates[index]);
        originalCards.Clear();
        originalCardStates.Clear();
        if (title != null) title.text = originalTitle;
        showingMail = false;
    }

    public bool Show(IReadOnlyList<RewardItemStack> items, ItemFrameData itemFramePrefab,
        ProjectS.Audio.SoundId sound = ProjectS.Audio.SoundId.None, UiAudioTicket audioTicket = default)
    {
        if (items == null || items.Count == 0) return false;
        if (itemFramePrefab == null)
        {
            Debug.LogWarning("[Mailbox] Reward_Open requires an ItemFrameData prefab.", this);
            return false;
        }
        bool hasValidReward = false;
        foreach (RewardItemStack item in items)
            if (item.IsValid) { hasValidReward = true; break; }
        if (!hasValidReward || !Initialize()) return false;
        if (gameObject.activeSelf && !showingMail) return false;
        rewardAudioTicket = audioTicket.IsAssigned ? audioTicket : showingMail ? rewardAudioTicket : UiAudioFeedback.Begin();

        ClearCards();
        if (!showingMail)
        {
            originalCards.Clear();
            originalCardStates.Clear();
            for (int index = 0; index < group.childCount; index++)
            {
                GameObject child = group.GetChild(index).gameObject;
                if (child == content.gameObject) continue;
                originalCards.Add(child);
                originalCardStates.Add(child.activeSelf);
            }
            originalTitle = title != null ? title.text : string.Empty;
            originalGridEnabled = originalGrid.enabled;
            originalMaskEnabled = mask.enabled;
            originalScrollEnabled = scroll.enabled;
            for (int index = 0; index < originalCards.Count; index++)
                if (originalCards[index] != null) originalCards[index].SetActive(false);
        }
        originalGrid.enabled = false;
        content.gameObject.SetActive(true);
        scroll.enabled = true;
        mask.enabled = true;
        for (int index = 0; index < items.Count; index++)
        {
            RewardItemStack reward = items[index];
            if (!reward.IsValid) continue;

            ItemFrameData frame = Instantiate(itemFramePrefab, content, false);
            frame.Bind(reward);
            rewards.Add(reward);
            cards.Add(frame);
            frame.gameObject.SetActive(true);
        }

        int columns = Mathf.Min(3, rewards.Count);
        int rows = Mathf.CeilToInt(rewards.Count / (float)columns);
        contentGrid.constraintCount = columns;
        Rect viewportRect = ((RectTransform)group).rect;
        content.sizeDelta = new Vector2(
            Mathf.Max(viewportRect.width, columns * CardWidth + (columns - 1) * ColumnSpacing),
            Mathf.Max(viewportRect.height, rows * CardHeight + (rows - 1) * RowSpacing));

        showingMail = true;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        RefreshText();
        foreach (ItemFrameData card in cards)
            if (card != null) card.PlayShowAnimation("Play", true);
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = 1f;
        UiAudioFeedback.Present(sound == ProjectS.Audio.SoundId.None ? UiAudioFeedback.RewardCue(items) : sound, rewardAudioTicket);
        return true;
    }

    bool Initialize()
    {
        if (initialized) return true;
        group = transform.Find("MiddlePanel/Group_List");
        if (group == null)
        {
            Debug.LogWarning("[Mailbox] Reward_Open is missing MiddlePanel/Group_List.", this);
            return false;
        }

        title = transform.Find("Text_Title")?.GetComponent<TMP_Text>();
        originalGrid = group.GetComponent<GridLayoutGroup>();
        if (originalGrid == null) return false;

        RectTransform viewport = (RectTransform)group;
        mask = group.GetComponent<RectMask2D>();
        if (mask == null)
        {
            mask = group.gameObject.AddComponent<RectMask2D>();
            mask.enabled = false;
        }
        scroll = group.GetComponent<ScrollRect>();
        if (scroll == null)
        {
            scroll = group.gameObject.AddComponent<ScrollRect>();
            scroll.enabled = false;
        }
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;

        GameObject contentObject = new("MailReward_Content", typeof(RectTransform));
        content = (RectTransform)contentObject.transform;
        content.SetParent(group, false);
        content.anchorMin = content.anchorMax = new Vector2(0.5f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        contentGrid = contentObject.AddComponent<GridLayoutGroup>();
        contentGrid.cellSize = new Vector2(CardWidth, CardHeight);
        contentGrid.spacing = new Vector2(ColumnSpacing, RowSpacing);
        contentGrid.childAlignment = TextAnchor.MiddleCenter;
        contentGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        scroll.content = content;
        content.gameObject.SetActive(false);
        initialized = true;
        return true;
    }

    void ClearCards()
    {
        foreach (ItemFrameData card in cards)
        {
            if (card == null) continue;
            card.gameObject.SetActive(false);
            Destroy(card.gameObject);
        }
        cards.Clear();
        rewards.Clear();
    }

    void OnLocaleChanged(Locale _) => RefreshText();

    void RefreshText()
    {
        if (title != null && rewards.Count > 0)
            title.text = MailUI.Localized("mail.reward_received", "Rewards received");
    }
}
