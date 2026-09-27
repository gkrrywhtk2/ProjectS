using System;

/// <summary>
/// Read model for the wallet and rune aggregates.  These aggregates are kept
/// separate from <see cref="RemotePlayerState"/> so a wallet or rune command
/// does not accidentally become a whole-player JSON overwrite.
/// </summary>
[Serializable]
public sealed class RemoteEconomySnapshotResponse
{
    public RemotePlayerState profileState;
    public RemoteWalletState wallet;
    public RemoteRuneState runes;
    public RemoteRuneInstance[] runeInstances;
}

[Serializable]
public sealed class RemoteWalletState
{
    public int version;
    public string migrationVersion;
    public int gold;
    public int gem;
    public long createdAt;
    public long updatedAt;
}

[Serializable]
public sealed class RemoteRuneState
{
    public int version;
    public string migrationVersion;
    public string migrationStatus;
    public string migrationId;
    public string sourceFingerprint;
    public int expectedCount;
    public int uploadedCount;
    public int totalCount;
    public int inventoryStackCount;
    public RemoteRuneHeroEligibility[] heroEligibility;
    public RemoteRuneEquipment[] equipment;
}

[Serializable]
public sealed class RemoteRuneHeroEligibility
{
    public string heroId;
    public bool isOwned;
    public int level;
}

[Serializable]
public sealed class RemoteRuneEquipment
{
    public string heroId;
    public string[] slots;
}

[Serializable]
public sealed class RemoteRuneInstance
{
    public string ownedRuneId;
    public string runeDefinitionId;
    public string location;
    public string equippedHeroId;
    public int equippedSlotIndex = -1;
}

[Serializable]
public sealed class RemoteEconomyCommandResponse
{
    public string requestId;
    public string command;
    public bool replayed;
    public string migrationStatus;
    public RemotePlayerState profileState;
    public RemoteWalletState wallet;
    public RemoteRuneState runes;
}

[Serializable]
public sealed class RemoteEconomyCommandPayload
{
    // RenameProfile
    public string displayName;

    // MigrateLegacyWalletV1
    public int gold;
    public int gem;

    // Legacy rune migration
    public int expectedRuneCount;
    public string sourceFingerprint;
    public string migrationId;
    public RemoteRuneHeroEligibility[] heroEligibility;
    public RemoteRuneInstance[] runeInstances;

    // SellRune, EquipRune and UnequipRune
    public string ownedRuneId;
    public string heroId;
    public int slotIndex = -1;
}

[Serializable]
internal sealed class RemoteEconomyCommandRequest
{
    public string requestId;
    public string command;
    public int expectedProfileVersion;
    public int expectedWalletVersion;
    public int expectedRuneVersion;
    public RemoteEconomyCommandPayload payload;
}

public static class RemoteRuneLocation
{
    public const string Inventory = "INVENTORY";
    public const string Equipped = "EQUIPPED";
}
