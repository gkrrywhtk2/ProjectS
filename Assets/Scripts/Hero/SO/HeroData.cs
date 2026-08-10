using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Settings;

[Serializable]
public struct HeroStartingSkillState
{
    [SerializeField, Min(0)] private int skillId;

    public int SkillId => skillId;
}

[CreateAssetMenu(fileName = "HeroData", menuName = "ProjectS/Hero/Hero Data")]
public class HeroData : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string heroId;
    [SerializeField] private TraitLocalizationEntry localizedName;

    [Header("Core Stats")]
    [SerializeField] private int baseAttackPower = 1;
    [SerializeField] private float attackSpeed = 100f;
    [SerializeField, Range(0f, 100f)] private float criticalChance = 0f;
    [SerializeField] private float criticalDamage = 150f;
    public int price;
    public enum Rank
    {
        Normal,
        Rare,
        Epic,
        Legend
    }
    public Rank rank;
    
    [Header("Visual")]
    [SerializeField] private RuntimeAnimatorController RAC;
    [SerializeField] private Sprite cardImage;
    [SerializeField, Min(0f)] private float cardImageWidth;
    [SerializeField, Min(0f)] private float cardImageHeight;

    [Header("Starting Skills")]
    [SerializeField] private HeroStartingSkillState[] startingSkills;

    public string HeroId => heroId;
    public string HeroName => GetLocalizedString(localizedName, string.IsNullOrWhiteSpace(heroId) ? name : heroId);
    public TraitLocalizationEntry LocalizedName => localizedName;
    public int BaseAttackPower => Mathf.Max(0, baseAttackPower);

    // 100 means normal speed, 110 means 10% faster cooldowns.
    public float AttackSpeed => Mathf.Max(0f, attackSpeed);

    // 0~100 percent.
    public float CriticalChance => Mathf.Clamp(criticalChance, 0f, 100f);

    // 150 means 1.5x damage.
    public float CriticalDamage => Mathf.Max(0f, criticalDamage);
    public Sprite CardImage => cardImage;
    public float CardImageWidth => Mathf.Max(0f, cardImageWidth);
    public float CardImageHeight => Mathf.Max(0f, cardImageHeight);
    public RuntimeAnimatorController AnimatorController => RAC;
    public IReadOnlyList<HeroStartingSkillState> StartingSkills => startingSkills;

    static string GetLocalizedString(TraitLocalizationEntry entry, string fallback)
    {
        if (string.IsNullOrWhiteSpace(entry.TableKey) || string.IsNullOrWhiteSpace(entry.Key))
        {
            return fallback;
        }

        try
        {
            string localized = LocalizationSettings.StringDatabase.GetLocalizedString(entry.TableKey, entry.Key);
            return string.IsNullOrEmpty(localized) ? fallback : localized;
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
