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

        ApplyColor(bg, rewardItem.Bg);
        ApplyColor(_light, rewardItem.Light);
        ApplyColor(border, rewardItem.Border);
        ApplySprite(itemIcon, rewardItem.Icon);

        if (count != null)
        {
            count.text = Mathf.Max(0, rewardCount).ToString();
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
