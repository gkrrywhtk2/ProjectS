using System;

[Serializable]
public class SkillProgressData
{
    public int skillId;
    public bool isOwned;
    public int level = NewPlayerBaselineV2.MinimumSkillLevel;
    public int exp;
}
