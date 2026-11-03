using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Resolves the cache location for gameplay data.  A player created by the
/// server-only bootstrap never shares the legacy root JSON files with another
/// Cognito identity on the same device.
/// </summary>
public static class PlayerDataCacheDirectory
{
#if UNITY_EDITOR
    // Editor validation redirects all local caches, including managers created after scene Awake.
    internal static string ValidationDirectory;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetValidationDirectory() { ValidationDirectory = null; }
#endif
    const string ServerPlayerCacheFolderName = "server-player-cache";

    public static string GetSaveDirectoryPath()
    {
#if UNITY_EDITOR
        if (!string.IsNullOrEmpty(ValidationDirectory)) return ValidationDirectory;
#endif
        RemotePlayerState state = BackendSession.HandshakeResult?.Bootstrap?.state;
        if (!BackendSession.UsesServerOnlyStorage
            || string.IsNullOrWhiteSpace(state?.playerId))
        {
            return GetLegacySaveDirectoryPath();
        }

        return Path.Combine(
            Application.persistentDataPath,
            ServerPlayerCacheFolderName,
            ToSafePathSegment(state.playerId));
    }

    public static string GetSaveDirectoryPathForServerPlayer(string playerId, string persistentDataPath)
    {
        if (string.IsNullOrWhiteSpace(playerId))
        {
            throw new ArgumentException("A server player ID is required.", nameof(playerId));
        }

        if (string.IsNullOrWhiteSpace(persistentDataPath))
        {
            throw new ArgumentException("A persistent-data path is required.", nameof(persistentDataPath));
        }

        return Path.Combine(
            persistentDataPath,
            ServerPlayerCacheFolderName,
            ToSafePathSegment(playerId));
    }

    static string GetLegacySaveDirectoryPath()
    {
#if UNITY_EDITOR
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Docs"));
#else
        return Application.persistentDataPath;
#endif
    }

    static string ToSafePathSegment(string playerId)
    {
        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        string value = playerId.Trim()
            .Replace(Path.DirectorySeparatorChar, '_')
            .Replace(Path.AltDirectorySeparatorChar, '_');
        foreach (char invalidCharacter in invalidCharacters)
        {
            value = value.Replace(invalidCharacter, '_');
        }

        return string.IsNullOrWhiteSpace(value) ? "unknown-player" : value;
    }
}
