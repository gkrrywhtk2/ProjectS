using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "TornadoTraitLevelEffect",
    menuName = "Skill/Tornado/Trait Level Effect")]
public class TornadoTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private int fireCountBonus;
    [SerializeField] private float lifeTimeBonus;
    [SerializeField] private float rangeBonusPercent;
    [SerializeField] private bool enableFireTornado;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public int FireCountBonus => fireCountBonus;
    public float LifeTimeBonus => lifeTimeBonus;
    public float RangeBonusPercent => rangeBonusPercent;
    public bool EnableFireTornado => enableFireTornado;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        fireCountBonus = Mathf.Max(0, fireCountBonus);
        lifeTimeBonus = Mathf.Max(0f, lifeTimeBonus);
        rangeBonusPercent = Mathf.Max(0f, rangeBonusPercent);

        if (requirements == null)
        {
            requirements = new List<TraitNodeRequirement>();
        }
    }
}
