using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SkillInfo_Milestone : MonoBehaviour
{
   public TMP_Text lvIndex;
   public TMP_Text desc;
   public Image lockImage;

   public void Refresh(SkillMilestoneDefinition milestone, int currentLevel, string localizedDescription)
    {
        if (milestone == null)
        {
            gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(true);

        bool isUnlocked = currentLevel >= milestone.UnlockLevel;

        if (lvIndex != null)
        {
            lvIndex.text = milestone.UnlockLevel.ToString();
        }

        if (desc != null)
        {
            desc.text = localizedDescription;
        }

        if (lockImage != null)
        {
            lockImage.gameObject.SetActive(!isUnlocked);
        }
    }
}
