using TMPro;
using UnityEngine;

public class SkillStat : MonoBehaviour
{
   [SerializeField] private CanvasGroup canvasGroup;
   public TMP_Text statName;
   public TMP_Text statValue;
   public TMP_Text statValue_Next;

   public void Refresh(string localizedName, string localizedValue, string localizedNextValue = null)
    {
        gameObject.SetActive(true);
        SetAlpha(1f);

        if (statName != null)
        {
            statName.text = localizedName;
        }

        if (statValue != null)
        {
            statValue.text = localizedValue;
        }

        if (statValue_Next != null)
        {
            bool hasNextValue = !string.IsNullOrEmpty(localizedNextValue);
            statValue_Next.gameObject.SetActive(hasNextValue);
            statValue_Next.text = hasNextValue ? localizedNextValue : string.Empty;
        }
    }

   public void Hide()
    {
        gameObject.SetActive(true);
        SetAlpha(0f);

        if (statValue_Next != null)
        {
            statValue_Next.gameObject.SetActive(false);
            statValue_Next.text = string.Empty;
        }
    }

   void SetAlpha(float alpha)
    {
        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }

        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        canvasGroup.alpha = Mathf.Clamp01(alpha);
        canvasGroup.interactable = alpha > 0f;
        canvasGroup.blocksRaycasts = alpha > 0f;
    }
}
