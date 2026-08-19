using UnityEngine;

[CreateAssetMenu(
    fileName = "TornadoVulnerableMonsterTrait",
    menuName = "ProjectS/Monster/Traits/Tornado Vulnerable")]
public class TornadoVulnerableMonsterTraitSO : MonsterTraitSO
{
    private const int TornadoSkillId = 9;

    [SerializeField, Min(0f)] private float damageMultiplier = 2f;

    public float DamageMultiplier => Mathf.Max(0f, damageMultiplier);

    public override int ModifyIncomingDamage(
        Monster_Health monster,
        DamageContext damageContext,
        int currentDamage)
    {
        if (damageContext.SkillId != TornadoSkillId)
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
