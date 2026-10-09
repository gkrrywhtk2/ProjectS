using UnityEngine;
using UnityEngine.UI;

public static class MailRewardIconView
{
    const float SkillFrameVisualSize = 106f;

    public static void Apply(Image icon, RewardItemData reward, SkillFrame_s skillFramePrefab)
    {
        if (icon == null) return;

        SkillFrame_s frame = icon.GetComponentInChildren<SkillFrame_s>(true);
        if (reward != null && reward.ItemType == RewardItemType.SkillPiece
            && reward.SkillDefinition != null && skillFramePrefab != null)
        {
            if (frame == null)
            {
                frame = Object.Instantiate(skillFramePrefab, icon.rectTransform);
                frame.gameObject.name = "MailSkillFrame";
                RectTransform frameRect = (RectTransform)frame.transform;
                frameRect.anchorMin = frameRect.anchorMax = new Vector2(0.5f, 0.5f);
                // SkillFrame_s draws its occupied artwork around its top-left
                // anchor, as it does inside the existing result item frame.
                frameRect.pivot = new Vector2(0f, 1f);
                frameRect.anchoredPosition = Vector2.zero;
                float width = icon.rectTransform.rect.width;
                float height = icon.rectTransform.rect.height;
                float available = Mathf.Min(
                    width > 0f ? width : Mathf.Abs(icon.rectTransform.sizeDelta.x),
                    height > 0f ? height : Mathf.Abs(icon.rectTransform.sizeDelta.y));
                float scale = available > 0f ? Mathf.Min(1f, available / SkillFrameVisualSize) : 1f;
                frameRect.localScale = Vector3.one * scale;
                foreach (Graphic graphic in frame.GetComponentsInChildren<Graphic>(true))
                    graphic.raycastTarget = false;
            }
            icon.enabled = false;
            frame.gameObject.SetActive(true);
            frame.Refresh(reward.SkillDefinition);
            return;
        }

        if (frame != null) frame.gameObject.SetActive(false);
        icon.sprite = MailUI.RewardIcon(reward);
        icon.enabled = icon.sprite != null;
        icon.preserveAspect = true;
    }
}
