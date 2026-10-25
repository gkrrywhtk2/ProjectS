using System;

[Serializable]
public sealed class PlayerLevelChange
{
    public int beforeLevel;
    public int beforeExp;
    public int afterLevel;
    public int afterExp;
    public int awardedExp;
    public int appliedExp;
    public bool HasLevelUp => afterLevel > beforeLevel;
    public bool IsMaxLevel => afterLevel >= PlayerLevelRules.MaxLevel;
}
