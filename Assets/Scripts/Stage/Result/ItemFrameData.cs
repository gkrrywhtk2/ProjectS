using System.Collections.Generic;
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
    public SkillFrame_s skillframe_s;

    [SerializeField] private ItemReward_Popup itemRewardPopup;

    RewardItemData currentRewardItem;

    public void SetItemRewardPopup(ItemReward_Popup popup)
    {
        itemRewardPopup = popup;
    }

    public static void ClearDisplayedFrames(Transform root, List<ItemFrameData> trackedFrames)
    {
        HashSet<ItemFrameData> framesToRemove = new HashSet<ItemFrameData>(trackedFrames);

        // Runtime clones can outlive a script reload, which resets the tracking list.
        if (root != null)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                ItemFrameData frame = child.GetComponent<ItemFrameData>();
                if (frame != null && (child.gameObject.activeSelf || child.name.EndsWith("(Clone)")))
                {
                    framesToRemove.Add(frame);
                }
            }
        }

        foreach (ItemFrameData frame in framesToRemove)
        {
            if (frame == null)
            {
                continue;
            }

            frame.gameObject.SetActive(false);
            Destroy(frame.gameObject);
        }

        trackedFrames.Clear();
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
            count.GetComponent<UiTextStyle>()?.Apply();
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

        if (itemIcon != null)
        {
            RectTransform iconTransform = itemIcon.rectTransform;
            iconTransform.sizeDelta = rewardItem.PopupIconSize;
            iconTransform.anchoredPosition = rewardItem.PopupIconPosition;
        }

        if (rewardItem.ItemType == RewardItemType.SkillPiece && rewardItem.SkillDefinition != null)
        {
            ShowSkillIcon(rewardItem.SkillDefinition);
            return;
        }

        if (rewardItem.ItemType == RewardItemType.Rune && rewardItem.RuneData != null)
        {
            ShowItemIcon(GetRuneIcon(rewardItem.RuneData));
            return;
        }

        ShowItemIcon(rewardItem.Icon);
    }

    void ShowSkillIcon(SkillDefinitionSO skillDefinition)
    {
        CacheSkillFrame();
        SetActiveState(itemIcon, false);

        if (skillframe_s == null)
        {
            return;
        }

        skillframe_s.gameObject.SetActive(true);
        skillframe_s.Refresh(skillDefinition);
    }

    void ShowItemIcon(Sprite sprite)
    {
        SetActiveState(skillframe_s, false);
        SetActiveState(itemIcon, true);
        ApplySprite(itemIcon, sprite);
    }

    public void OpenRewardPopup()
    {
        CacheItemRewardPopup();

        if (currentRewardItem == null || itemRewardPopup == null)
        {
            return;
        }

        itemRewardPopup.Open(currentRewardItem);
        itemRewardPopup.transform.SetAsLastSibling();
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

    void CacheSkillFrame()
    {
        if (skillframe_s == null)
        {
            skillframe_s = GetComponentInChildren<SkillFrame_s>(true);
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

    static Sprite GetRuneIcon(RuneData runeData)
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

    static void SetActiveState(Component target, bool isActive)
    {
        if (target != null && target.gameObject.activeSelf != isActive)
        {
            target.gameObject.SetActive(isActive);
        }
    }
}
