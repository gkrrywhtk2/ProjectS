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
    public string contentVersion;
    public int expectedProfileVersion;
    public int expectedWalletVersion;
    public int expectedHeroVersion;
    public int expectedSkillVersion;
    public int expectedStageVersion;
    public int expectedBoxVersion;
    public int expectedResourceVersion;
    public int expectedRuneVersion;
    public RemoteEconomyCommandPayload payload;
}

public static class RemoteEconomyCommandNames
{
    public const string MigrateLegacyWalletV1 = "MigrateLegacyWalletV1";
    public const string MigrateLegacyHeroProgressV1 = "MigrateLegacyHeroProgressV1";
    public const string MigrateLegacySkillsV1 = "MigrateLegacySkillsV1";
    public const string MigrateLegacyStageProgressV1 = "MigrateLegacyStageProgressV1";
    public const string BeginLegacyRunesMigrationV1 = "BeginLegacyRunesMigrationV1";
    public const string UploadLegacyRunesBatchV1 = "UploadLegacyRunesBatchV1";
    public const string FinalizeLegacyRunesMigrationV1 = "FinalizeLegacyRunesMigrationV1";
    public const string RenameProfile = "RenameProfile";
    public const string SellRune = "SellRune";
    public const string EquipRune = "EquipRune";
    public const string UnequipRune = "UnequipRune";
    public const string PurchaseHero = "PurchaseHero";
    public const string UpgradeHero = "UpgradeHero";
    public const string SelectHero = "SelectHero";
    public const string StartStageRun = "StartStageRun";
    public const string CompleteStage = "CompleteStage";
    public const string AbandonStageRun = "AbandonStageRun";
    public const string ClaimStageReward = "ClaimStageReward";
    public const string UpgradeBox = "UpgradeBox";
    public const string SelectBoxSkin = "SelectBoxSkin";

    public static bool IsKnown(string command)
    {
        return string.Equals(command, MigrateLegacyWalletV1, StringComparison.Ordinal)
            || string.Equals(command, MigrateLegacyHeroProgressV1, StringComparison.Ordinal)
            || string.Equals(command, MigrateLegacySkillsV1, StringComparison.Ordinal)
            || string.Equals(command, MigrateLegacyStageProgressV1, StringComparison.Ordinal)
            || string.Equals(command, BeginLegacyRunesMigrationV1, StringComparison.Ordinal)
            || string.Equals(command, UploadLegacyRunesBatchV1, StringComparison.Ordinal)
            || string.Equals(command, FinalizeLegacyRunesMigrationV1, StringComparison.Ordinal)
            || string.Equals(command, RenameProfile, StringComparison.Ordinal)
            || string.Equals(command, SellRune, StringComparison.Ordinal)
            || string.Equals(command, EquipRune, StringComparison.Ordinal)
            || string.Equals(command, UnequipRune, StringComparison.Ordinal)
            || string.Equals(command, PurchaseHero, StringComparison.Ordinal)
            || string.Equals(command, UpgradeHero, StringComparison.Ordinal)
            || string.Equals(command, SelectHero, StringComparison.Ordinal)
            || string.Equals(command, StartStageRun, StringComparison.Ordinal)
            || string.Equals(command, CompleteStage, StringComparison.Ordinal)
            || string.Equals(command, AbandonStageRun, StringComparison.Ordinal)
            || string.Equals(command, ClaimStageReward, StringComparison.Ordinal)
            || string.Equals(command, UpgradeBox, StringComparison.Ordinal)
            || string.Equals(command, SelectBoxSkin, StringComparison.Ordinal);
    }

    public static bool RequiresContentVersion(string command)
    {
        return RequiresHeroContentVersion(command)
            || RequiresSkillContentVersion(command)
            || RequiresStageContentVersion(command)
            || RequiresBoxContentVersion(command);
    }

    public static bool RequiresHeroContentVersion(string command)
    {
        return string.Equals(command, MigrateLegacyHeroProgressV1, StringComparison.Ordinal)
            || string.Equals(command, PurchaseHero, StringComparison.Ordinal)
            || string.Equals(command, UpgradeHero, StringComparison.Ordinal)
            || string.Equals(command, SelectHero, StringComparison.Ordinal);
    }

    public static bool RequiresSkillContentVersion(string command)
    {
        return string.Equals(command, MigrateLegacySkillsV1, StringComparison.Ordinal);
    }

    public static bool RequiresStageContentVersion(string command)
    {
        return string.Equals(command, MigrateLegacyStageProgressV1, StringComparison.Ordinal)
            || string.Equals(command, StartStageRun, StringComparison.Ordinal)
            || string.Equals(command, CompleteStage, StringComparison.Ordinal)
            || string.Equals(command, AbandonStageRun, StringComparison.Ordinal)
            || string.Equals(command, ClaimStageReward, StringComparison.Ordinal);
    }

    public static bool RequiresBoxContentVersion(string command)
    {
        return string.Equals(command, UpgradeBox, StringComparison.Ordinal)
            || string.Equals(command, SelectBoxSkin, StringComparison.Ordinal);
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

        if (PlayerAccountReset.IsBlocking) return;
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
            && (!RemoteEconomyCommandNames.RequiresContentVersion(command.command)
                || !string.IsNullOrWhiteSpace(command.contentVersion))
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
