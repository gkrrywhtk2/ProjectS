using UnityEngine;

[CreateAssetMenu(
    fileName = "ShurikenImmuneMonsterTrait",
    menuName = "ProjectS/Monster/Traits/Shuriken Immune")]
public class ShurikenImmuneMonsterTraitSO : MonsterTraitSO
{
    private const int ShurikenSkillId = 0;

    public override int ModifyIncomingDamage(
        Monster_Health monster,
        DamageContext damageContext,
        int currentDamage)
    {
        return damageContext.SkillId == ShurikenSkillId ? 1 : currentDamage;
    }
}
