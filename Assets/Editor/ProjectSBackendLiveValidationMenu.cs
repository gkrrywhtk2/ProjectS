#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

/// <summary>
/// A deliberate, manually-invoked Unity-to-AWS handshake check. It is kept out
/// of the normal test suite because it uses the current installed guest and a
/// live dev endpoint. The request changes only last-login metadata.
/// </summary>
public static class ProjectSBackendLiveValidationMenu
{
    const string MenuPath = "ProjectS/Backend/Run Current Guest Handshake";
    const string IsolatedEconomyMenuPath = "ProjectS/Backend/Run Isolated Guest Economy Validation";
    const string StarterHeroId = "hero_shuri";
    const string PurchasableHeroId = "hero_soni";
    const int ValidationStageNumber = 1;
    const int ValidationStageLevel = 1;
    static bool isRunning;

    [MenuItem(MenuPath, true)]
    static bool ValidateRunCurrentGuestHandshake()
    {
        ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
        return !isRunning && settings != null && settings.IsConfigured;
    }

    [MenuItem(MenuPath)]
    static void RunCurrentGuestHandshake()
    {
        if (isRunning)
        {
            return;
        }

        _ = RunAsync();
    }

    [MenuItem(IsolatedEconomyMenuPath, true)]
    static bool ValidateRunIsolatedGuestEconomyValidation()
    {
        ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
        return !isRunning && settings != null && settings.IsConfigured;
    }

    /// <summary>
    /// Exercises the real Unity Cognito provider, SigV4 signer, DTOs, and
    /// command outbox against a brand-new guest. It deliberately uses an
    /// in-memory identity provider mode, so the installed editor guest and its
    /// local JSON/PlayerPrefs identity remain untouched. The created server
    /// record is retained for dev audit, just like the shell integration test.
    /// </summary>
    [MenuItem(IsolatedEconomyMenuPath)]
    static void RunIsolatedGuestEconomyValidation()
    {
        if (isRunning)
        {
            return;
        }

        _ = RunIsolatedEconomyAsync();
    }

    static async Task RunAsync()
    {
        isRunning = true;
        try
        {
            ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
            if (settings == null || !settings.IsConfigured)
            {
                throw new InvalidOperationException("ProjectS backend settings are incomplete.");
            }

            using RemoteGuestBootstrapService service = new(settings);
            RemoteGuestBootstrapResult result = await service.HandshakeAsync();
            RemotePlayerState state = result.Bootstrap?.state;
            Debug.Log(
                "[RemoteBootstrap] Live Unity handshake succeeded. " +
                $"runtimePlatform={ProjectSClientPlatform.Current}, " +
                $"serverLastLoginPlatform={state?.lastLoginPlatform}, " +
                $"lastLoginAt={state?.lastLoginAt}.");
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "[RemoteBootstrap] Live Unity handshake failed. " +
                exception.Message);
        }
        finally
        {
            isRunning = false;
        }
    }

    static async Task RunIsolatedEconomyAsync()
    {
        isRunning = true;
        try
        {
            ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
            if (settings == null || !settings.IsConfigured)
            {
                throw new InvalidOperationException("ProjectS backend settings are incomplete.");
            }

            RemoteLegacyHeroProgressMigration localHeroes = CreateIsolatedHeroMigration();
            RemoteLegacyRuneMigration localRunes = new(
                Array.Empty<RemoteRuneInstance>(),
                "unity-isolated-empty-runes-" + Guid.NewGuid().ToString("N"));
            RemoteLegacySkillProgressMigration localSkills = CreateIsolatedSkillMigration();
            RemoteLegacyStageProgressMigration localStages = CreateIsolatedStageMigration();

            using CognitoGuestCredentialProvider provider = new(settings, persistIdentity: false);
            using RemotePlayerDataStore remote = new(settings, provider);

            RemotePlayerBootstrapResponse bootstrap = await remote.LoadBootstrapAsync();
            Require(bootstrap?.state != null && bootstrap.state.version == 1,
                "The isolated guest did not receive a fresh bootstrap state.");
            Require(string.Equals(
                    bootstrap.state.lastLoginPlatform,
                    ProjectSClientPlatform.Current,
                    StringComparison.Ordinal),
                "The isolated guest did not persist Unity's runtime platform.");

            RemotePlayerMutationResponse profileMigration = await remote.MigrateLegacyUserProfileAsync(
                new RemotePlayerProfile
                {
                    displayName = "Unity Isolated Tester",
                    equippedProfileIconId = string.Empty
                },
                bootstrap.state.version,
                Guid.NewGuid().ToString("N"));
            Require(RemoteUserProfileProjection.IsMigrationComplete(profileMigration?.state),
                "The isolated guest profile migration was not accepted.");

            using RemoteEconomySyncService economy = new(remote);
            RemoteEconomySyncResult initialization = await economy.InitializeAsync(
                new CurrencyData { gold = 2_000, gem = 5_000 },
                localHeroes,
                localRunes,
                localSkills,
                localStages,
                migrateSkills: true,
                migrateStages: true);
            Require(RemoteEconomyProjection.IsWalletMigrationComplete(initialization.Snapshot.wallet),
                "The isolated guest wallet migration was not accepted.");
            Require(RemoteEconomyProjection.IsHeroMigrationComplete(initialization.Snapshot.heroes),
                "The isolated guest hero migration was not accepted.");
            Require(RemoteEconomyProjection.IsRuneMigrationComplete(initialization.Snapshot.runes),
                "The isolated guest rune migration was not accepted.");
            Require(RemoteEconomyProjection.IsSkillMigrationComplete(initialization.Snapshot.skills),
                "The isolated guest skill migration was not accepted.");
            Require(RemoteEconomyProjection.IsStageMigrationComplete(initialization.Snapshot.stages),
                "The isolated guest stage migration was not accepted.");

            RemoteEconomyCommandResult purchase = await economy.PurchaseHeroAsync(PurchasableHeroId);
            Require(purchase.IsSuccess && purchase.Snapshot.wallet.gem == 4_000,
                "The isolated guest hero purchase was not atomically confirmed.");

            RemoteEconomyCommandResult upgrade = await economy.UpgradeHeroAsync(StarterHeroId);
            Require(upgrade.IsSuccess && upgrade.Snapshot.wallet.gold == 1_900,
                "The isolated guest hero upgrade was not atomically confirmed.");

            RemoteEconomyCommandResult select = await economy.SelectHeroAsync(StarterHeroId);
            Require(select.IsSuccess
                && string.Equals(select.Snapshot.heroes.selectedHeroId, StarterHeroId, StringComparison.Ordinal),
                "The isolated guest selected hero was not atomically confirmed.");

            RemoteEconomyCommandResult startStage = await economy.StartStageRunAsync(
                ValidationStageNumber,
                ValidationStageLevel);
            Require(startStage.IsSuccess
                && startStage.ActiveStageRun != null
                && startStage.ActiveStageRun.stageNumber == ValidationStageNumber
                && startStage.ActiveStageRun.stageLevel == ValidationStageLevel,
                "The isolated guest stage run was not authorized by the server.");

            RemoteEconomyCommandResult prematureCompletion = await economy.CompleteStageAsync(
                startStage.ActiveStageRun.runId,
                healthPermille: 1000);
            Require(!prematureCompletion.IsSuccess
                && string.Equals(prematureCompletion.ErrorCode, "STAGE_RUN_TOO_SHORT", StringComparison.Ordinal),
                "The server did not enforce the isolated stage run's minimum completion time.");

            Debug.Log(
                "[RemoteEconomy] Live Unity isolated guest validation succeeded. " +
                $"runtimePlatform={ProjectSClientPlatform.Current}, " +
                $"walletVersion={select.Snapshot.wallet.version}, " +
                $"heroVersion={select.Snapshot.heroes.version}, " +
                $"skillVersion={prematureCompletion.Snapshot.skills.version}, " +
                $"stageVersion={prematureCompletion.Snapshot.stages.version}, " +
                $"selectedHeroId={select.Snapshot.heroes.selectedHeroId}.");
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "[RemoteEconomy] Live Unity isolated guest validation failed. " +
                exception);
        }
        finally
        {
            isRunning = false;
        }
    }

    static RemoteLegacyHeroProgressMigration CreateIsolatedHeroMigration()
    {
        string[] guids = AssetDatabase.FindAssets("t:HeroData");
        Dictionary<string, RemoteHeroProgress> heroesById = new(StringComparer.Ordinal);
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            HeroData hero = AssetDatabase.LoadAssetAtPath<HeroData>(path);
            if (hero == null || string.IsNullOrWhiteSpace(hero.HeroId))
            {
                continue;
            }

            string heroId = hero.HeroId.Trim();
            if (heroesById.ContainsKey(heroId))
            {
                throw new InvalidOperationException(
                    $"Duplicate HeroData asset ID found during isolated validation: {heroId}.");
            }

            heroesById.Add(heroId, new RemoteHeroProgress
            {
                heroId = heroId,
                isOwned = string.Equals(heroId, StarterHeroId, StringComparison.Ordinal),
                level = 1,
                exp = string.Equals(heroId, StarterHeroId, StringComparison.Ordinal) ? 100 : 0
            });
        }

        if (!heroesById.ContainsKey(StarterHeroId) || !heroesById.ContainsKey(PurchasableHeroId))
        {
            throw new InvalidOperationException(
                "The current HeroData catalog is missing an isolated-validation hero.");
        }

        List<RemoteHeroProgress> heroes = new(heroesById.Values);
        heroes.Sort((left, right) => string.CompareOrdinal(left.heroId, right.heroId));
        return new RemoteLegacyHeroProgressMigration(heroes.ToArray(), string.Empty);
    }

    static RemoteLegacySkillProgressMigration CreateIsolatedSkillMigration()
    {
        string[] guids = AssetDatabase.FindAssets("t:SkillDefinitionSO");
        Dictionary<int, RemoteSkillProgress> skillsById = new();
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            SkillDefinitionSO skill = AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>(path);
            if (skill == null)
            {
                continue;
            }

            if (skillsById.ContainsKey(skill.SkillId))
            {
                throw new InvalidOperationException(
                    $"Duplicate SkillDefinitionSO asset ID found during isolated validation: {skill.SkillId}.");
            }

            skillsById.Add(skill.SkillId, new RemoteSkillProgress
            {
                skillId = skill.SkillId,
                isOwned = skill.OwnedOnFirstLaunch,
                level = 0,
                exp = 0
            });
        }

        if (skillsById.Count == 0)
        {
            throw new InvalidOperationException(
                "No SkillDefinitionSO assets were found for isolated validation.");
        }

        List<RemoteSkillProgress> skills = new(skillsById.Values);
        skills.Sort((left, right) => left.skillId.CompareTo(right.skillId));
        return new RemoteLegacySkillProgressMigration(skills.ToArray());
    }

    static RemoteLegacyStageProgressMigration CreateIsolatedStageMigration()
    {
        return new RemoteLegacyStageProgressMigration(new[]
        {
            new RemoteStageProgress
            {
                stageNumber = ValidationStageNumber,
                stageLevel = ValidationStageLevel,
                cleared = false,
                rewardBoxes = new[]
                {
                    new RemoteStageRewardBox { boxIndex = 1, unlocked = false, claimed = false },
                    new RemoteStageRewardBox { boxIndex = 2, unlocked = false, claimed = false },
                    new RemoteStageRewardBox { boxIndex = 3, unlocked = false, claimed = false }
                }
            }
        });
    }

    static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
#endif
