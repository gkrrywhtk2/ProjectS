using System;
using System.IO;
using UnityEngine;

public enum RemoteBootstrapCacheComparisonStatus
{
    ComparisonDisabled,
    NoLocalJsonCache,
    NoLocalProfileCache,
    ServerProfileUninitialized,
    ServerProfileMigrationConflict,
    SharedDisplayNameMatches,
    SharedDisplayNameDiffers
}

/// <summary>
/// Read-only inventory of the legacy JSON cache. It intentionally does not
/// upload, replace, or mutate local files during phase-two validation.
/// </summary>
public sealed class LocalPlayerCacheSnapshot
{
    static readonly string[] ExpectedFileNames =
    {
        "currency.json",
        "hero_progress.json",
        "rune_inventory.json",
        "hero_runes.json",
        "skill_progress.json",
        "box_progress.json",
        "user_profile.json",
        "stage_progress.json"
    };

    public int ExistingFileCount { get; }
    public bool HasUserProfileCache { get; }
    public string UserName { get; }

    public LocalPlayerCacheSnapshot(int existingFileCount, bool hasUserProfileCache, string userName)
    {
        ExistingFileCount = existingFileCount;
        HasUserProfileCache = hasUserProfileCache;
        UserName = userName;
    }

    public static LocalPlayerCacheSnapshot Capture()
    {
        string directoryPath = GetSaveDirectoryPath();
        int existingFileCount = 0;
        foreach (string fileName in ExpectedFileNames)
        {
            if (File.Exists(Path.Combine(directoryPath, fileName)))
            {
                existingFileCount++;
            }
        }

        string profilePath = Path.Combine(directoryPath, "user_profile.json");
        if (!File.Exists(profilePath))
        {
            return new LocalPlayerCacheSnapshot(existingFileCount, false, null);
        }

        try
        {
            UserProfileData profile = JsonUtility.FromJson<UserProfileData>(File.ReadAllText(profilePath));
            string userName = profile?.userName?.Trim();
            return new LocalPlayerCacheSnapshot(existingFileCount, true, userName);
        }
        catch (Exception)
        {
            Debug.LogWarning("[RemoteBootstrap] The local profile cache could not be read for comparison.");
            return new LocalPlayerCacheSnapshot(existingFileCount, true, null);
        }
    }

    static string GetSaveDirectoryPath()
    {
#if UNITY_EDITOR
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Docs"));
#else
        return Application.persistentDataPath;
#endif
    }
}

public sealed class RemoteBootstrapCacheComparison
{
    public RemoteBootstrapCacheComparisonStatus Status { get; }
    public int LocalCacheFileCount { get; }
    public int RemoteStateVersion { get; }
    public bool ServerStateCreated { get; }
    public bool RequiresExplicitMigration { get; }

    public RemoteBootstrapCacheComparison(
        RemoteBootstrapCacheComparisonStatus status,
        int localCacheFileCount,
        int remoteStateVersion,
        bool serverStateCreated,
        bool requiresExplicitMigration)
    {
        Status = status;
        LocalCacheFileCount = localCacheFileCount;
        RemoteStateVersion = remoteStateVersion;
        ServerStateCreated = serverStateCreated;
        RequiresExplicitMigration = requiresExplicitMigration;
    }

    public string ToLogMessage()
    {
        return $"[RemoteBootstrap] status={Status}, localCacheFiles={LocalCacheFileCount}, " +
            $"remoteStateVersion={RemoteStateVersion}, serverStateCreated={ServerStateCreated}, " +
            $"requiresExplicitMigration={RequiresExplicitMigration}. " +
            "Only explicitly migrated profile fields may be server-owned; all other Local JSON domains remain local.";
    }
}

public static class RemoteBootstrapCacheComparator
{
    public static RemoteBootstrapCacheComparison Compare(
        LocalPlayerCacheSnapshot localCache,
        RemotePlayerBootstrapResponse remoteBootstrap)
    {
        if (localCache == null)
        {
            throw new ArgumentNullException(nameof(localCache));
        }

        if (remoteBootstrap?.state == null)
        {
            throw new ArgumentException("A server bootstrap state is required.", nameof(remoteBootstrap));
        }

        int remoteStateVersion = remoteBootstrap.state.version;
        if (localCache.ExistingFileCount == 0)
        {
            return Create(
                RemoteBootstrapCacheComparisonStatus.NoLocalJsonCache,
                localCache,
                remoteBootstrap,
                false);
        }

        if (!localCache.HasUserProfileCache)
        {
            return Create(
                RemoteBootstrapCacheComparisonStatus.NoLocalProfileCache,
                localCache,
                remoteBootstrap,
                false);
        }

        string localName = localCache.UserName?.Trim();
        string remoteName = remoteBootstrap.state.profile?.displayName?.Trim();
        if (string.IsNullOrWhiteSpace(remoteName))
        {
            return Create(
                RemoteBootstrapCacheComparisonStatus.ServerProfileUninitialized,
                localCache,
                remoteBootstrap,
                !string.IsNullOrWhiteSpace(localName));
        }

        if (!RemoteUserProfileProjection.IsMigrationComplete(remoteBootstrap.state))
        {
            return Create(
                RemoteBootstrapCacheComparisonStatus.ServerProfileMigrationConflict,
                localCache,
                remoteBootstrap,
                true);
        }

        bool namesMatch = string.Equals(localName, remoteName, StringComparison.Ordinal);
        return Create(
            namesMatch
                ? RemoteBootstrapCacheComparisonStatus.SharedDisplayNameMatches
                : RemoteBootstrapCacheComparisonStatus.SharedDisplayNameDiffers,
            localCache,
            remoteBootstrap,
            !namesMatch);
    }

    static RemoteBootstrapCacheComparison Create(
        RemoteBootstrapCacheComparisonStatus status,
        LocalPlayerCacheSnapshot localCache,
        RemotePlayerBootstrapResponse remoteBootstrap,
        bool requiresExplicitMigration)
    {
        return new RemoteBootstrapCacheComparison(
            status,
            localCache.ExistingFileCount,
            remoteBootstrap.state.version,
            remoteBootstrap.created,
            requiresExplicitMigration);
    }
}
