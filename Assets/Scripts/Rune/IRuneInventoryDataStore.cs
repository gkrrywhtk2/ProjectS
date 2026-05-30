public interface IRuneInventoryDataStore
{
    RuneInventoryCollectionData Load();
    void Save(RuneInventoryCollectionData data);
}
