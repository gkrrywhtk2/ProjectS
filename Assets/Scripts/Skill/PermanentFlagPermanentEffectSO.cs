using UnityEngine;

[CreateAssetMenu(
    fileName = "PermanentFlagPermanentEffect",
    menuName = "Skill/Permanent Effects/Permanent Flag")]
public class PermanentFlagPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField] private string flagKey;

    public string FlagKey => flagKey;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        PermanentFlagRegistry.SetUnlocked(flagKey);
    }
}
