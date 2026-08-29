using System;

[Serializable]
public class UserProfileData
{
    public int schemaVersion = 1;
    public string uid;
    public string userName = "Player";
    public int level = 1;
    public int exp;
}
