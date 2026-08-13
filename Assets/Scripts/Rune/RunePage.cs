using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine;
using UnityEngine.UI;

public class RunePage : MonoBehaviour
{
    enum RuneInventorySortMode
    {
        EffectType,
        GradeDescending
    }

    const string RuneTable = "Rune";
    const string SortTypeKey = "rune.sort.type";
    const string SortGradeKey = "rune.sort.grade";

    public RuneHeroIcon[] runeHeroIcon;
    public RuneSlot_Heros[] runeSlot_Heros;

    [SerializeField] private HeroManager heroManager;
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField] private RuneInfo_Inven runeInfo_Inven;
    [SerializeField] private RuneInfo_Inven runeInfo_InvenPrefab;
    [SerializeField] private RuneFusionPage runeFusionPage;
    [SerializeField, Min(1)] private int maxHeroLevel = 10;

    string focusedHeroId;

    public string FocusedHeroId => focusedHeroId;

    //inventory
    public RunePageInvenSlot[] runePageInvenSlots;
    public Button sortButton;
    public TMP_Text sortButton_Text;

    RuneInventorySortMode currentInventorySortMode = RuneInventorySortMode.EffectType;
    bool isRefreshingInventorySlots;


    void Awake()
    {
        EnsureReferences();
        BindSortButton();
    }

    void OnEnable()
    {
        EnsureReferences();
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        SubscribeRuneInventoryChanged();
        currentInventorySortMode = RuneInventorySortMode.EffectType;
        RunePageRefresh();
    }

    void OnDisable()
    {
        CloseRuneInfoInven();
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
        UnsubscribeRuneInventoryChanged();
    }

    public void RunePageRefresh()
    {
        EnsureReferences();

        if (heroManager == null || heroManager.HeroDataSO == null || runeHeroIcon == null)
        {
            Debug.LogWarning("[RunePage] Missing references for rune hero icon refresh.", this);
            return;
        }

        HeroData[] heroDataCollection = heroManager.HeroDataSO;
        runeManager?.EnsureHeroRuneData(heroDataCollection);

        UserHeroCollectionData userHeroCollectionData = heroProgressManager.EnsureLoaded(heroDataCollection);

        Dictionary<string, HeroProgressData> progressByHeroId = BuildProgressLookup(userHeroCollectionData);
        EnsureFocusedHeroId(heroDataCollection, progressByHeroId);

        int count = Mathf.Min(runeHeroIcon.Length, heroDataCollection.Length);
        for (int index = 0; index < count; index++)
        {
            RuneHeroIcon icon = runeHeroIcon[index];
            HeroData heroData = heroDataCollection[index];
            if (icon == null || heroData == null)
            {
                continue;
            }

            if (!icon.gameObject.activeSelf)
            {
                icon.gameObject.SetActive(true);
            }

            progressByHeroId.TryGetValue(heroData.HeroId, out HeroProgressData progressData);
            bool isFocused = string.Equals(focusedHeroId, heroData.HeroId, StringComparison.Ordinal);
            icon.Init(heroData, progressData, maxHeroLevel, isFocused, FocusHero);
        }

        for (int index = count; index < runeHeroIcon.Length; index++)
        {
            if (runeHeroIcon[index] != null)
            {
                runeHeroIcon[index].gameObject.SetActive(false);
            }
        }

        RefreshFocusedHeroRuneSlots(progressByHeroId);
        RefreshInventorySlots();
    }

    public void FocusHero(string heroId)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return;
        }

        focusedHeroId = heroId;
        RefreshFocusState();
        RefreshFocusedHeroRuneSlots();
    }

    void RefreshFocusState()
    {
        if (runeHeroIcon == null)
        {
            return;
        }

        foreach (RuneHeroIcon icon in runeHeroIcon)
        {
            if (icon == null)
            {
                continue;
            }

            bool isFocused = string.Equals(icon.HeroId, focusedHeroId, StringComparison.Ordinal);
            icon.SetFocused(isFocused);
        }
    }

    void EnsureReferences()
    {
        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }

        if (heroProgressManager == null)
        {
            heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        }

        if (heroProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(HeroProgressManager));
            heroProgressManager = managerObject.AddComponent<HeroProgressManager>();
        }

        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }

        if (runeInfo_Inven == null)
        {
            runeInfo_Inven = FindFirstObjectByType<RuneInfo_Inven>(FindObjectsInactive.Include);
        }

        if (runeFusionPage == null)
        {
            runeFusionPage = FindFirstObjectByType<RuneFusionPage>(FindObjectsInactive.Include);
        }
    }

    void SubscribeRuneInventoryChanged()
    {
        if (runeManager == null)
        {
            return;
        }

        runeManager.RuneInventoryChanged -= HandleRuneInventoryChanged;
        runeManager.RuneInventoryChanged += HandleRuneInventoryChanged;
    }

    void UnsubscribeRuneInventoryChanged()
    {
        if (runeManager != null)
        {
            runeManager.RuneInventoryChanged -= HandleRuneInventoryChanged;
        }
    }

    void HandleRuneInventoryChanged()
    {
        if (!isActiveAndEnabled || isRefreshingInventorySlots)
        {
            return;
        }

        RefreshInventorySlots();
    }

    void RefreshInventorySlots()
    {
        if (runePageInvenSlots == null || runeManager == null)
        {
            return;
        }

        if (isRefreshingInventorySlots)
        {
            return;
        }

        isRefreshingInventorySlots = true;
        try
        {
            ApplyCurrentInventorySort();
            RefreshSortButtonText();

            List<RuneInventoryStackData> visibleRuneStacks = runeManager.GetInventoryRuneStacks();
            for (int index = 0; index < runePageInvenSlots.Length; index++)
            {
                RunePageInvenSlot slot = runePageInvenSlots[index];
                if (slot == null)
                {
                    continue;
                }

                slot.slotIndex = index;
                RuneInventoryStackData stack = index < visibleRuneStacks.Count ? visibleRuneStacks[index] : null;
                OwnedRuneData ownedRuneData = stack != null ? stack.representativeRune : null;
                int runeCount = stack != null ? stack.count : 0;
                slot.Refresh(
                    ownedRuneData,
                    runeCount,
                    true,
                    false,
                    (clickedSlot, clickedRuneData) => OpenRuneInfoForInventorySlot(clickedSlot, clickedRuneData));
            }
        }
        finally
        {
            isRefreshingInventorySlots = false;
        }
    }

    public void SortInventoryByGradeDescending()
    {
        if (runeManager == null)
        {
            EnsureReferences();
        }

        currentInventorySortMode = RuneInventorySortMode.GradeDescending;
        RefreshInventorySlots();
    }

    public void SortInventoryByEffectType()
    {
        if (runeManager == null)
        {
            EnsureReferences();
        }

        currentInventorySortMode = RuneInventorySortMode.EffectType;
        RefreshInventorySlots();
    }

    public void ToggleInventorySort()
    {
        if (currentInventorySortMode == RuneInventorySortMode.EffectType)
        {
            SortInventoryByGradeDescending();
            return;
        }

        SortInventoryByEffectType();
    }

    public void OpenRuneFusionPage()
    {
        if (runeManager == null || runeFusionPage == null)
        {
            EnsureReferences();
        }

        if (runeFusionPage == null)
        {
            return;
        }

        if (!runeFusionPage.gameObject.activeSelf)
        {
            runeFusionPage.gameObject.SetActive(true);
        }

        runeFusionPage.Open(runeManager, this);
    }

    void ApplyCurrentInventorySort()
    {
        if (runeManager == null)
        {
            return;
        }

        if (currentInventorySortMode == RuneInventorySortMode.GradeDescending)
        {
            runeManager.SortInventoryByGradeDescending();
            return;
        }

        runeManager.SortInventoryByEffectType();
    }

    void BindSortButton()
    {
        if (sortButton == null)
        {
            return;
        }

        sortButton.onClick.RemoveListener(ToggleInventorySort);
        sortButton.onClick.AddListener(ToggleInventorySort);
        RefreshSortButtonText();
    }

    void RefreshSortButtonText()
    {
        if (sortButton_Text == null)
        {
            return;
        }

        sortButton_Text.text = currentInventorySortMode == RuneInventorySortMode.GradeDescending
            ? GetLocalizedString(SortGradeKey, "Grade")
            : GetLocalizedString(SortTypeKey, "Type");
    }

    void HandleLocaleChanged(Locale locale)
    {
        RefreshSortButtonText();
    }

    static string GetLocalizedString(string key, string fallback)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return fallback;
        }

        try
        {
            string localized = LocalizationSettings.StringDatabase.GetLocalizedString(RuneTable, key);
            return string.IsNullOrEmpty(localized) ? fallback : localized;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    void EnsureFocusedHeroId(HeroData[] heroDataCollection, Dictionary<string, HeroProgressData> progressByHeroId)
    {
        if (HasOwnedHero(heroDataCollection, progressByHeroId, focusedHeroId))
        {
            return;
        }

        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData == null || string.IsNullOrWhiteSpace(heroData.HeroId))
            {
                continue;
            }

            if (progressByHeroId.TryGetValue(heroData.HeroId, out HeroProgressData progressData) && progressData != null && progressData.isOwned)
            {
                focusedHeroId = heroData.HeroId;
                return;
            }
        }

        focusedHeroId = string.Empty;
    }

    void RefreshFocusedHeroRuneSlots()
    {
        if (heroManager == null || heroManager.HeroDataSO == null)
        {
            return;
        }

        UserHeroCollectionData userHeroCollectionData = heroProgressManager.EnsureLoaded(heroManager.HeroDataSO);
        RefreshFocusedHeroRuneSlots(BuildProgressLookup(userHeroCollectionData));
    }

    void RefreshFocusedHeroRuneSlots(Dictionary<string, HeroProgressData> progressByHeroId)
    {
        if (runeSlot_Heros == null || runeManager == null || string.IsNullOrWhiteSpace(focusedHeroId))
        {
            ClearRuneSlots();
            return;
        }

        int heroLevel = GetFocusedHeroLevel(progressByHeroId);
        int count = Mathf.Min(runeSlot_Heros.Length, RuneManager.MaxRuneSlotCount);
        for (int index = 0; index < count; index++)
        {
            RuneSlot_Heros slot = runeSlot_Heros[index];
            if (slot == null)
            {
                continue;
            }

            int slotIndex = index;
            slot.slotIndex = slotIndex;
            bool isUnlocked = runeManager.IsSlotUnlocked(heroLevel, slotIndex);
            RuneData equippedRune = runeManager.GetEquippedRune(focusedHeroId, slotIndex);
            slot.Refresh(equippedRune, isUnlocked, OpenRuneInfoForHeroSlot);
        }
    }

    void ClearRuneSlots()
    {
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

    int GetFocusedHeroLevel(Dictionary<string, HeroProgressData> progressByHeroId)
    {
        if (progressByHeroId != null && progressByHeroId.TryGetValue(focusedHeroId, out HeroProgressData progressData) && progressData != null)
        {
            return Mathf.Max(1, progressData.level);
        }

        return 1;
    }

    bool HasOwnedHero(HeroData[] heroDataCollection, Dictionary<string, HeroProgressData> progressByHeroId, string heroId)
    {
        if (!HasHero(heroDataCollection, heroId) || progressByHeroId == null)
        {
            return false;
        }

        return progressByHeroId.TryGetValue(heroId, out HeroProgressData progressData) && progressData != null && progressData.isOwned;
    }

    bool HasHero(HeroData[] heroDataCollection, string heroId)
    {
        if (heroDataCollection == null || string.IsNullOrWhiteSpace(heroId))
        {
            return false;
        }

        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData != null && string.Equals(heroData.HeroId, heroId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    Dictionary<string, HeroProgressData> BuildProgressLookup(UserHeroCollectionData data)
    {
        Dictionary<string, HeroProgressData> lookup = new();

        if (data == null || data.heroes == null)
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

    public void OpenRuneInfoForInventorySlot(RunePageInvenSlot slot)
    {
        OpenRuneInfoForInventorySlot(slot, slot != null ? slot.OwnedRuneData : null);
    }

    void OpenRuneInfoForInventorySlot(RunePageInvenSlot slot, OwnedRuneData ownedRuneData)
    {
        if (slot == null || !slot.HasRune || string.IsNullOrWhiteSpace(focusedHeroId))
        {
            return;
        }

        if (ownedRuneData == null || ownedRuneData.runeData == null || string.IsNullOrWhiteSpace(ownedRuneData.ownedRuneId))
        {
            return;
        }

        RuneInfo_Inven info = EnsureRuneInfoInven();
        if (info == null)
        {
            return;
        }

        info.OpenForEquip(
            runeManager,
            this,
            ownedRuneData,
            focusedHeroId,
            GetFocusedHeroLevel());
    }

    public void OpenRuneInfoForHeroSlot(RuneSlot_Heros slot)
    {
        if (slot == null || !slot.HasRune || string.IsNullOrWhiteSpace(focusedHeroId))
        {
            return;
        }

        RuneInfo_Inven info = EnsureRuneInfoInven();
        if (info == null)
        {
            return;
        }

        info.OpenForUnequip(
            runeManager,
            this,
            slot.EquippedRune,
            focusedHeroId,
            slot.slotIndex);
    }

    public void CloseRuneInfoInven()
    {
        if (runeInfo_Inven != null)
        {
            runeInfo_Inven.Close();
        }
    }

    RuneInfo_Inven EnsureRuneInfoInven()
    {
        if (runeInfo_Inven != null)
        {
            return runeInfo_Inven;
        }

        if (runeInfo_InvenPrefab != null)
        {
            runeInfo_Inven = Instantiate(runeInfo_InvenPrefab, transform);
            return runeInfo_Inven;
        }

        runeInfo_Inven = FindFirstObjectByType<RuneInfo_Inven>(FindObjectsInactive.Include);
        return runeInfo_Inven;
    }

    int GetFocusedHeroLevel()
    {
        if (heroManager == null || heroManager.HeroDataSO == null)
        {
            return 1;
        }

        UserHeroCollectionData userHeroCollectionData = heroProgressManager.EnsureLoaded(heroManager.HeroDataSO);
        return GetFocusedHeroLevel(BuildProgressLookup(userHeroCollectionData));
    }
}
