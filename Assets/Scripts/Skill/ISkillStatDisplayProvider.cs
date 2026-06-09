public interface ISkillStatDisplayProvider
{
    bool TryGetSkillStatValue(SkillStatType statType, out SkillStatValueData valueData);
}
