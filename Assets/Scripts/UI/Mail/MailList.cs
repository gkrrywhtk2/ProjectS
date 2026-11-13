using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MailList : MonoBehaviour
{
    public Image basicFrame;
    public Image itemIcon;
    public TMP_Text itemCount;
    public Image itemCircleBackground;
    public TMP_Text itemName;
    public TMP_Text dayLeft;
    public Image dim;
    public Button adFree;
    public Button claim;

    public Color basicFrame_WhiteColor;
    public Color circleFrame_WhiteColor;

    public RemoteMail Mail { get; private set; }
    public RewardItemData RewardItem { get; private set; }

    bool busy;
    Action<RemoteMail> claimAction;
    Action<RewardItemData> rewardInfoAction;
    TMP_Text claimLabel;
    long lastRemainingDisplay = long.MinValue;

    public void Bind(
        RemoteMail mail, RewardItemData rewardItem, long serverNow,
        SkillFrame_s skillFramePrefab,
        Action<RemoteMail> onClaim,
        Action<RewardItemData> onRewardInfo)
    {
        Mail = mail;
        RewardItem = rewardItem;
        claimAction = onClaim;
        rewardInfoAction = onRewardInfo;
        busy = false;
        lastRemainingDisplay = long.MinValue;
        if (adFree != null) adFree.gameObject.SetActive(false);
        MailRewardIconView.Apply(itemIcon, rewardItem, skillFramePrefab);
        if (itemCount != null) itemCount.text = mail.quantity.ToString("N0", ProjectSLocalization.CultureFor());
        if (itemCircleBackground != null)
        {
            Button rewardInfoButton = itemCircleBackground.GetComponent<Button>();
            if (rewardInfoButton == null)
                rewardInfoButton = itemCircleBackground.gameObject.AddComponent<Button>();
            UiSoundEmitter.Bind(rewardInfoButton, ProjectS.Audio.SoundId.UiPopupOpen);
            rewardInfoButton.targetGraphic = itemCircleBackground;
            rewardInfoButton.transition = Selectable.Transition.None;
            rewardInfoButton.enabled = rewardItem != null;
            rewardInfoButton.onClick.RemoveAllListeners();
            rewardInfoButton.onClick.AddListener(() => rewardInfoAction?.Invoke(RewardItem));
        }
        if (claim != null)
        {
            claim.onClick.RemoveAllListeners();
            claim.onClick.AddListener(() => claimAction?.Invoke(Mail));
            claimLabel ??= claim.GetComponentInChildren<TMP_Text>(true);
        }
        if (TryGetComponent(out Button detailButton))
            detailButton.enabled = false;
        RefreshLocale(serverNow);
    }

    public void SetBusy(bool value, long serverNow)
    {
        busy = value;
        RefreshLocale(serverNow);
    }

    public void RefreshLocale(long serverNow)
    {
        if (Mail == null) return;
        if (itemCircleBackground != null)
            itemCircleBackground.color = circleFrame_WhiteColor;
        if (basicFrame != null)
            basicFrame.color = basicFrame_WhiteColor;
        if (dim != null)
        {
            dim.raycastTarget = false;
            dim.gameObject.SetActive(Mail.claimed);
        }
        if (adFree != null) adFree.gameObject.SetActive(false);
        if (claim != null) claim.gameObject.SetActive(!Mail.claimed);
        string language = MailUI.SelectedLanguage;
        if (itemName != null)
        {
            itemName.richText = false;
            string title = Mail.title?.Get(language);
            itemName.text = Mail.title == null ? Mail.itemId
                : !string.IsNullOrWhiteSpace(title) ? title
                : ProjectSLocalization.RuntimeForLocale("mail.default_title", language);
        }
        RefreshRemaining(serverNow, true);
        if (claimLabel != null && (Mail.claimed || RewardItem == null)) claimLabel.text = Mail.claimed
            ? MailUI.Localized("mail.claimed", "Claimed")
            : RewardItem == null
                ? MailUI.Localized("mail.update_required", "Update needed")
                : MailUI.Localized("mail.claim", "Claim");
    }

    public void RefreshRemaining(long serverNow, bool force = false)
    {
        if (Mail == null) return;

        long remaining = Math.Max(0, Mail.expiresAt - serverNow);
        long days = remaining >= 86400 ? (remaining + 86399) / 86400 : 0;
        long minutes = remaining / 60;
        long visibleMinutes = remaining > 0 && minutes == 0 ? 1 : minutes;
        long display = Mail.claimed ? long.MinValue : days > 0 ? -days : visibleMinutes;
        if (dayLeft != null && (force || display != lastRemainingDisplay))
        {
            if (Mail.claimed)
                dayLeft.text = MailUI.Localized("mail.claimed", "Claimed");
            else if (days > 0)
                dayLeft.text = string.Format(MailUI.Localized("mail.days_left", "{0}d left"), days);
            else
            {
                dayLeft.text = string.Format(
                    MailUI.Localized("mail.hours_minutes_left", "{0}h {1}m left"),
                    visibleMinutes / 60, visibleMinutes % 60);
            }
            lastRemainingDisplay = display;
        }

        bool canClaim = RewardAvailability.CanClaimMail(Mail, RewardItem, serverNow);
        if (claim != null) claim.interactable = !busy && BackendSession.State == BackendSessionState.Ready && canClaim;
        if (claimLabel != null && !Mail.claimed && RewardItem != null)
            claimLabel.text = Mail.expiresAt <= serverNow ? RewardNotificationText.Get("expired")
                : canClaim ? MailUI.Localized("mail.claim", "Claim")
                : RewardNotificationText.Get(RewardItem.ItemType == RewardItemType.Energe ? "energy" : "space");
    }
}
