using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "EnhancementCircleTraitLevelEffect",
    menuName = "Skill/Enhancement Circle/Trait Level Effect")]
public class EnhancementCircleTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float durationBonus;
    [SerializeField] private float criticalDamageBonusPercent;
    [SerializeField] private float criticalChanceBonusPercent;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float DurationBonus => durationBonus;
    public float CriticalDamageBonusPercent => criticalDamageBonusPercent;
    public float CriticalChanceBonusPercent => criticalChanceBonusPercent;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        attackPowerBonusPercent = Mathf.Max(0f, attackPowerBonusPercent);
        durationBonus = Mathf.Max(0f, durationBonus);
        criticalDamageBonusPercent = Mathf.Max(0f, criticalDamageBonusPercent);
        criticalChanceBonusPercent = Mathf.Max(0f, criticalChanceBonusPercent);

        if (requirements == null)
        {
            requirements = new List<TraitNodeRequirement>();
        }
    }
}
