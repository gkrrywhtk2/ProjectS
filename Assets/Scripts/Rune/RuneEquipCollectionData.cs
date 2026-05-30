using System;
using System.Collections.Generic;

[Serializable]
public class RuneEquipCollectionData
{
    public int schemaVersion = 1;
    public List<HeroRuneEquipSaveData> heroes = new();
}

[Serializable]
public class HeroRuneEquipSaveData
{
    public string heroId;
    public OwnedRuneSaveData[] equippedRunes = new OwnedRuneSaveData[RuneManager.MaxRuneSlotCount];
    public string[] equippedOwnedRuneIds = new string[RuneManager.MaxRuneSlotCount];
    public string[] equippedRuneIds = new string[RuneManager.MaxRuneSlotCount];
}
