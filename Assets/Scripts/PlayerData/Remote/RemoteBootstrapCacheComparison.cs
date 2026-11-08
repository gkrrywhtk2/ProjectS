using System;

public enum RemoteBootstrapServerStateStatus
{
    LegacyMigrationBoundary,
    ServerStateReady,
    ServerStateIncomplete
}

/// <summary>
/// The startup gate validates only server state. It deliberately has no local
/// JSON inspection path: a newly issued player ID must not inherit another
/// account's device cache.
/// </summary>
public sealed class RemoteBootstrapServerStateValidation
{
    public RemoteBootstrapServerStateStatus Status { get; }
    public bool IsServerOnlyStorage { get; }
    public bool IsReady { get; }
    public string FailureReason { get; }

    public RemoteBootstrapServerStateValidation(
        RemoteBootstrapServerStateStatus status,
        bool isServerOnlyStorage,
        bool isReady,
        string failureReason = null)
    {
        Status = status;
        IsServerOnlyStorage = isServerOnlyStorage;
        IsReady = isReady;
        FailureReason = failureReason;
    }
}

public static class RemoteBootstrapServerStateValidator
{
    public static RemoteBootstrapServerStateValidation Validate(
        RemotePlayerBootstrapResponse bootstrap,
        RemoteEconomySnapshotResponse economySnapshot)
    {
        RemotePlayerState state = bootstrap?.state;
        if (state == null || string.IsNullOrWhiteSpace(state.playerId) || state.version < 1)
        {
            return new RemoteBootstrapServerStateValidation(
                RemoteBootstrapServerStateStatus.ServerStateIncomplete,
                false,
                false,
                "The bootstrap response did not include a valid player state.");
        }

        bool isServerOnlyStorage = string.Equals(
            state.storageMode,
            RemotePlayerState.ServerOnlyStorageMode,
            StringComparison.Ordinal);
        if (!isServerOnlyStorage)
        {
            // Pre-existing internal-test players remain on their explicit
            // migration path. They are never silently reconciled with local
            // JSON by the bootstrap handshake.
            return new RemoteBootstrapServerStateValidation(
                RemoteBootstrapServerStateStatus.LegacyMigrationBoundary,
                false,
                true);
        }

        if (economySnapshot == null
            || economySnapshot.profileState == null
            || !string.Equals(economySnapshot.profileState.playerId, state.playerId, StringComparison.Ordinal)
            || economySnapshot.profileState.version < 1
            || !RemoteUserProfileProjection.IsMigrationComplete(economySnapshot.profileState)
            || !RemoteEconomyProjection.IsWalletMigrationComplete(economySnapshot.wallet)
            || economySnapshot.wallet.version < 1
            || !RemoteEconomyProjection.IsResourceStateComplete(economySnapshot.resources)
            || !RemoteEconomyProjection.IsHeroMigrationComplete(economySnapshot.heroes)
            || !RemoteEconomyProjection.IsSkillMigrationComplete(economySnapshot.skills)
            || !RemoteEconomyProjection.IsStageMigrationComplete(economySnapshot.stages)
            || !RemoteEconomyProjection.IsBoxStateComplete(economySnapshot.box)
            || !RemoteEconomyProjection.IsRuneMigrationComplete(economySnapshot.runes)
            || economySnapshot.runes.version < 1
            || economySnapshot.runes.totalCount < 0
            || economySnapshot.runeInstances == null
            || economySnapshot.runes.totalCount != economySnapshot.runeInstances.Length
            || string.IsNullOrWhiteSpace(economySnapshot.contentVersion)
            || string.IsNullOrWhiteSpace(economySnapshot.heroContentVersion)
            || string.IsNullOrWhiteSpace(economySnapshot.skillContentVersion)
            || string.IsNullOrWhiteSpace(economySnapshot.stageContentVersion)
            || string.IsNullOrWhiteSpace(economySnapshot.boxContentVersion))
        {
            return new RemoteBootstrapServerStateValidation(
                RemoteBootstrapServerStateStatus.ServerStateIncomplete,
                true,
                false,
                "The server-only player baseline is incomplete.");
        }

        if (bootstrap.created
            && !HasValidFreshNewPlayerBaseline(state, economySnapshot, out string baselineFailureReason))
        {
            return new RemoteBootstrapServerStateValidation(
                RemoteBootstrapServerStateStatus.ServerStateIncomplete,
                true,
                false,
                baselineFailureReason);
        }

        return new RemoteBootstrapServerStateValidation(
            RemoteBootstrapServerStateStatus.ServerStateReady,
            true,
            true);
    }

    static bool HasValidFreshNewPlayerBaseline(
        RemotePlayerState state,
        RemoteEconomySnapshotResponse economySnapshot,
        out string failureReason)
    {
        if (state.newPlayerBaselineVersion != NewPlayerBaselineV2.Version)
        {
            failureReason = "The fresh player response did not declare NewPlayerBaselineV2.";
            return false;
        }

        if (!HasExpectedInitialProfile(state)
            || !HasExpectedInitialProfile(economySnapshot.profileState)
            || !string.Equals(
                state.profile.displayName,
                economySnapshot.profileState.profile.displayName,
                StringComparison.Ordinal))
        {
            failureReason = "The fresh player profile does not match NewPlayerBaselineV2.";
            return false;
        }

        if (economySnapshot.wallet.gold != NewPlayerBaselineV2.InitialGold
            || economySnapshot.wallet.gem != NewPlayerBaselineV2.InitialGem)
        {
            failureReason = "The fresh player wallet does not match NewPlayerBaselineV2.";
            return false;
        }

        if (!HasExpectedInitialResources(economySnapshot.resources))
        {
            failureReason = "The fresh player resources do not match NewPlayerBaselineV2.";
            return false;
        }

        RemoteHeroState heroes = economySnapshot.heroes;
        if (heroes == null
            || !string.Equals(
                heroes.selectedHeroId,
                NewPlayerBaselineV2.DefaultSelectedHeroId,
                StringComparison.Ordinal)
            || !HasOwnedDefaultHero(heroes.heroes))
        {
            failureReason = "The fresh player hero selection does not match NewPlayerBaselineV2.";
            return false;
        }

        RemoteSkillState skills = economySnapshot.skills;
        if (skills == null
            || skills.skills == null
            || skills.skills.Length == 0
            || !HasMinimumSkillLevels(skills.skills))
        {
            failureReason = "The fresh player skill levels do not match NewPlayerBaselineV2.";
            return false;
        }

        if (NewPlayerBaselineV2.InitialStageProgressIsEmpty
            && (economySnapshot.stages?.stages == null || economySnapshot.stages.stages.Length != 0))
        {
            failureReason = "The fresh player stage progress does not match NewPlayerBaselineV2.";
            return false;
        }

        if (economySnapshot.runes?.totalCount != NewPlayerBaselineV2.InitialRuneInstanceCount
            || economySnapshot.runeInstances == null
            || economySnapshot.runeInstances.Length != NewPlayerBaselineV2.InitialRuneInstanceCount)
        {
            failureReason = "The fresh player rune inventory does not match NewPlayerBaselineV2.";
            return false;
        }

        if (!HasExpectedInitialBox(economySnapshot.box))
        {
            failureReason = "The fresh player Box state does not match NewPlayerBaselineV2.";
            return false;
        }

        failureReason = null;
        return true;
    }

    static bool HasExpectedInitialProfile(RemotePlayerState state)
    {
        return state != null
            && state.newPlayerBaselineVersion == NewPlayerBaselineV2.Version
            && state.profile != null
            && HasExpectedInitialDisplayName(state.profile.displayName)
            && string.Equals(
                state.profile.equippedProfileIconId ?? string.Empty,
                NewPlayerBaselineV2.DefaultEquippedProfileIconId,
                StringComparison.Ordinal)
            && state.profile.tutorialComplete == NewPlayerBaselineV2.InitialTutorialComplete;
    }

    static bool HasExpectedInitialDisplayName(string displayName)
    {
        // Keep the pre-sequence server baseline valid during deployment rollout.
        if (string.Equals(displayName, NewPlayerBaselineV2.DefaultDisplayName, StringComparison.Ordinal))
        {
            return true;
        }

        const string prefix = "Player#";
        return displayName != null
            && displayName.Length == prefix.Length + 4
            && displayName.StartsWith(prefix, StringComparison.Ordinal)
            && displayName[prefix.Length] >= 'A' && displayName[prefix.Length] <= 'Z'
            && displayName[prefix.Length + 1] >= '0' && displayName[prefix.Length + 1] <= '9'
            && displayName[prefix.Length + 2] >= '0' && displayName[prefix.Length + 2] <= '9'
            && displayName[prefix.Length + 3] >= '0' && displayName[prefix.Length + 3] <= '9';
    }

    static bool HasOwnedDefaultHero(RemoteHeroProgress[] heroes)
    {
        if (heroes == null)
        {
            return false;
        }

        for (int index = 0; index < heroes.Length; index++)
        {
            RemoteHeroProgress hero = heroes[index];
            if (hero != null
                && hero.isOwned
                && hero.level >= NewPlayerBaselineV2.DefaultHeroLevel
                && string.Equals(
                    hero.heroId,
                    NewPlayerBaselineV2.DefaultSelectedHeroId,
                    StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    static bool HasMinimumSkillLevels(RemoteSkillProgress[] skills)
    {
        for (int index = 0; index < skills.Length; index++)
        {
            if (skills[index] == null || skills[index].level < NewPlayerBaselineV2.MinimumSkillLevel)
            {
                return false;
            }
        }

        return true;
    }

    static bool HasExpectedInitialBox(RemoteBoxState box)
    {
        if (box == null
            || box.level != NewPlayerBaselineV2.InitialBoxLevel
            || !string.Equals(
                box.selectedSkinId,
                NewPlayerBaselineV2.DefaultBoxSkinId,
                StringComparison.Ordinal)
            || box.skins == null)
        {
            return false;
        }

        bool foundDefaultSkin = false;
        for (int index = 0; index < box.skins.Length; index++)
        {
            RemoteBoxSkinProgress skin = box.skins[index];
            if (skin == null || string.IsNullOrWhiteSpace(skin.skinId))
            {
                return false;
            }

            if (string.Equals(skin.skinId, NewPlayerBaselineV2.DefaultBoxSkinId, StringComparison.Ordinal))
            {
                if (!skin.isUnlocked || foundDefaultSkin)
                {
                    return false;
                }

                foundDefaultSkin = true;
            }
            else if (skin.isUnlocked)
            {
                return false;
            }
        }

        return foundDefaultSkin;
    }

    static bool HasExpectedInitialResources(RemoteResourceState resources)
    {
        return resources != null
            && resources.normalKey == NewPlayerBaselineV2.InitialNormalKey
            && resources.epicKey == NewPlayerBaselineV2.InitialEpicKey
            && resources.dungeonKey == NewPlayerBaselineV2.InitialDungeonKey
            && resources.energy == NewPlayerBaselineV2.InitialEnergy
            && resources.maxEnergy == NewPlayerBaselineV2.DefaultMaxEnergy
            && resources.energyRecoverySeconds == NewPlayerBaselineV2.EnergyRecoverySeconds
            && resources.nextEnergyRecoveryAt == 0
            && resources.serverNow > 0;
    }
}
