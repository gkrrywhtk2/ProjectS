public interface ISkillRuntimeManager
{
    int SkillId { get; }
    bool IsActive { get; }
    bool IsSkillRunning { get; }
    float CooldownDuration { get; }
    float CooldownRemaining { get; }

    void SetActive(bool isActive);

    bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel);
    bool TryGetTraitPresentation(int traitId, int level, out TraitPresentationData presentation);
    void ApplyTraitEffect(int traitId, int level);
}
