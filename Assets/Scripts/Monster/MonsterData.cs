using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "MonsterData", menuName = "ProjectS/Monster/Monster Data")]
public class MonsterData : ScriptableObject
{
    public enum MoveSpeedGrade
    {
        VeryLow = -1,
        Low,
        Middle,
        High,
        VeryHigh
    }

    public enum AttackPowerGrade
    {
        Low,
        Middle,
        High
    }

    public enum AttackSpeedGrade
    {
        Low,
        Middle,
        High
    }

    public enum AttackType
    {
        Melee,
        Ranged
    }

    public enum HealthBarType
    {
        None,
        Top
    }

    [Header("Profile")]
    [SerializeField] private string monsterId;
    [SerializeField] private string monsterName;
    [TextArea]
    [SerializeField] private string description;
    [SerializeField] private TraitLocalizationEntry localizedName;
    [SerializeField] private TraitLocalizationEntry localizedDescription;
    [SerializeField] private Sprite profileImage;

    [Header("Stats")]
    [FormerlySerializedAs("maxHealth")]
    [SerializeField] private float baseHealth = 10f;
    [SerializeField] private float expReward = 1f;
    [SerializeField] private HealthBarType healthBarType = HealthBarType.None;
    [FormerlySerializedAs("movespeed")]
    [SerializeField] private MoveSpeedGrade moveSpeedGrade = MoveSpeedGrade.Middle;
    [SerializeField] private AttackPowerGrade attackPowerGrade = AttackPowerGrade.Middle;
    [SerializeField] private AttackSpeedGrade attackSpeedGrade = AttackSpeedGrade.Middle;
    [SerializeField] private MonsterMovement.MovementType movementType = MonsterMovement.MovementType.Straight;
    [SerializeField] private AttackType attackType = AttackType.Melee;
    [SerializeField, Min(0f)] private float attackRangeDistance = 1f;

    [Header("Zigzag Movement")]
    [SerializeField, Min(0f)] private float zigzagAmplitude = 1.5f;
    [SerializeField, Min(0f)] private float zigzagFrequency = 3f;

    [Header("Ranged Attack")]
    [SerializeField] private GameObject monsterBulletPrefab;
    [SerializeField, Min(0f)] private float monsterBulletSpeed = 5f;
    [SerializeField, Min(0.01f)] private float monsterBulletLifeTime = 3f;
    [SerializeField] private Vector2 monsterBulletSpawnOffset = Vector2.zero;

    [Header("Visual")]
    [SerializeField] private Vector3 monsterScale = Vector3.one;
    [SerializeField] private RuntimeAnimatorController animatorController;

    [Header("Death Effect")]
    [SerializeField] private GameObject deadEffectPrefab;
    [SerializeField] private Vector3 deadEffectScale = Vector3.one;

    [Header("Status Effects")]
    [SerializeField] private List<MonsterStatusEffectRule> statusEffectRules = new();

    [Header("Traits")]
    [SerializeField] private List<MonsterTraitSO> traits = new();

    public string MonsterId => monsterId;
    public string MonsterName => GetLocalizedString(localizedName, monsterName);
    public string Description => GetLocalizedString(localizedDescription, description);
    public TraitLocalizationEntry LocalizedName => localizedName;
    public TraitLocalizationEntry LocalizedDescription => localizedDescription;
    public Sprite ProfileImage => profileImage;
    public float BaseHealth => baseHealth;
    public float ExpReward => expReward;
    public HealthBarType MonsterHealthBarType => healthBarType == HealthBarType.None
        ? HealthBarType.None
        : HealthBarType.Top;
    public MoveSpeedGrade MoveSpeed => moveSpeedGrade;
    public float MoveSpeedValue => MonsterStatValueTable.GetMoveSpeed(moveSpeedGrade);
    public AttackPowerGrade AttackPower => attackPowerGrade;
    public float AttackPowerValue => MonsterStatValueTable.GetAttackPower(attackPowerGrade);
    public AttackSpeedGrade AttackSpeed => attackSpeedGrade;
    public float AttackIntervalSeconds => MonsterStatValueTable.GetAttackSpeed(attackSpeedGrade);
    public float AttackSpeedValue => AttackIntervalSeconds;
    public MonsterMovement.MovementType MovementType => movementType;
    public float ZigzagAmplitude => zigzagAmplitude;
    public float ZigzagFrequency => zigzagFrequency;
    public AttackType MonsterAttackType => attackType;
    public float AttackRangeDistance => attackRangeDistance;
    public GameObject MonsterBulletPrefab => monsterBulletPrefab;
    public float MonsterBulletSpeed => monsterBulletSpeed;
    public float MonsterBulletLifeTime => monsterBulletLifeTime;
    public Vector2 MonsterBulletSpawnOffset => monsterBulletSpawnOffset;
    public Vector3 MonsterScale => monsterScale;
    public RuntimeAnimatorController AnimatorController => animatorController;
    public GameObject DeadEffectPrefab => deadEffectPrefab;
    public Vector3 DeadEffectScale => deadEffectScale;
    public IReadOnlyList<MonsterStatusEffectRule> StatusEffectRules => statusEffectRules;
    public IReadOnlyList<MonsterTraitSO> Traits => traits;

    private void OnEnable()
    {
        ValidateStatusEffectRules();
    }

    private void OnValidate()
    {
        baseHealth = Mathf.Max(0f, baseHealth);
        expReward = Mathf.Max(0f, expReward);
        if (healthBarType != HealthBarType.None && healthBarType != HealthBarType.Top)
        {
            healthBarType = HealthBarType.Top;
        }

        attackRangeDistance = Mathf.Max(0f, attackRangeDistance);
        zigzagAmplitude = Mathf.Max(0f, zigzagAmplitude);
        zigzagFrequency = Mathf.Max(0f, zigzagFrequency);
        monsterBulletSpeed = Mathf.Max(0f, monsterBulletSpeed);
        monsterBulletLifeTime = Mathf.Max(0.01f, monsterBulletLifeTime);
        monsterScale.x = Mathf.Max(0.01f, monsterScale.x);
        monsterScale.y = Mathf.Max(0.01f, monsterScale.y);
        monsterScale.z = Mathf.Max(0.01f, monsterScale.z);
        ValidateStatusEffectRules();
    }

    private void ValidateStatusEffectRules()
    {
        statusEffectRules ??= new();
        MonsterStatusEffectProfile.EnsureDefaultRules(statusEffectRules);
        for (int i = 0; i < statusEffectRules.Count; i++)
        {
            statusEffectRules[i]?.Validate();
        }
    }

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
