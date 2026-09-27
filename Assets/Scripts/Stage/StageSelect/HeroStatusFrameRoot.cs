using TMPro;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class HeroStatusFrameRoot : MonoBehaviour
{
    [Header("References")]
    public HeroHome_HeroCard heroCard;
    public RuneSlot_Heros[] runeSlot_Heros;
    public TMP_Text CP_Text;//전투력

    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private CPManager cpManager;
    [SerializeField, HideInInspector] private SkillManager skillManager;
    [SerializeField, HideInInspector] private SkillProgressManager skillProgressManager;
    [SerializeField, HideInInspector] private GlobalStat globalStat;
    public Button leftButton;
    public Button rightButton;
    public RuneInfo_HeroDetail runeInfo;

    [Header("Progression")]
    [SerializeField, Min(1)] private int maxHeroLevel = 20;
    [SerializeField, Min(1)] private int expPerLevel = 100;

    [Header("Combat Power")]
    [SerializeField, HideInInspector] private HeroCombatPowerFormulaSettings combatPowerFormula = new HeroCombatPowerFormulaSettings();

    string displayedHeroId;
    int selectedRuneInfoSlotIndex = -1;

    void OnEnable()
    {
        CacheReferences();
        BindNavigationButtons();
        BindCPManager();

        if (runeManager != null)
        {
            runeManager.RuneEquipmentChanged += HandleRuneEquipmentChanged;
        }

        HideRuneInfo();
        Refresh();
    }

    void OnDisable()
    {
        UnbindNavigationButtons();
        UnbindCPManager();

        if (runeManager != null)
        {
            runeManager.RuneEquipmentChanged -= HandleRuneEquipmentChanged;
        }
    }

    public void Refresh()
    {
        CacheReferences();

        HeroData[] heroDataCollection = heroManager != null ? heroManager.HeroDataSO : null;
        List<HeroData> ownedHeroes = GetOwnedHeroes(heroDataCollection);
        RefreshNavigationButtons(ownedHeroes.Count);

        HeroData selectedHeroData = GetSelectedOwnedHero(ownedHeroes);
        if (selectedHeroData == null)
        {
            Clear();
            return;
        }

        HeroProgressData heroProgressData = GetHeroProgress(heroDataCollection, selectedHeroData.HeroId);
        if (!string.Equals(displayedHeroId, selectedHeroData.HeroId, System.StringComparison.Ordinal))
        {
            displayedHeroId = selectedHeroData.HeroId;
            HideRuneInfo();
        }

        RefreshHeroCard(selectedHeroData, heroProgressData);
        RefreshRuneSlots(selectedHeroData.HeroId, heroProgressData);
        RefreshCombatPower(selectedHeroData);
    }

    void RefreshHeroCard(HeroData heroData, HeroProgressData heroProgressData)
    {
        if (heroCard == null || heroData == null)
        {
            return;
        }

        heroCard.Init(
            heroData,
            heroProgressData,
            GetMaxExp(heroProgressData),
            maxHeroLevel,
            null);
    }

    void RefreshRuneSlots(string heroId, HeroProgressData heroProgressData)
    {
        if (runeSlot_Heros == null)
        {
            return;
        }

        int heroLevel = heroProgressData != null ? Mathf.Max(1, heroProgressData.level) : 1;
        int count = Mathf.Min(runeSlot_Heros.Length, RuneManager.MaxRuneSlotCount);
        for (int slotIndex = 0; slotIndex < count; slotIndex++)
        {
            RuneSlot_Heros slot = runeSlot_Heros[slotIndex];
            if (slot == null)
            {
                continue;
            }

            slot.slotIndex = slotIndex;
            bool isUnlocked = runeManager != null && runeManager.IsSlotUnlocked(heroLevel, slotIndex);
            RuneData equippedRune = runeManager != null
                ? runeManager.GetEquippedRune(heroId, slotIndex)
                : null;

            slot.Refresh(equippedRune, isUnlocked, OpenRuneInfo);
            RefreshVisibleRuneInfo(slotIndex, equippedRune, isUnlocked);
        }

        for (int slotIndex = count; slotIndex < runeSlot_Heros.Length; slotIndex++)
        {
            RuneSlot_Heros slot = runeSlot_Heros[slotIndex];
            if (slot != null)
            {
                slot.Refresh(null, false);
            }
        }

        if (selectedRuneInfoSlotIndex >= count)
        {
            HideRuneInfo();
        }
    }

    void RefreshCombatPower()
    {
        HeroData selectedHeroData = heroManager != null ? heroManager.GetSelectedHeroData() : null;
        RefreshCombatPower(selectedHeroData);
    }

    void RefreshCombatPower(HeroData heroData)
    {
        if (CP_Text == null)
        {
            return;
        }

        int combatPower = cpManager != null && heroData != null
            ? cpManager.GetCombatPowerValue(heroData)
            : 0;
        CP_Text.text = combatPower.ToString();
    }

    void ShowPreviousHero()
    {
        ChangeSelectedHero(-1);
    }

    void ShowNextHero()
    {
        ChangeSelectedHero(1);
    }

    void ChangeSelectedHero(int direction)
    {
        CacheReferences();

        HeroData[] heroDataCollection = heroManager != null ? heroManager.HeroDataSO : null;
        List<HeroData> ownedHeroes = GetOwnedHeroes(heroDataCollection);
        if (ownedHeroes.Count == 0)
        {
            Refresh();
            return;
        }

        HeroData selectedHeroData = GetSelectedOwnedHero(ownedHeroes);
        int currentIndex = selectedHeroData != null ? ownedHeroes.IndexOf(selectedHeroData) : 0;
        int nextIndex = WrapIndex(currentIndex + direction, ownedHeroes.Count);
        HeroData nextHeroData = ownedHeroes[nextIndex];
        if (nextHeroData == null || string.IsNullOrWhiteSpace(nextHeroData.HeroId))
        {
            Refresh();
            return;
        }

        if (heroProgressManager != null && !heroProgressManager.TryEquip(heroDataCollection, nextHeroData.HeroId))
        {
            Refresh();
            return;
        }

        HeroProgressData nextProgressData = GetHeroProgress(heroDataCollection, nextHeroData.HeroId);
        if (heroManager != null && heroManager.TrySetSelectedHeroId(nextHeroData.HeroId, false))
        {
            heroManager.ApplySelectedHeroData(nextProgressData);
        }

        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes);
        Refresh();
    }

    List<HeroData> GetOwnedHeroes(HeroData[] heroDataCollection)
    {
        List<HeroData> ownedHeroes = new();
        if (heroProgressManager == null || heroDataCollection == null)
        {
            return ownedHeroes;
        }

        UserHeroCollectionData userHeroCollectionData = heroProgressManager.EnsureLoaded(heroDataCollection);
        Dictionary<string, HeroProgressData> progressByHeroId = BuildProgressLookup(userHeroCollectionData);
        for (int index = 0; index < heroDataCollection.Length; index++)
        {
            HeroData heroData = heroDataCollection[index];
            if (heroData == null || string.IsNullOrWhiteSpace(heroData.HeroId))
            {
                continue;
            }

            if (progressByHeroId.TryGetValue(heroData.HeroId, out HeroProgressData progressData)
                && progressData != null
                && progressData.isOwned)
            {
                ownedHeroes.Add(heroData);
            }
        }

        return ownedHeroes;
    }

    HeroData GetSelectedOwnedHero(List<HeroData> ownedHeroes)
    {
        if (ownedHeroes == null || ownedHeroes.Count == 0)
        {
            return null;
        }

        HeroData selectedHeroData = heroManager != null ? heroManager.GetSelectedHeroData() : null;
        if (selectedHeroData != null)
        {
            for (int index = 0; index < ownedHeroes.Count; index++)
            {
                HeroData ownedHero = ownedHeroes[index];
                if (ownedHero != null && string.Equals(ownedHero.HeroId, selectedHeroData.HeroId, System.StringComparison.Ordinal))
                {
                    return ownedHero;
                }
            }
        }

        HeroData firstOwnedHero = ownedHeroes[0];
        if (firstOwnedHero != null && heroManager != null)
        {
            HeroData[] heroDataCollection = heroManager.HeroDataSO;
            if (heroProgressManager != null && heroProgressManager.TryEquip(heroDataCollection, firstOwnedHero.HeroId))
            {
                PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Heroes);
            }

            heroManager.TrySetSelectedHeroId(firstOwnedHero.HeroId, true);
        }

        return firstOwnedHero;
    }

    Dictionary<string, HeroProgressData> BuildProgressLookup(UserHeroCollectionData data)
    {
        Dictionary<string, HeroProgressData> lookup = new();
        if (data?.heroes == null)
        {
            return lookup;
        }

        foreach (HeroProgressData heroProgressData in data.heroes)
        {
            if (heroProgressData == null || string.IsNullOrWhiteSpace(heroProgressData.heroId))
            {
                continue;
            }

            lookup[heroProgressData.heroId] = heroProgressData;
        }

        return lookup;
    }

    HeroProgressData GetHeroProgress(HeroData[] heroDataCollection, string heroId)
    {
        if (heroProgressManager == null || heroDataCollection == null || string.IsNullOrWhiteSpace(heroId))
        {
            return null;
        }

        return heroProgressManager.GetProgress(heroDataCollection, heroId);
    }

    int GetMaxExp(HeroProgressData heroProgressData)
    {
        int level = heroProgressData != null ? Mathf.Max(1, heroProgressData.level) : 1;
        return Mathf.Max(1, level * expPerLevel);
    }

    void Clear()
    {
        displayedHeroId = null;
        HideRuneInfo();

        if (CP_Text != null)
        {
            CP_Text.text = "0";
        }

        if (runeSlot_Heros == null)
        {
            return;
        }

        foreach (RuneSlot_Heros slot in runeSlot_Heros)
        {
            if (slot != null)
            {
                slot.Refresh(null, false);
            }
        }
    }

    public void OpenRuneInfo(RuneSlot_Heros slot)
    {
        if (slot == null || !slot.HasRune || runeInfo == null)
        {
            return;
        }

        selectedRuneInfoSlotIndex = slot.slotIndex;
        if (!runeInfo.gameObject.activeSelf)
        {
            runeInfo.gameObject.SetActive(true);
        }

        runeInfo.Refresh(slot.EquippedRune);
    }

    public void HideRuneInfo()
    {
        selectedRuneInfoSlotIndex = -1;
        if (runeInfo == null)
        {
            return;
        }

        runeInfo.Refresh(null);
        runeInfo.gameObject.SetActive(false);
    }

    void RefreshVisibleRuneInfo(int slotIndex, RuneData equippedRune, bool isUnlocked)
    {
        if (slotIndex != selectedRuneInfoSlotIndex)
        {
            return;
        }

        if (!isUnlocked || equippedRune == null)
        {
            HideRuneInfo();
            return;
        }

        if (runeInfo != null)
        {
            runeInfo.Refresh(equippedRune);
        }
    }

    void BindCPManager()
    {
        if (cpManager == null)
        {
            return;
        }

        cpManager.CombatPowerChanged -= RefreshCombatPower;
        cpManager.CombatPowerChanged += RefreshCombatPower;
    }

    void UnbindCPManager()
    {
        if (cpManager != null)
        {
            cpManager.CombatPowerChanged -= RefreshCombatPower;
        }
    }

    void BindNavigationButtons()
    {
        if (leftButton != null)
        {
            leftButton.onClick.RemoveListener(ShowPreviousHero);
            leftButton.onClick.AddListener(ShowPreviousHero);
        }

        if (rightButton != null)
        {
            rightButton.onClick.RemoveListener(ShowNextHero);
            rightButton.onClick.AddListener(ShowNextHero);
        }
    }

    void UnbindNavigationButtons()
    {
        if (leftButton != null)
        {
            leftButton.onClick.RemoveListener(ShowPreviousHero);
        }

        if (rightButton != null)
        {
            rightButton.onClick.RemoveListener(ShowNextHero);
        }
    }

    void RefreshNavigationButtons(int ownedHeroCount)
    {
        bool canChangeHero = ownedHeroCount > 1;
        SetNavigationButton(leftButton, canChangeHero);
        SetNavigationButton(rightButton, canChangeHero);
    }

    static void SetNavigationButton(Button button, bool isActive)
    {
        if (button == null)
        {
            return;
        }

        button.gameObject.SetActive(isActive);
        button.interactable = isActive;
    }

    static int WrapIndex(int index, int count)
    {
        if (count <= 0)
        {
            return 0;
        }

        int wrappedIndex = index % count;
        return wrappedIndex < 0 ? wrappedIndex + count : wrappedIndex;
    }

    void HandleRuneEquipmentChanged(string heroId)
    {
        HeroData selectedHeroData = heroManager != null ? heroManager.GetSelectedHeroData() : null;
        if (selectedHeroData == null || string.Equals(selectedHeroData.HeroId, heroId, System.StringComparison.Ordinal))
        {
            Refresh();
        }
    }

    void CacheReferences()
    {
        bool createdCPManager = false;

        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }

        if (heroProgressManager == null)
        {
            heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        }

        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }

        if (cpManager == null)
        {
            cpManager = FindFirstObjectByType<CPManager>(FindObjectsInactive.Include);
        }

        if (cpManager == null && heroManager != null)
        {
            cpManager = heroManager.GetComponent<CPManager>();
            if (cpManager == null)
            {
                cpManager = heroManager.gameObject.AddComponent<CPManager>();
                createdCPManager = true;
            }
        }

        if (cpManager != null)
        {
            if (createdCPManager)
            {
                cpManager.SetFormulaSettings(combatPowerFormula);
            }

            cpManager.CacheReferences();
        }
    }
}
