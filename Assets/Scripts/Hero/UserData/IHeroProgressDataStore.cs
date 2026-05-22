public interface IHeroProgressDataStore
{
    UserHeroCollectionData Load();
    void Save(UserHeroCollectionData data);
}
