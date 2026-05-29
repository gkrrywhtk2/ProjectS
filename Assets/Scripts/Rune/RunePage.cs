using System;
using System.Collections.Generic;
using UnityEngine;

public class RunePage : MonoBehaviour
{
    public RuneHeroIcon[] runeHeroIcon;
    public RuneSlot_Heros[] runeSlot_Heros;

    [SerializeField] private HeroManager heroManager;
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField, Min(1)] private int maxHeroLevel = 10;

    string focusedHeroId;

    public string FocusedHeroId => focusedHeroId;

    void Awake()
    {
        EnsureReferences();
    }

    void OnEnable()
    {
        RunePageRefresh();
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
            slot.Refresh(equippedRune, isUnlocked);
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
}
