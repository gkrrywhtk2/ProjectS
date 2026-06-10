using System.Collections.Generic;

public static class PermanentFlagRegistry
{
    static readonly HashSet<string> unlockedFlags = new();

    public static void Clear()
    {
        unlockedFlags.Clear();
    }

    public static void SetUnlocked(string key, bool isUnlocked = true)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        if (isUnlocked)
        {
            unlockedFlags.Add(key);
        }
        else
        {
            unlockedFlags.Remove(key);
        }
    }

    public static bool IsUnlocked(string key)
    {
        return !string.IsNullOrWhiteSpace(key) && unlockedFlags.Contains(key);
    }
}
