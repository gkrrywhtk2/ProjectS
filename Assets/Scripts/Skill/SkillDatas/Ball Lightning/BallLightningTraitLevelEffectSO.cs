using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "BallLightningTraitLevelEffect",
    menuName = "Skill/Ball Lightning/Trait Level Effect")]
public class BallLightningTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private int penetrationBonus;
    [SerializeField, Range(0f, 100f)] private float paralysisChanceBonusPercent;
    [SerializeField] private float paralysisDurationBonus;
    [SerializeField] private bool enablePlazmaBall;
    [SerializeField] private float plazmaBallLifeTimeBonus;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public int PenetrationBonus => penetrationBonus;
    public float ParalysisChanceBonusPercent => paralysisChanceBonusPercent;
    public float ParalysisDurationBonus => paralysisDurationBonus;
    public bool EnablePlazmaBall => enablePlazmaBall;
    public float PlazmaBallLifeTimeBonus => plazmaBallLifeTimeBonus;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        penetrationBonus = Mathf.Max(0, penetrationBonus);
        paralysisChanceBonusPercent = Mathf.Clamp(paralysisChanceBonusPercent, 0f, 100f);
        paralysisDurationBonus = Mathf.Max(0f, paralysisDurationBonus);
        plazmaBallLifeTimeBonus = Mathf.Max(0f, plazmaBallLifeTimeBonus);
        requirements ??= new();
    }
}
