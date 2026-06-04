using UnityEngine;

public abstract class SkillPermanentEffectSO : ScriptableObject
{
    public abstract void Apply(ISkillRuntimeManager runtimeManager);
}
