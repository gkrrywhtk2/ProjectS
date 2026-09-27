using System;
using UnityEngine;

/// <summary>
/// Durable command envelope for server-owned wallet/rune mutations.  The
/// exact request ID and optimistic versions survive an app termination; a
/// replay therefore resolves through the server operation ledger rather than
/// executing a second economic mutation.
/// </summary>
[Serializable]
public sealed class PendingRemoteEconomyCommand
{
    public string requestId;
    public string command;
    public int expectedProfileVersion;
    public int expectedWalletVersion;
    public int expectedRuneVersion;
    public RemoteEconomyCommandPayload payload;
}

public static class RemoteEconomyCommandNames
{
    public const string MigrateLegacyWalletV1 = "MigrateLegacyWalletV1";
    public const string BeginLegacyRunesMigrationV1 = "BeginLegacyRunesMigrationV1";
    public const string UploadLegacyRunesBatchV1 = "UploadLegacyRunesBatchV1";
    public const string FinalizeLegacyRunesMigrationV1 = "FinalizeLegacyRunesMigrationV1";
    public const string RenameProfile = "RenameProfile";
    public const string SellRune = "SellRune";
    public const string EquipRune = "EquipRune";
    public const string UnequipRune = "UnequipRune";

    public static bool IsKnown(string command)
    {
        return string.Equals(command, MigrateLegacyWalletV1, StringComparison.Ordinal)
            || string.Equals(command, BeginLegacyRunesMigrationV1, StringComparison.Ordinal)
            || string.Equals(command, UploadLegacyRunesBatchV1, StringComparison.Ordinal)
            || string.Equals(command, FinalizeLegacyRunesMigrationV1, StringComparison.Ordinal)
            || string.Equals(command, RenameProfile, StringComparison.Ordinal)
            || string.Equals(command, SellRune, StringComparison.Ordinal)
            || string.Equals(command, EquipRune, StringComparison.Ordinal)
            || string.Equals(command, UnequipRune, StringComparison.Ordinal);
    }
}

public static class RemoteEconomyCommandOutbox
{
    const string StorageKeyPrefix = "ProjectS.RemoteCommandOutbox.Economy.";

    public static PendingRemoteEconomyCommand Load(string playerId)
    {
        string storageKey = GetStorageKey(playerId);
        string json = PlayerPrefs.GetString(storageKey, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        PendingRemoteEconomyCommand command = JsonUtility.FromJson<PendingRemoteEconomyCommand>(json);
        if (IsValid(command))
        {
            return command;
        }

        PlayerPrefs.DeleteKey(storageKey);
        PlayerPrefs.Save();
        return null;
    }

    public static void Save(string playerId, PendingRemoteEconomyCommand command)
    {
        if (!IsValid(command))
        {
            throw new ArgumentException("A complete remote economy command is required.", nameof(command));
        }

        PlayerPrefs.SetString(GetStorageKey(playerId), JsonUtility.ToJson(command));
        PlayerPrefs.Save();
    }

    public static void Clear(string playerId)
    {
        PlayerPrefs.DeleteKey(GetStorageKey(playerId));
        PlayerPrefs.Save();
    }

    static bool IsValid(PendingRemoteEconomyCommand command)
    {
        return command != null
            && RemoteEconomyCommandNames.IsKnown(command.command)
            && !string.IsNullOrWhiteSpace(command.requestId)
            && command.payload != null;
    }

    static string GetStorageKey(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
        {
            throw new ArgumentException("A server player ID is required for the economy command outbox.", nameof(playerId));
        }

        return StorageKeyPrefix + playerId.Trim();
    }
}
