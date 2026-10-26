using System;
using System.Linq;

/// <summary>
/// Maps the complete persisted local profile to the profile part of a full
/// player snapshot.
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
            languageCode = NormalizeLanguageCode(localProfile.languageCode)
                ?? NormalizeLanguageCode(currentServerProfile?.languageCode),
            countryCode = currentServerProfile?.countryCode ?? string.Empty,
            equippedProfileIconId = NormalizeIconId(localProfile.equippedProfileIconId),
            tutorialComplete = currentServerProfile != null && currentServerProfile.tutorialComplete,
            level = Math.Max(1, localProfile.level),
            exp = Math.Max(0, localProfile.exp),
            progressionVersion = localProfile.progressionVersion,
            unlockedContentIds = localProfile.unlockedContentIds?.ToArray() ?? Array.Empty<string>(),
            highestCombatPower = Math.Max(0, localProfile.highestCombatPower),
            unlockedProfileIconIds = localProfile.unlockedProfileIconIds?.ToArray() ?? Array.Empty<string>()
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
               && string.Equals(
                   NormalizeLanguageCode(left?.languageCode),
                   NormalizeLanguageCode(right?.languageCode),
                   StringComparison.Ordinal)
               && (left?.tutorialComplete ?? false) == (right?.tutorialComplete ?? false)
               && Math.Max(1, left?.level ?? 1) == Math.Max(1, right?.level ?? 1)
               && Math.Max(0, left?.exp ?? 0) == Math.Max(0, right?.exp ?? 0)
               && (left?.progressionVersion ?? 0) == (right?.progressionVersion ?? 0)
               && StringArrayEquals(left?.unlockedContentIds, right?.unlockedContentIds)
               && Math.Max(0, left?.highestCombatPower ?? 0) == Math.Max(0, right?.highestCombatPower ?? 0)
               && StringArrayEquals(left?.unlockedProfileIconIds, right?.unlockedProfileIconIds);
    }

    /// <summary>
    /// Applies the profile returned with a full player snapshot.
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

        localProfile.countryCode = profile.countryCode ?? string.Empty;

        string languageCode = NormalizeLanguageCode(profile.languageCode);
        if (languageCode != null)
        {
            localProfile.languageCode = languageCode;
        }

        localProfile.level = Math.Max(1, profile.level);
        localProfile.exp = Math.Max(0, profile.exp);
        localProfile.progressionVersion = Math.Max(0, profile.progressionVersion);
        localProfile.unlockedContentIds = profile.unlockedContentIds != null
            ? new System.Collections.Generic.List<string>(profile.unlockedContentIds)
            : new System.Collections.Generic.List<string>();
        localProfile.highestCombatPower = Math.Max(0, profile.highestCombatPower);
        localProfile.unlockedProfileIconIds = profile.unlockedProfileIconIds != null
            ? new System.Collections.Generic.List<string>(profile.unlockedProfileIconIds)
            : new System.Collections.Generic.List<string>();
    }

    static string NormalizeDisplayName(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "Player" : value.Trim();
    }

    static string NormalizeIconId(string value)
    {
        return value?.Trim() ?? string.Empty;
    }

    static string NormalizeLanguageCode(string value)
    {
        // A server can return a preference introduced by a newer client. Preserve
        // that value; only the display language falls back on this older build.
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim();
    }

    static bool StringArrayEquals(string[] left, string[] right)
    {
        left ??= Array.Empty<string>();
        right ??= Array.Empty<string>();
        if (left.Length != right.Length)
        {
            return false;
        }

        for (int index = 0; index < left.Length; index++)
        {
            if (!string.Equals(left[index], right[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
