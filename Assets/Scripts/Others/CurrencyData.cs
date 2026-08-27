using System;

[Serializable]
public class CurrencyData
{
    public int schemaVersion = 1;
    public int gold;
    public int gem;
    public int normalKey;
    public int epicKey;
    public int dungeonKey;
    public int nowEnerge;
    public float energeRecoveryTimeRemained;
    public long lastUpdatedUnixTime;
}
