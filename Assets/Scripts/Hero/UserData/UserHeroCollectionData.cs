using System;
using System.Collections.Generic;

[Serializable]
public class UserHeroCollectionData
{
    public int schemaVersion = 1;
    public string selectedHeroId;
    public List<HeroProgressData> heroes = new();
}
