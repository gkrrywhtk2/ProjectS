using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public class DailyQuest_ListFrame : MonoBehaviour
{
    public Image item_Icon;
    public TMP_Text item_Count;
    public TMP_Text item_Title;
    public TMP_Text slider_Text;
    public Slider quest_slider;
    public Button claim_Go;
    public TMP_Text claim_Go_Text;
    public Image dim;
    public Button item_Button;

    public Sprite sliderFill_Green;
    public Sprite sliderFill_Bule;

    public event Action<string> ClaimRequested;
    public event Action<string> NavigateRequested;

    private string boundQuestId;
    private DailyQuestDefinition boundQuest;
    private RewardItemData boundRewardItem;
    private ItemReward_Popup itemRewardPopup;
    public bool CanClaimReward => canClaimReward;
    private bool canClaimReward;
    private bool hasClaimListener;
    private bool hasItemButtonListener;

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        RefreshLocalizedText();
    }

    private void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    private void OnLocaleChanged(Locale _) => RefreshLocalizedText();

    private void RefreshLocalizedText()
    {
        if (boundQuest == null) return;
        if (item_Title != null)
        {
            item_Title.text = boundQuest.Title;
            item_Title.GetComponent<UiTextStyle>()?.Apply();
        }
        if (claim_Go_Text != null)
        {
            claim_Go_Text.text = canClaimReward ? RewardNotificationText.Get("claim") : RewardNotificationText.Get("go");
            claim_Go_Text.GetComponent<UiTextStyle>()?.Apply();
        }
    }

    public void Bind(DailyQuestDefinition quest, float progress, bool claimed)
    {
        if (quest == null)
        {
            gameObject.SetActive(false);
            return;
        }

        boundQuest = quest;
        boundQuestId = quest.QuestId;
        boundRewardItem = quest.RewardItem;
        EnsureClaimListener();
        EnsureItemButtonListener();

        if (item_Button != null)
        {
            item_Button.interactable = boundRewardItem != null;
        }

        float clampedProgress = Mathf.Clamp(progress, 0f, quest.TargetCount);
        bool isCompleted = clampedProgress >= quest.TargetCount;
        canClaimReward = isCompleted && !claimed && quest.HasReward
            && RewardAvailability.CanReceive(quest.RewardItem, quest.RewardCount);
        RewardRedDot.Bind(claim_Go != null ? claim_Go.transform : null, () => canClaimReward, 10);

        if (item_Icon != null)
        {
            Sprite rewardIcon = quest.RewardItem != null ? quest.RewardItem.Icon : null;
            Sprite displayIcon = rewardIcon != null ? rewardIcon : quest.Icon;
            item_Icon.sprite = displayIcon;
            item_Icon.enabled = displayIcon != null;
        }

        if (item_Count != null)
        {
            item_Count.text = quest.HasReward ? quest.RewardCount.ToString() : string.Empty;
        }

        if (quest_slider != null)
        {
            quest_slider.minValue = 0f;
            quest_slider.maxValue = quest.TargetCount;
            quest_slider.value = clampedProgress;
            quest_slider.interactable = false;

            Image fillImage = quest_slider.fillRect != null
                ? quest_slider.fillRect.GetComponent<Image>()
                : null;
            Sprite fillSprite = isCompleted ? sliderFill_Green : sliderFill_Bule;
            if (fillImage != null && fillSprite != null)
            {
                fillImage.sprite = fillSprite;
            }
        }

        if (slider_Text != null)
        {
            slider_Text.text = quest.ObjectiveType == DailyQuestObjectiveType.PlayTimeSeconds
                ? $"{FormatTime(clampedProgress)} / {FormatTime(quest.TargetCount)}"
                : $"{Mathf.FloorToInt(clampedProgress)} / {quest.TargetCount}";
        }

        if (claim_Go != null)
        {
            claim_Go.interactable = true;
        }

        RefreshLocalizedText();

        if (dim != null)
        {
            dim.gameObject.SetActive(claimed);

            Graphic[] completionOverlayGraphics = dim.GetComponentsInChildren<Graphic>(true);
            for (int index = 0; index < completionOverlayGraphics.Length; index++)
            {
                completionOverlayGraphics[index].raycastTarget = false;
            }
        }
    }

    private void EnsureClaimListener()
    {
        if (claim_Go == null || hasClaimListener)
        {
            return;
        }

        claim_Go.onClick.AddListener(HandleClaimClick);
        hasClaimListener = true;
    }

    private void EnsureItemButtonListener()
    {
        if (item_Button == null || hasItemButtonListener)
        {
            return;
        }

        item_Button.onClick.AddListener(OpenRewardInfo);
        hasItemButtonListener = true;
    }

    private void OnDestroy()
    {
        if (claim_Go != null && hasClaimListener)
        {
            claim_Go.onClick.RemoveListener(HandleClaimClick);
        }

        if (item_Button != null && hasItemButtonListener)
        {
            item_Button.onClick.RemoveListener(OpenRewardInfo);
        }
    }

    private void HandleClaimClick()
    {
        if (string.IsNullOrWhiteSpace(boundQuestId))
        {
            return;
        }

        if (canClaimReward)
        {
            ClaimRequested?.Invoke(boundQuestId);
            return;
        }

        NavigateRequested?.Invoke(boundQuestId);
    }

    private void OpenRewardInfo()
    {
        if (boundRewardItem == null)
        {
            return;
        }

        itemRewardPopup ??= FindFirstObjectByType<ItemReward_Popup>(FindObjectsInactive.Include);
        if (itemRewardPopup == null)
        {
            Debug.LogWarning("[DailyQuest_ListFrame] ItemReward_Popup was not found.", this);
            return;
        }

        itemRewardPopup.Open(boundRewardItem);
        itemRewardPopup.transform.SetAsLastSibling();
    }

    private static string FormatTime(float totalSeconds)
    {
        int seconds = Mathf.Max(0, Mathf.FloorToInt(totalSeconds));
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }
}
