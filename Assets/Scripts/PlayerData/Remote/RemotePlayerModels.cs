using System;

[Serializable]
public sealed class RemotePlayerBootstrapResponse
{
    public RemotePlayerState state;
    public bool created;
    public RemotePlayerCapabilities capabilities;
    public RemoteServiceControl serviceControl;
    public RemoteEconomySnapshotResponse economySnapshot;
    // Response-only sideband: never add this to the serialized wallet/snapshot
    // journal, whose request body must remain byte-compatible across updates.
    public int liveGemVersion;
}

[Serializable]
public sealed class RemotePlayerCapabilities
{
    public bool appleIapSandbox;
    public bool appleIapLiveSandbox;
    public bool appleIapLive;
    public bool appleIapLiveCheckout;
    public bool appleUidNoAdsCheckout;
    public bool singleSession;
    public bool googlePlayIapTest;
    public bool googlePlayIapTestAllProducts;
    // Restricted to development accounts configured for test purchases.
    public bool googlePlayTestServerOwnedGem;
    public bool googlePlayTestHeroPurchase;
    public bool googlePlayTestHeroPurchaseAllHeroes;
    public bool googlePlayTestHeroPriceCheck;
    public bool googlePlayTestEnergyPurchase;
    public bool googlePlayLiveIap;
    public bool googlePlayLiveIapCheckout;
    // Server switch for new checkout of the four larger live gem packs.
    public bool googlePlayLiveIapAllProducts;
    public bool googlePlayLiveGoogleAccount;
    public bool googlePlayLiveNoAds;
    public bool googlePlayLiveNoAdsCheckout;
    public bool googleUidNoAdsCheckout;
    // Development-only use of the same purchase/refund ledger contract.
    public bool googlePlayDevParityIap;
    public bool googlePlayDevParityIapCheckout;
    public bool googlePlayDevParityIapAllProducts;
    public bool googlePlayDevNoAds;
    public bool googlePlayDevNoAdsCheckout;
    public bool accountReset;
    public bool accountWithdrawal;
    public bool appleLinked;
    public bool googleLink;
    public bool googleLinked;
    public int tutorialVersion;
}

[Serializable]
public sealed class RemoteServiceControl
{
    public const string AccessAllowed = "ALLOWED";
    public const string AccessUpdateRequired = "UPDATE_REQUIRED";
    public const string AccessMaintenance = "MAINTENANCE";
    public const string AccessReadOnly = "READ_ONLY";

    public string mode;
    public string access;
    public RemoteServiceControlMessage message;
    public int retryAfterSeconds;
    public string storeUrl;
    public long serverNow;
}

[Serializable]
public sealed class RemoteServiceControlMessage : RemoteLocalizedText { }

[Serializable]
public sealed class RemotePlayerProfileResponse
{
    public RemotePlayerState state;
}

[Serializable]
public sealed class RemotePlayerMutationResponse
{
    public RemotePlayerState state;
    public string requestId;
    public string command;
    public bool replayed;
    public string migrationStatus;
}

[Serializable]
public sealed class RemotePlayerState
{
    public const string ServerOnlyStorageMode = "SERVER_ONLY_V1";

    public string playerId;
    public int schemaVersion;
    public int version;
    public string storageMode;
    public int newPlayerBaselineVersion;
    public int tutorialEligibleVersion;
    public RemotePlayerProfile profile;
    public string profileMigrationVersion;
    public string firstLoginPlatform;
    public long firstLoginAt;
    public string lastLoginPlatform;
    public string lastClientVersion;
    public int lastClientBuild;
    public string lastClientEnvironment;
    public string lastDeviceModel;
    public string lastRegion;
    public long lastLoginAt;
    public long createdAt;
    public long updatedAt;
}

[Serializable]
public sealed class RemotePlayerProfile
{
    public string displayName;
    public string languageCode;
    public string countryCode;
    public string equippedProfileIconId;
    public bool tutorialComplete;
    public int level = 1;
    public int exp;
    public long progressionVersion;
    public string[] unlockedContentIds;
    public int highestCombatPower;
    public string[] unlockedProfileIconIds;
}

[Serializable]
internal sealed class RemoteProfileMutationRequest
{
    public string requestId;
    public int expectedVersion;
    public RemotePlayerProfile profile;
}

[Serializable]
internal sealed class RemoteLegacyProfileMigrationRequest
{
    public string requestId;
    public int expectedVersion;
    public RemotePlayerProfile profile;
}

[Serializable]
internal sealed class RemotePlayerErrorResponse
{
    public string error;
    public RemoteServiceControl serviceControl;
}

[System.Serializable]
internal sealed class AccountWithdrawalRequest
{
    public string action;
    public string requestId;
    public string confirmationCode;
}

[System.Serializable]
internal sealed class AccountWithdrawalReply
{
    public string requestId;
    public string confirmationCode;
    public string guestSession;
    public long withdrawalRequestedAt;
    public long deletionDueAt;
}
