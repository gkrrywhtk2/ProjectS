using System;
using System.Collections.Generic;

[Serializable]
public class UserProfileData
{
    public int schemaVersion = 3;
    public string uid;
    public string userName = "Player";
    public string languageCode;
    public string countryCode;
    public int level = 1;
    public int exp;
    public long progressionVersion;
    public List<string> unlockedContentIds = new();
    public int highestCombatPower;
    public string equippedProfileIconId;
    public List<string> unlockedProfileIconIds = new();
}
