using System;
using UnityEngine;

/// <summary>
/// Durable client-side record of one in-flight server command. The request ID
/// survives app termination, so a response lost after a successful write can be
/// retried safely and resolved by the server operation ledger.
/// </summary>
[Serializable]
public sealed class PendingRemotePlayerProfileCommand
{
    public string command;
    public string requestId;
    public int expectedVersion;
    public RemotePlayerProfile profile;
}

public static class RemotePlayerCommandNames
{
    public const string MigrateLegacyUserProfileV1 = "MigrateLegacyUserProfileV1";
    public const string SetUserProfile = "SetUserProfile";
}

public static class RemotePlayerCommandOutbox
{
    const string StorageKeyPrefix = "ProjectS.RemoteCommandOutbox.Profile.";

    public static PendingRemotePlayerProfileCommand LoadProfileCommand(string playerId)
    {
        string storageKey = GetStorageKey(playerId);
        string json = PlayerPrefs.GetString(storageKey, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        PendingRemotePlayerProfileCommand command = JsonUtility.FromJson<PendingRemotePlayerProfileCommand>(json);
        if (!IsValid(command))
        {
            PlayerPrefs.DeleteKey(storageKey);
            PlayerPrefs.Save();
            return null;
        }

        return command;
    }

    public static void SaveProfileCommand(
        string playerId,
        PendingRemotePlayerProfileCommand command)
    {
        if (!IsValid(command))
        {
            throw new ArgumentException("A complete remote profile command is required.", nameof(command));
        }

        if (PlayerAccountReset.IsBlocking) return;
        PlayerPrefs.SetString(GetStorageKey(playerId), JsonUtility.ToJson(command));
        PlayerPrefs.Save();
    }

    public static void ClearProfileCommand(string playerId)
    {
        PlayerPrefs.DeleteKey(GetStorageKey(playerId));
        PlayerPrefs.Save();
    }

    static bool IsValid(PendingRemotePlayerProfileCommand command)
    {
        return command != null
            && (string.Equals(command.command, RemotePlayerCommandNames.MigrateLegacyUserProfileV1, StringComparison.Ordinal)
                || string.Equals(command.command, RemotePlayerCommandNames.SetUserProfile, StringComparison.Ordinal))
            && !string.IsNullOrWhiteSpace(command.requestId)
            && command.expectedVersion > 0
            && command.profile != null;
    }

    static string GetStorageKey(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
        {
            throw new ArgumentException("A server player ID is required for the command outbox.", nameof(playerId));
        }

        return StorageKeyPrefix + playerId.Trim();
    }
}
