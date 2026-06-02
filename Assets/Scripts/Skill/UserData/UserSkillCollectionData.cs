using System;
using System.Collections.Generic;

[Serializable]
public class UserSkillCollectionData
{
    public int schemaVersion = 1;
    public List<SkillProgressData> skills = new();
}
