using System;
using System.Collections.Generic;

[Serializable]
public class UserProfileData
{
    public int schemaVersion = 3;
    public string uid;
    public string userName = "Player";
    public string languageCode;
    public int level = 1;
    public int exp;
    public int highestCombatPower;
    public string equippedProfileIconId;
    public List<string> unlockedProfileIconIds = new();
}
