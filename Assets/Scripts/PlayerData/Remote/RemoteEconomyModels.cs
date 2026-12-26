using System;

public enum RemotePlayerSnapshotSaveTrigger
{
    ItemPurchased,
    StageEnded,
    ExplicitlyConfigured,
    RewardedAd
}

/// <summary>
/// Read model for the wallet and rune aggregates.  These aggregates are kept
/// separate from <see cref="RemotePlayerState"/> so a wallet or rune command
/// does not accidentally become a whole-player JSON overwrite.
/// </summary>
[Serializable]
public sealed class RemoteEconomySnapshotResponse
{
    public int snapshotVersion;
    // Global content version is useful for diagnostics. Commands use the
    // domain-specific version so an unrelated stage table edit cannot reject
    // a hero purchase or upgrade.
    public string contentVersion;
    public string heroContentVersion;
    public string skillContentVersion;
    public string stageContentVersion;
    public string boxContentVersion;
    public RemoteBalanceSnapshot balance;
    public RemotePlayerState profileState;
    public RemoteWalletState wallet;
    public RemoteResourceState resources;
    public RemoteHeroState heroes;
    public RemoteSkillState skills;
    public RemoteStageState stages;
    public RemoteStageRun activeStageRun;
    public RemoteBoxState box;
    public RemoteRuneState runes;
    public RemoteRuneInstance[] runeInstances;
    public RemoteDailyDealsState dailyDeals;
    public RemoteDailyLoginState dailyLogin;
}

/// <summary>Server-published tunable costs. Arrays (not maps) so JsonUtility can read them.</summary>
[Serializable]
public sealed class RemoteBalanceSnapshot
{
    public int version;
    public RemoteHeroUpgradeGoldTable[] heroUpgradeGold;
    // boxUpgradeGold[i] = gold to upgrade the box from level i + 1 to level i + 2.
    public int[] boxUpgradeGold;
    public RemoteDungeonRewardTable[] dungeonRewards;
    public RemoteStageBoxReward[] stageBoxRewards;
    // skillUpgradeGold[i] / skillUpgradeExp[i] = cost to raise any skill from level i + 1 to level i + 2.
    public int[] skillUpgradeGold;
    public int[] skillUpgradeExp;
    // runeFusionGold[i] is the cost to fuse level i + 1 into level i + 2.
    public int[] runeFusionGold;
    public RemoteBalanceSetting[] settings;
}

/// <summary>Items in one stage-clear reward box. stageId is "stageNumber-stageLevel", box is 1-3.</summary>
[Serializable]
public sealed class RemoteStageBoxReward
{
    public string stageId;
    public int box;
    public RemoteStageBoxItem[] items;
}

[Serializable]
public sealed class RemoteStageBoxItem
{
    public string itemId;
    public int count;
}

/// <summary>Daily dungeon (stage 101 = gold, 102 = gem) rewards; clear[i] / perfect[i] is the amount for level i + 1.</summary>
[Serializable]
public sealed class RemoteDungeonRewardTable
{
    public int dungeon;
    public string itemId;
    public int[] clear;
    public int[] perfect;
}

[Serializable]
public sealed class RemoteBalanceSetting
{
    public string key;
    public int value;
}

[Serializable]
public sealed class RemoteHeroUpgradeGoldTable
{
    public string rank;
    // costs[i] = gold to upgrade from level i + 1 to level i + 2.
    public int[] costs;
}

[Serializable]
public sealed class RemoteDailyLoginState
{
    public int nextDay = 1;
    public string lastClaimDayKey;
    public string serverDayKey;
    public bool claimable;
}

[Serializable]
public sealed class RemoteDailyLoginClaimRequest
{
    public string requestId;
    public int expectedSnapshotVersion;
}

[Serializable]
public sealed class RemoteDailyLoginClaimResponse
{
    public string requestId;
    public bool replayed;
    public int claimedDay;
    public string rewardItemId;
    public int rewardCount;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteAppleIapClaimRequest
{
    public string signedTransaction;
    public int expectedSnapshotVersion;
}

[Serializable]
public sealed class RemoteAppleIapClaimResponse
{
    public bool replayed;
    public string productId;
    public int gems;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteAppleIapStatusRequest { public string signedTransaction; public bool statusOnly = true; }

[Serializable]
public sealed class RemoteAppleLedgerClaimRequest { public string signedTransaction; public bool ledgerMode = true; }

[Serializable]
public sealed class RemoteAppleLedgerClaimResponse
{
    public bool replayed;
    public string productId;
    public int gems;
    public int gem;
    public int gemVersion;
}

[Serializable]
public sealed class RemoteAppleIapStatusResponse
{
    public bool granted;
    public string productId;
    public int gems;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteAppleNoAdsStatusRequest { public bool entitlementOnly = true; }

[Serializable]
public sealed class RemoteAppleNoAdsClaimRequest { public string signedTransaction; public string productType = "noAds"; }

[Serializable]
public sealed class RemoteAppleNoAdsResponse { public bool owned; public bool replayed; public string productId; }

[Serializable]
public sealed class RemoteGooglePlayIapClaimRequest
{
    public string purchaseToken;
    public int expectedSnapshotVersion;
}

[Serializable]
public sealed class RemoteGooglePlayIapClaimResponse
{
    public bool replayed;
    public string productId;
    public int gems;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteGooglePlayIapStatusRequest { public string purchaseToken; }

[Serializable]
public sealed class RemoteGooglePlayIapStatusResponse
{
    public bool granted;
    public bool revoked;
    public string productId;
    public int gems;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteHeroTestPurchaseRequest
{
    public string command = "PurchaseHeroTest";
    public string requestId;
    public string heroId;
    public int expectedGemCost; // Zero only for requests recovered from before price checks.
    public string contentVersion;
    public int expectedSnapshotVersion;
    public int expectedWalletVersion;
    public int expectedHeroVersion;
}

[Serializable]
public sealed class RemoteHeroTestPurchaseResponse
{
    public string requestId;
    public string command;
    public bool replayed;
    public int committedSnapshotVersion;
    public string heroId;
    public int gemCost;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteEnergyTestPurchaseRequest
{
    public string command = "PurchaseEnergyTest";
    public string requestId;
    public int expectedSnapshotVersion;
    public int expectedWalletVersion;
    public int expectedResourceVersion;
}

[Serializable]
public sealed class RemoteEnergyTestPurchaseResponse
{
    public string requestId;
    public string command;
    public bool replayed;
    public int committedSnapshotVersion;
    public int gemCost;
    public int energyGranted;
    public string energyPurchaseDayKey;
    public int energyPurchasesToday;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteDailyQuestClaimCountRequest
{
    public string requestId;
}

[Serializable]
public sealed class RemoteDailyQuestClaimCountResponse
{
    public string requestId;
    public bool replayed;
}

[Serializable]
public sealed class RemoteDailyDealsState
{
    public int schemaVersion = 1;
    public string dayKey;
    public int randomSeed;
    public string[] randomItemIds;
    public string[] purchasedItemIds;
}

[Serializable]
public sealed class RemotePlayerSnapshotSaveRequest
{
    public string requestId;
    public string trigger;
    public int expectedSnapshotVersion;
    public RemoteEconomySnapshotResponse snapshot;
    // Present only for the combined runtime-save and mailbox batch claim.
    public string[] mailIds;
    public bool devProgression;
    // Old persisted requests omit this and must never be silently rebased.
    public bool allowRefundRebase;
    // LIVE only: the purchase-ledger total that the saved gem balance already
    // includes. Gems are client-owned like gold; this is what lets the server
    // guarantee purchases and refunds without owning the balance.
    public int purchasedGemApplied;
}

[Serializable]
public sealed class RemotePlayerSnapshotSaveResponse
{
    public string requestId;
    public bool replayed;
    public int snapshotVersion;
    public RemoteEconomySnapshotResponse snapshot;
    public int committedSnapshotVersion;
    // Immutable adjustment applied to the saved request by a refund-only
    // rebase. A replay returns the same value, not a new debit.
    public int refundGemAdjustment;
    public string[] claimedMailIds;
    public RemoteMailClaimFailure[] skippedMails;
    public long serverNow;
    public bool devProgression;
}

[Serializable]
public sealed class RemoteWalletState
{
    public int version;
    public string migrationVersion;
    public int gold;
    public int gem;
    // LIVE only, server-written: net purchased gems (purchases minus refunds),
    // its revision, and how much of it the saved gem balance already includes.
    // All are zero outside LIVE.
    public int purchasedGem;
    public int purchasedGemVersion;
    public int purchasedGemApplied;
    public long createdAt;
    public long updatedAt;
}

/// <summary>
/// Server-owned consumable resources. Gold and gems intentionally remain in
/// <see cref="RemoteWalletState"/>: keys and energy have their own revision
/// because their timer-driven lifecycle must not cause wallet conflicts.
/// </summary>
[Serializable]
public sealed class RemoteResourceState
{
    public int version;
    public string migrationVersion;
    public int normalKey;
    public int epicKey;
    public int dungeonKey;
    public int energy;
    public int energyPurchaseVersion;
    public string energyPurchaseDayKey;
    public int energyPurchasesToday;
    public int energyAdVersion;
    public string energyAdDayKey;
    public int energyAdsClaimedToday;
    public int rewardedAdVersion;
    public RewardedAdClaimState[] rewardedAdClaims;
    public int maxEnergy;
    public int energyRecoverySeconds;
    public long nextEnergyRecoveryAt;
    public long serverNow;
    public long createdAt;
    public long updatedAt;
}

/// <summary>
/// Server-owned hero aggregate.  The current hero catalog is small enough to
/// keep the selected hero and every progress record in one optimistic-concurrency
/// boundary; it prevents a buy/upgrade/select from becoming a client snapshot PUT.
/// </summary>
[Serializable]
public sealed class RemoteHeroState
{
    public int version;
    public string migrationVersion;
    public string contentVersion;
    public string selectedHeroId;
    public RemoteHeroProgress[] heroes;
    public long createdAt;
    public long updatedAt;
}

[Serializable]
public sealed class RemoteHeroProgress
{
    public string heroId;
    public bool isOwned;
    public int level = 1;
    public int exp;
}

/// <summary>
/// Server-owned permanent skill progress. It is split from Hero because stage
/// reward boxes can grant skill pieces independently of hero mutations.
/// </summary>
[Serializable]
public sealed class RemoteSkillState
{
    public int version;
    public string migrationVersion;
    public string contentVersion;
    public RemoteSkillProgress[] skills;
    public long createdAt;
    public long updatedAt;
}

[Serializable]
public sealed class RemoteSkillProgress
{
    public int skillId;
    public bool isOwned;
    public int level;
    public int exp;
}

/// <summary>
/// Server-owned stage clear and reward-box claim state. A progress record is
/// stored only for a stage that has been migrated or played.
/// </summary>
[Serializable]
public sealed class RemoteStageState
{
    public int version;
    public string migrationVersion;
    public string contentVersion;
    public RemoteStageProgress[] stages;
    public long createdAt;
    public long updatedAt;
}

[Serializable]
public sealed class RemoteStageProgress
{
    public int stageNumber;
    public int stageLevel;
    public bool cleared;
    public RemoteStageRewardBox[] rewardBoxes;
}

[Serializable]
public sealed class RemoteStageRewardBox
{
    public int boxIndex;
    public bool unlocked;
    public bool claimed;
}

[Serializable]
public sealed class RemoteStageRun
{
    public string runId;
    public int stageNumber;
    public int stageLevel;
    public long startedAt;
    public long minCompleteAt;
    public long expiresAt;
}

[Serializable]
public sealed class RemoteGrantedReward
{
    public string itemId;
    public int count;
}

/// <summary>
/// Server-owned permanent Box progression. The selected skin and every skin
/// unlock flag live in this same optimistic-concurrency boundary so they
/// cannot be recreated from a device cache after a reinstall.
/// </summary>
[Serializable]
public sealed class RemoteBoxState
{
    public int version;
    public string migrationVersion;
    public string contentVersion;
    public int level;
    public string selectedSkinId;
    public RemoteBoxSkinProgress[] skins;
    public long createdAt;
    public long updatedAt;
}

[Serializable]
public sealed class RemoteBoxSkinProgress
{
    public string skinId;
    public bool isUnlocked;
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
    public string contentVersion;
    public string heroContentVersion;
    public string skillContentVersion;
    public string stageContentVersion;
    public string boxContentVersion;
    public RemoteBalanceSnapshot balance;
    // JsonUtility can turn omitted nested objects into empty instances. Each
    // aggregate therefore has an explicit presence bit; only marked fields
    // are authoritative patches for the cached snapshot.
    public bool includesProfileState;
    public RemotePlayerState profileState;
    public bool includesWallet;
    public RemoteWalletState wallet;
    public bool includesResources;
    public RemoteResourceState resources;
    public bool includesHeroes;
    public RemoteHeroState heroes;
    public bool includesSkills;
    public RemoteSkillState skills;
    public bool includesStages;
    public RemoteStageState stages;
    public bool includesBox;
    public RemoteBoxState box;
    // JsonUtility cannot distinguish an omitted nested object from an explicit
    // JSON null. This flag makes clearing a completed/abandoned active run an
    // authoritative patch instead of accidentally retaining a stale run.
    public bool includesActiveStageRun;
    public RemoteStageRun activeStageRun;
    public bool includesRunes;
    public RemoteRuneState runes;
    // Rune commands return only their changed instances. This avoids a full
    // /economy read (and an expensive complete rune inventory transfer) after
    // a sell, equip, unequip, or migration upload.
    public bool includesRuneInstancePatch;
    public RemoteRuneInstance[] runeInstanceUpserts;
    public string[] runeInstanceRemovals;
    public RemoteGrantedReward[] grantedRewards;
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

    // Legacy hero-progress migration.
    public string selectedHeroId;
    public RemoteHeroProgress[] heroProgress;

    // Legacy skill and stage migrations.
    public RemoteSkillProgress[] skillProgress;
    public RemoteStageProgress[] stageProgress;

    // Stage run, clear, and reward-box claim.
    public string runId;
    public int stageNumber;
    public int stageLevel;
    public int boxIndex;
    public int healthPermille;

    // SelectBoxSkin
    public string boxSkinId;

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
    // Observability only. It is signed with the request but never influences
    // command validation or reward calculation on the server.
    public int clientAttempt = 1;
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

public static class RemoteRuneLocation
{
    public const string Inventory = "INVENTORY";
    public const string Equipped = "EQUIPPED";
}
