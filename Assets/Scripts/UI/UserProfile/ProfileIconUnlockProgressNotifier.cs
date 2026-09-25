using System;

// Gameplay systems publish progress changes here. The profile-icon system then
// checks only unlock definitions that depend on the changed progress type.
public static class ProfileIconUnlockProgressNotifier
{
    public static event Action<ProfileIconUnlockType, int> ProgressChanged;

    public static void Notify(ProfileIconUnlockType unlockType, int skillId = -1)
    {
        ProgressChanged?.Invoke(unlockType, skillId);
    }
}
