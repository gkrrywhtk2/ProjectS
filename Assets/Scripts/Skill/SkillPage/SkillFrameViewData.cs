public readonly struct SkillFrameViewData
{
    public SkillDefinitionSO SkillDefinition { get; }
    public SkillProgressData ProgressData { get; }
    public ISkillStatDisplayProvider StatDisplayProvider { get; }
    public int RequiredExp { get; }
    public int UpgradeGoldCost { get; }
    public int MaxLevel { get; }

    public SkillFrameViewData(
        SkillDefinitionSO skillDefinition,
        SkillProgressData progressData,
        ISkillStatDisplayProvider statDisplayProvider,
        int requiredExp,
        int upgradeGoldCost,
        int maxLevel)
    {
        SkillDefinition = skillDefinition;
        ProgressData = progressData;
        StatDisplayProvider = statDisplayProvider;
        RequiredExp = requiredExp;
        UpgradeGoldCost = upgradeGoldCost;
        MaxLevel = maxLevel;
    }
}
