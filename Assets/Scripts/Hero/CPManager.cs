using System;
using System.Collections.Generic;
using UnityEngine;

public class CPManager : MonoBehaviour
{
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private GlobalStat globalStat;
    [SerializeField] private BoxProgressManager boxProgressManager;

    [Header("Combat Power")]
    [SerializeField] private HeroCombatPowerFormulaSettings combatPowerFormula = new HeroCombatPowerFormulaSettings();

    RuneManager subscribedRuneManager;
    GlobalStat subscribedGlobalStat;
    BoxProgressManager subscribedBoxProgressManager;

    public event Action CombatPowerChanged;

    void OnEnable()
    {
        CacheReferences();
    }

    void OnDisable()
    {
        UnsubscribeChangeEvents();
    }

    public int GetCombatPowerValue(HeroData heroData)
    {
        return GetCombatPower(heroData).TotalPower;
    }

    public int GetHighestCombatPowerValue()
    {
        CacheReferences();

        int highestCombatPower = 0;
        HeroData[] heroDataCollection = heroManager != null ? heroManager.HeroDataSO : null;
        if (heroDataCollection == null)
        {
            return highestCombatPower;
        }

        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData == null)
            {
                continue;
            }

            // The catalog also contains locked heroes for previews. Only account-owned
            // heroes can contribute to the profile/lobby maximum or icon milestones.
            HeroProgressData progress = GetHeroProgress(heroDataCollection, heroData.HeroId);
            if (progress == null || !progress.isOwned) continue;

            highestCombatPower = Mathf.Max(highestCombatPower, GetCombatPowerValue(heroData));
        }

        return highestCombatPower;
    }

    public void SetFormulaSettings(HeroCombatPowerFormulaSettings formulaSettings)
    {
        if (formulaSettings == null)
        {
            return;
        }

        combatPowerFormula = formulaSettings;
        NotifyCombatPowerChanged();
    }

    public HeroCombatPowerBreakdown GetSelectedHeroCombatPower()
    {
        CacheReferences();
        HeroData selectedHeroData = heroManager != null ? heroManager.GetSelectedHeroData() : null;
        return GetCombatPower(selectedHeroData);
    }

    public HeroCombatPowerBreakdown GetCombatPower(HeroData heroData)
    {
        if (heroData == null)
        {
            return default;
        }

        CacheReferences();

        HeroData[] heroDataCollection = heroManager != null ? heroManager.HeroDataSO : null;
        HeroProgressData heroProgressData = GetHeroProgress(heroDataCollection, heroData.HeroId);
        IReadOnlyList<RuneData> equippedRunes = GetEquippedRunes(heroDataCollection, heroData.HeroId);
        IReadOnlyList<SkillDefinitionSO> skillDefinitions = GetSkillDefinitionsSnapshot();
        UserSkillCollectionData skillCollectionData = skillProgressManager != null
            ? skillProgressManager.EnsureLoaded(skillDefinitions)
            : null;

        return HeroCombatPowerCalculator.Calculate(
            heroData,
            heroProgressData,
            equippedRunes,
            globalStat,
            skillDefinitions,
            skillCollectionData,
            boxProgressManager,
            combatPowerFormula);
    }

    public void NotifyCombatPowerChanged()
    {
        CombatPowerChanged?.Invoke();
        ProfileIconUnlockProgressNotifier.Notify(ProfileIconUnlockType.HighestCombatPower);
    }

    public void CacheReferences()
    {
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

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillProgressManager == null)
        {
            skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        }

        if (globalStat == null)
        {
            globalStat = FindFirstObjectByType<GlobalStat>();
        }

        if (boxProgressManager == null)
        {
            boxProgressManager = FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
        }

        if (boxProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(BoxProgressManager));
            boxProgressManager = managerObject.AddComponent<BoxProgressManager>();
        }

        SubscribeChangeEvents();
    }

    void SubscribeChangeEvents()
    {
        if (runeManager != subscribedRuneManager)
        {
            if (subscribedRuneManager != null)
            {
                subscribedRuneManager.RuneEquipmentChanged -= HandleRuneEquipmentChanged;
            }

            subscribedRuneManager = runeManager;
            if (subscribedRuneManager != null)
            {
                subscribedRuneManager.RuneEquipmentChanged += HandleRuneEquipmentChanged;
            }
        }

        if (globalStat != subscribedGlobalStat)
        {
            if (subscribedGlobalStat != null)
            {
                subscribedGlobalStat.StatusChanged -= HandleGlobalStatusChanged;
            }

            subscribedGlobalStat = globalStat;
            if (subscribedGlobalStat != null)
            {
                subscribedGlobalStat.StatusChanged += HandleGlobalStatusChanged;
            }
        }

        if (boxProgressManager != subscribedBoxProgressManager)
        {
            if (subscribedBoxProgressManager != null)
            {
                subscribedBoxProgressManager.ProgressChanged -= HandleBoxProgressChanged;
            }

            subscribedBoxProgressManager = boxProgressManager;
            if (subscribedBoxProgressManager != null)
            {
                subscribedBoxProgressManager.ProgressChanged += HandleBoxProgressChanged;
            }
        }
    }

    void UnsubscribeChangeEvents()
    {
        if (subscribedRuneManager != null)
        {
            subscribedRuneManager.RuneEquipmentChanged -= HandleRuneEquipmentChanged;
            subscribedRuneManager = null;
        }

        if (subscribedGlobalStat != null)
        {
            subscribedGlobalStat.StatusChanged -= HandleGlobalStatusChanged;
            subscribedGlobalStat = null;
        }

        if (subscribedBoxProgressManager != null)
        {
            subscribedBoxProgressManager.ProgressChanged -= HandleBoxProgressChanged;
            subscribedBoxProgressManager = null;
        }
    }

    HeroProgressData GetHeroProgress(HeroData[] heroDataCollection, string heroId)
    {
        if (heroProgressManager == null || heroDataCollection == null || string.IsNullOrWhiteSpace(heroId))
        {
            return null;
        }

        return heroProgressManager.GetProgress(heroDataCollection, heroId);
    }

    IReadOnlyList<RuneData> GetEquippedRunes(HeroData[] heroDataCollection, string heroId)
    {
        if (runeManager == null || string.IsNullOrWhiteSpace(heroId))
        {
            return Array.Empty<RuneData>();
        }

        runeManager.EnsureHeroRuneData(heroDataCollection);
        return runeManager.GetEquippedRunes(heroId);
    }

    IReadOnlyList<SkillDefinitionSO> GetSkillDefinitionsSnapshot()
    {
        if (skillManager == null)
        {
            return Array.Empty<SkillDefinitionSO>();
        }

        return new List<SkillDefinitionSO>(skillManager.GetSkillDefinitions());
    }

    void HandleRuneEquipmentChanged(string heroId)
    {
        NotifyCombatPowerChanged();
    }

    void HandleGlobalStatusChanged()
    {
        NotifyCombatPowerChanged();
    }

    void HandleBoxProgressChanged(BoxProgressManager manager)
    {
        NotifyCombatPowerChanged();
    }
}
