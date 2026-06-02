public interface ISkillProgressDataStore
{
    UserSkillCollectionData Load();
    void Save(UserSkillCollectionData data);
}
