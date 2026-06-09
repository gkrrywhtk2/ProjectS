using System;
using System.Collections.Generic;

[Serializable]
public class UserSkillCollectionData
{
    public int schemaVersion = 2;
    public List<SkillProgressData> skills = new();
}
