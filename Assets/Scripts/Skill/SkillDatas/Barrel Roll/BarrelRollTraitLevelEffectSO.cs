using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(
    fileName = "BarrelRollTraitLevelEffect",
    menuName = "Skill/Barrel Roll/Trait Level Effect")]
public class BarrelRollTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float contactDamageBonusPercent;
    [SerializeField] private float explosionDamageBonusPercent;
    [SerializeField] private float stickyDurationBonus;
    [SerializeField, FormerlySerializedAs("slowSpeedReductionPercent")] private float stickySpeedReductionBonusPercent;
    [SerializeField] private bool enableManualDetonation;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float ContactDamageBonusPercent => contactDamageBonusPercent;
    public float ExplosionDamageBonusPercent => explosionDamageBonusPercent;
    public float StickyDurationBonus => stickyDurationBonus;
    public float StickySpeedReductionBonusPercent => stickySpeedReductionBonusPercent;
    public bool EnableManualDetonation => enableManualDetonation;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        contactDamageBonusPercent = Mathf.Max(0f, contactDamageBonusPercent);
        explosionDamageBonusPercent = Mathf.Max(0f, explosionDamageBonusPercent);
        stickyDurationBonus = Mathf.Max(0f, stickyDurationBonus);
        stickySpeedReductionBonusPercent = Mathf.Max(0f, stickySpeedReductionBonusPercent);
        requirements ??= new();
    }
}
