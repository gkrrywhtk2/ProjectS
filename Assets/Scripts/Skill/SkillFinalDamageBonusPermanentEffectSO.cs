using UnityEngine;

[CreateAssetMenu(
    fileName = "SkillFinalDamageBonusPermanentEffect",
    menuName = "Skill/Permanent Effects/Final Damage Bonus")]
public class SkillFinalDamageBonusPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField] private float finalDamageBonusPercent = 10f;

    public float FinalDamageBonusPercent => finalDamageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is ISkillPermanentEffectReceiver receiver)
        {
            receiver.AddPermanentFinalDamageBonusPercent(finalDamageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[SkillFinalDamageBonusPermanentEffectSO] Runtime manager cannot receive permanent effects: {runtimeManager?.GetType().Name}");
    }
}
