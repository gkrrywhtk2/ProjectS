using System;
using System.Collections.Generic;
using UnityEngine;

public enum RuneGrade
{
    Grade1 = 1,
    Grade2 = 2,
    Grade3 = 3,
    Grade4 = 4,
    Grade5 = 5,
    Grade6 = 6
}

public enum RuneEffectType
{
    AttackFlat,
    AttackSpeedFlat,
    CriticalChanceFlat,
    CriticalDamageFlat,
    AttackPercent,
    AttackSpeedPercent,
    CriticalChancePercent,
    CriticalDamagePercent,
    AllSkillDamagePercent,
    SkillDamagePercent,
    EndGameGoldRewardMultiplier,
    EndGameExpRewardMultiplier
}

[Serializable]
public struct RuneEffect
{
    [SerializeField] private RuneEffectType effectType;
    [SerializeField, Min(0f)] private float value;
    [SerializeField, Min(0)] private int skillId;

    public RuneEffectType EffectType => effectType;
    public float Value => value;
    public int SkillId => skillId;
}

[CreateAssetMenu(fileName = "RuneData", menuName = "ProjectS/Rune/Rune Data")]
public class RuneData : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string runeId;
    [SerializeField] private string runeName;
    [TextArea]
    [SerializeField] private string description;

    [Header("Grade")]
    [SerializeField] private RuneGrade grade;

    [Header("Visual")]
    [SerializeField] private Sprite icon_64;
    [SerializeField] private Sprite icon_128;
    [SerializeField] private Sprite icon_256;
    [SerializeField] private Sprite icon_512;
    [SerializeField] private Sprite icon_Ori;

    [Header("Effects")]
    [SerializeField] private List<RuneEffect> effects = new();

    [Header("Economy")]
    [SerializeField, Min(0)] private int sellPrice;

    public string RuneId => runeId;
    public string RuneName => runeName;
    public string Description => description;
    public RuneGrade Grade => grade;
    public Sprite Icon_64 => icon_64;
    public Sprite Icon_128 => icon_128;
    public Sprite Icon_256 => icon_256;
    public Sprite Icon_512 => icon_512;
    public Sprite Icon_Ori => icon_Ori;
    public IReadOnlyList<RuneEffect> Effects => effects;
    public int SellPrice => sellPrice;

    void OnValidate()
    {
        sellPrice = Mathf.Max(0, sellPrice);

        if (effects == null)
        {
            effects = new List<RuneEffect>();
        }
    }
}
