using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct TraitNodeRequirement
{
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level;

    public int TraitId => traitId;
    public int Level => level;
}

[CreateAssetMenu(
    fileName = "NormalBulletTraitLevelEffect",
    menuName = "Skill/Normal Bullet/Trait Level Effect")]
public class NormalBulletTraitLevelEffectSO : ScriptableObject
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private int fireCountBonus;
    [SerializeField] private int penetrationPlus;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float CooldownReductionPercent => cooldownReductionPercent;
    public int FireCountBonus => fireCountBonus;
    public int PenetrationPlus => penetrationPlus;

    // One asset represents one upgrade node, such as trait 0 level 2.
    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        fireCountBonus = Mathf.Max(0, fireCountBonus);

        if (requirements == null)
        {
            requirements = new List<TraitNodeRequirement>();
        }
    }
}
