using UnityEngine;

public class RuneInfo_Inven : MonoBehaviour
{
    public RuneInfo_HeroDetail runeInfo_HeroDetail;
    public RuneInfo_Inven_EquipModule equipModule;
    public RuneInfo_SellModule sellModule;

    void Awake()
    {
        EnsureReferences();
    }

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

        EnsureReferences();
        RuneData runeData = ownedRuneData != null ? ownedRuneData.runeData : null;
        runeInfo_HeroDetail?.Refresh(runeData);
        equipModule?.InitEquip(runeManager, runePage, heroId, heroLevel, ownedRuneData);
        sellModule?.Init(runeManager, runePage, ownedRuneData);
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

        EnsureReferences();
        runeInfo_HeroDetail?.Refresh(runeData);
        equipModule?.InitUnequip(runeManager, runePage, heroId, slotIndex);
        sellModule?.Clear();
    }

    public void Close()
    {
        sellModule?.Clear();
        gameObject.SetActive(false);
    }

    void EnsureReferences()
    {
        if (runeInfo_HeroDetail == null)
        {
            runeInfo_HeroDetail = GetComponent<RuneInfo_HeroDetail>();
        }

        if (equipModule == null)
        {
            equipModule = GetComponent<RuneInfo_Inven_EquipModule>();
        }

        if (sellModule == null)
        {
            sellModule = GetComponent<RuneInfo_SellModule>();
        }
    }
}
