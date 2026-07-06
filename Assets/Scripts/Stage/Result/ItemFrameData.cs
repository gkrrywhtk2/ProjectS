using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ItemFrameData : MonoBehaviour
{
    public Animator showAnim;
    public Image bg;
    public Image _light;
    public Image border;
    public Image itemIcon;
    public TMP_Text count;

    [SerializeField] private ItemReward_Popup itemRewardPopup;

    RewardItemData currentRewardItem;

    public void SetItemRewardPopup(ItemReward_Popup popup)
    {
        itemRewardPopup = popup;
    }

    public void Bind(RewardItemStack reward)
    {
        Bind(reward.Item, reward.Count);
    }

    public void Bind(RewardItemData rewardItem, int rewardCount)
    {
        if (rewardItem == null)
        {
            gameObject.SetActive(false);
            return;
        }

        currentRewardItem = rewardItem;
        ApplyVisual(rewardItem);

        if (count != null)
        {
            count.text = Mathf.Max(0, rewardCount).ToString();
            count.gameObject.SetActive(true);
        }
    }

    public void BindIconOnly(RewardItemData rewardItem)
    {
        if (rewardItem == null)
        {
            return;
        }

        currentRewardItem = rewardItem;
        ApplyVisual(rewardItem);

        if (count != null)
        {
            count.text = string.Empty;
            count.gameObject.SetActive(false);
        }
    }

    public void PlayShowAnimation(string triggerName)
    {
        PlayShowAnimation(triggerName, false);
    }

    public void PlayShowAnimation(string triggerName, bool useUnscaledTime)
    {
        if (showAnim == null)
        {
            return;
        }

        if (useUnscaledTime)
        {
            showAnim.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        if (!string.IsNullOrWhiteSpace(triggerName))
        {
            showAnim.ResetTrigger(triggerName);
            showAnim.SetTrigger(triggerName);
            return;
        }

        showAnim.Play(0, 0, 0f);
    }

    void ApplyVisual(RewardItemData rewardItem)
    {
        ApplyColor(bg, rewardItem.Bg);
        ApplyColor(_light, rewardItem.Light);
        ApplyColor(border, rewardItem.Border);
        ApplySprite(itemIcon, rewardItem.Icon);
    }

    public void OpenRewardPopup()
    {
        CacheItemRewardPopup();

        if (currentRewardItem == null || itemRewardPopup == null)
        {
            return;
        }

        itemRewardPopup.Open(currentRewardItem);
    }

    void CacheItemRewardPopup()
    {
        if (itemRewardPopup != null)
        {
            return;
        }

        ItemReward_Popup[] popups = Resources.FindObjectsOfTypeAll<ItemReward_Popup>();
        foreach (ItemReward_Popup popup in popups)
        {
            if (popup == null || !popup.gameObject.scene.IsValid())
            {
                continue;
            }

            itemRewardPopup = popup;
            return;
        }
    }

    static void ApplyColor(Image target, Color color)
    {
        if (target == null)
        {
            return;
        }

        target.color = color;
    }

    static void ApplySprite(Image target, Sprite sprite)
    {
        if (target == null || sprite == null)
        {
            return;
        }

        target.sprite = sprite;
    }
}
