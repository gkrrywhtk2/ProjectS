public interface ICurrencyDataStore
{
    CurrencyData Load();
    void Save(CurrencyData data);
}
