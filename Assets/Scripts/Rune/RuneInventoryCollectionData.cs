using System;

[Serializable]
public class RuneInventoryCollectionData
{
    public int schemaVersion = 1;
    public OwnedRuneSaveData[] ownedRunes = new OwnedRuneSaveData[RuneManager.MaxOwnedRuneInventoryCount];
}

[Serializable]
public class OwnedRuneSaveData
{
    public string ownedRuneId;
    public string runeId;
}

[Serializable]
public class OwnedRuneData
{
    public string ownedRuneId;
    public RuneData runeData;
}

public class RuneInventoryStackData
{
    public OwnedRuneData representativeRune;
    public int count;
}
