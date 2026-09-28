using System;

/// <summary>
/// The deliberately small portion of UserProfile that this backend owns in the
/// current migration slice. Levels, experience, unlock lists, and combat power
/// remain local until their authoritative gameplay commands are introduced.
/// </summary>
public static class RemoteUserProfileProjection
{
    public const string LegacyMigrationVersion = "legacy-user-profile-v1";

    public static RemotePlayerProfile FromLocal(
        UserProfileData localProfile,
        RemotePlayerProfile currentServerProfile = null)
    {
        if (localProfile == null)
        {
            throw new ArgumentNullException(nameof(localProfile));
        }

        return new RemotePlayerProfile
        {
            displayName = NormalizeDisplayName(localProfile.userName),
            equippedProfileIconId = NormalizeIconId(localProfile.equippedProfileIconId),
            // No local tutorial field exists yet. Do not allow this migration
            // slice to manufacture completion state from a client cache.
            tutorialComplete = currentServerProfile != null && currentServerProfile.tutorialComplete
        };
    }

    public static bool IsServerProfileUninitialized(RemotePlayerProfile profile)
    {
        return profile == null
            || string.IsNullOrWhiteSpace(profile.displayName)
                && string.IsNullOrWhiteSpace(profile.equippedProfileIconId);
    }

    public static bool IsMigrationComplete(RemotePlayerState state)
    {
        return string.Equals(
            state?.profileMigrationVersion,
            LegacyMigrationVersion,
            StringComparison.Ordinal);
    }

    public static bool IsEquivalent(RemotePlayerProfile left, RemotePlayerProfile right)
    {
        return string.Equals(
                   NormalizeDisplayName(left?.displayName),
                   NormalizeDisplayName(right?.displayName),
                   StringComparison.Ordinal)
               && string.Equals(
                   NormalizeIconId(left?.equippedProfileIconId),
                   NormalizeIconId(right?.equippedProfileIconId),
                   StringComparison.Ordinal)
               && (left?.tutorialComplete ?? false) == (right?.tutorialComplete ?? false);
    }

    /// <summary>
    /// Mirrors only server-owned profile fields into a profile projection. In
    /// legacy sessions this can be a local JSON cache; SERVER_ONLY_V1 creates
    /// the projection from a neutral in-memory profile instead. Level, EXP,
    /// combat power, and unlocked icons are intentionally preserved.
    /// </summary>
    public static void ApplyToLocalCache(UserProfileData localProfile, RemotePlayerState state)
    {
        if (localProfile == null || state == null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(state.playerId))
        {
            localProfile.uid = state.playerId.Trim();
        }

        RemotePlayerProfile profile = state.profile;
        if (profile == null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(profile.displayName))
        {
            localProfile.userName = profile.displayName.Trim();
        }

        if (profile.equippedProfileIconId != null)
        {
            localProfile.equippedProfileIconId = NormalizeIconId(profile.equippedProfileIconId);
        }
    }

    static string NormalizeDisplayName(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "Player" : value.Trim();
    }

    static string NormalizeIconId(string value)
    {
        return value?.Trim() ?? string.Empty;
    }
}
