public interface IBoxProgressDataStore
{
    BoxProgressData Load();
    void Save(BoxProgressData data);
}
