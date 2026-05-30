using UnityEngine;

public class RuneInfo_Inven : MonoBehaviour
{
    public RuneInfo_HeroDetail runeInfo_HeroDetail;
    public RuneInfo_Inven_EquipModule equipModule;

    public void OpenForEquip(
        RuneManager runeManager,
        RunePage runePage,
        OwnedRuneData ownedRuneData,
        string heroId,
        int heroLevel)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        RuneData runeData = ownedRuneData != null ? ownedRuneData.runeData : null;
        runeInfo_HeroDetail?.Refresh(runeData);
        equipModule?.InitEquip(runeManager, runePage, heroId, heroLevel, ownedRuneData);
    }

    public void OpenForUnequip(
        RuneManager runeManager,
        RunePage runePage,
        RuneData runeData,
        string heroId,
        int slotIndex)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        runeInfo_HeroDetail?.Refresh(runeData);
        equipModule?.InitUnequip(runeManager, runePage, heroId, slotIndex);
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }
}
