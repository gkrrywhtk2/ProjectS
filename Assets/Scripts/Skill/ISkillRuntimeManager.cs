public interface ISkillRuntimeManager
{
    int SkillId { get; }
    bool IsActive { get; }

    void SetActive(bool isActive);

    bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel);
    void ApplyTraitEffect(int traitId, int level);
}
