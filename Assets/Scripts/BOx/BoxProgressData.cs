using System;
using System.Collections.Generic;

[Serializable]
public class BoxProgressData
{
    public int schemaVersion = 2;
    public int level = 1;
    public string selectedSkinId;
    public List<BoxSkinProgressData> skins = new();
}

[Serializable]
public class BoxSkinProgressData
{
    public string skinId;
    public bool isUnlocked;
}
