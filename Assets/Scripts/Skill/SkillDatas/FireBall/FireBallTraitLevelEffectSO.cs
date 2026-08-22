using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(
    fileName = "FireBallTraitLevelEffect",
    menuName = "Skill/Fire Ball/Trait Level Effect")]
public class FireBallTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField, Min(0)] private int fireCountBonus;
    [FormerlySerializedAs("explosionRadiusBonus")]
    [SerializeField, Min(0f)] private float explosionRadiusBonusPercent;
    [SerializeField] private bool canApplyBurn;
    [SerializeField, Min(0f)] private float burnDamageBonusPercent;
    [SerializeField] private string appliedPermanentFlagKey;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public int FireCountBonus => fireCountBonus;
    public float ExplosionRadiusBonusPercent => explosionRadiusBonusPercent;
    public bool CanApplyBurn => canApplyBurn;
    public float BurnDamageBonusPercent => burnDamageBonusPercent;
    public string AppliedPermanentFlagKey => appliedPermanentFlagKey;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        fireCountBonus = Mathf.Max(0, fireCountBonus);
        explosionRadiusBonusPercent = Mathf.Max(0f, explosionRadiusBonusPercent);
        burnDamageBonusPercent = Mathf.Max(0f, burnDamageBonusPercent);
        requirements ??= new();
    }
}
