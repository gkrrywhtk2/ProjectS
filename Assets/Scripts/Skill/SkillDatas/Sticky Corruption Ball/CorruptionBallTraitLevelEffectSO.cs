using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "CorruptionBallTraitLevelEffect",
    menuName = "Skill/Sticky Corruption Ball/Trait Level Effect")]
public class CorruptionBallTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private float sizeBonusPercent;
    [SerializeField] private bool enablePoison;
    [SerializeField] private float poisonDamageBonusPercent;
    [SerializeField] private float poisonDurationBonus;
    [SerializeField] private float nerveToxinDamageBonusPercent;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float CooldownReductionPercent => cooldownReductionPercent;
    public float SizeBonusPercent => sizeBonusPercent;
    public bool EnablePoison => enablePoison;
    public float PoisonDamageBonusPercent => poisonDamageBonusPercent;
    public float PoisonDurationBonus => poisonDurationBonus;
    public float NerveToxinDamageBonusPercent => nerveToxinDamageBonusPercent;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        cooldownReductionPercent = Mathf.Max(0f, cooldownReductionPercent);
        sizeBonusPercent = Mathf.Max(0f, sizeBonusPercent);
        poisonDamageBonusPercent = Mathf.Max(0f, poisonDamageBonusPercent);
        poisonDurationBonus = Mathf.Max(0f, poisonDurationBonus);
        nerveToxinDamageBonusPercent = Mathf.Max(0f, nerveToxinDamageBonusPercent);
        requirements ??= new();
    }
}
