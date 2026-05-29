public interface IRuneEquipDataStore
{
    RuneEquipCollectionData Load();
    void Save(RuneEquipCollectionData data);
}
