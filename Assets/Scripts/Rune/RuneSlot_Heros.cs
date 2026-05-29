using UnityEngine;
using UnityEngine.UI;

public class RuneSlot_Heros : MonoBehaviour
{
    public int slotIndex;
    public Image runeImage;
    public GameObject lockImage;

    public void Refresh(RuneData equippedRune, bool isUnlocked)
    {
        if (lockImage != null)
        {
            lockImage.SetActive(!isUnlocked);
        }

        if (runeImage == null)
        {
            return;
        }

        bool hasRune = isUnlocked && equippedRune != null;
        runeImage.gameObject.SetActive(hasRune);

        if (hasRune)
        {
            runeImage.sprite = GetRuneIcon(equippedRune);
        }
    }

    Sprite GetRuneIcon(RuneData runeData)
    {
        if (runeData == null)
        {
            return null;
        }

        if (runeData.Icon_128 != null)
        {
            return runeData.Icon_128;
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
}
