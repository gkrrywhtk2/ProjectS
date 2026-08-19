using UnityEngine;

[CreateAssetMenu(
    fileName = "WaterCannonVulnerableMonsterTrait",
    menuName = "ProjectS/Monster/Traits/WaterCannon Vulnerable")]
public class WaterCannonVulnerableMonsterTraitSO : MonsterTraitSO
{
    private const int WaterCannonSkillId = 6;

    [SerializeField, Min(0f)] private float damageMultiplier = 2f;

    public float DamageMultiplier => Mathf.Max(0f, damageMultiplier);

    public override int ModifyIncomingDamage(
        Monster_Health monster,
        DamageContext damageContext,
        int currentDamage)
    {
        if (damageContext.SkillId != WaterCannonSkillId)
        {
            return currentDamage;
        }

        return Mathf.Max(0, Mathf.RoundToInt(currentDamage * DamageMultiplier));
    }

    private void OnValidate()
    {
        damageMultiplier = Mathf.Max(0f, damageMultiplier);
    }
}
