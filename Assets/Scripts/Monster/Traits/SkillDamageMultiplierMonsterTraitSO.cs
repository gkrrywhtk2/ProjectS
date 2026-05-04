using UnityEngine;

[CreateAssetMenu(
    fileName = "SkillDamageMultiplierMonsterTrait",
    menuName = "ProjectS/Monster/Traits/Skill Damage Multiplier")]
public class SkillDamageMultiplierMonsterTraitSO : MonsterTraitSO
{
    [SerializeField, Min(0)] private int targetSkillId;
    [SerializeField, Min(0f)] private float damageMultiplier = 1f;

    public int TargetSkillId => targetSkillId;
    public float DamageMultiplier => damageMultiplier;

    public override int ModifyIncomingDamage(
        Monster_Health monster,
        DamageContext damageContext,
        int currentDamage)
    {
        if (damageContext.SkillId != targetSkillId)
        {
            return currentDamage;
        }

        return Mathf.Max(0, Mathf.RoundToInt(currentDamage * damageMultiplier));
    }
}
