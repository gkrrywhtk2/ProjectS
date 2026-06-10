using UnityEngine;

public abstract class SkillPermanentEffectSO : ScriptableObject
{
    public abstract void Apply(ISkillRuntimeManager runtimeManager);

    public virtual bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        return false;
    }
}
