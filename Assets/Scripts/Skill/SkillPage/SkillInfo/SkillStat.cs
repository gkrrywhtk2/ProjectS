using TMPro;
using UnityEngine;

public class SkillStat : MonoBehaviour
{
   [SerializeField] private CanvasGroup canvasGroup;
   public TMP_Text statName;
   public TMP_Text statValue;

   public void Refresh(string localizedName, string localizedValue)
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
    }

   public void Hide()
    {
        gameObject.SetActive(true);
        SetAlpha(0f);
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
