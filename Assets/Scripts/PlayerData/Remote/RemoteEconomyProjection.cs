using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Converts the two existing local rune JSON projections into the compact,
/// instance-oriented migration model accepted by the server.  It is a one-time
/// import helper, not a general local-save serializer.
/// </summary>
public sealed class RemoteLegacyRuneMigration
{
    public RemoteRuneInstance[] RuneInstances { get; }
    public string SourceFingerprint { get; }

    public RemoteLegacyRuneMigration(
        RemoteRuneInstance[] runeInstances,
        string sourceFingerprint)
    {
        RuneInstances = runeInstances ?? Array.Empty<RemoteRuneInstance>();
        SourceFingerprint = sourceFingerprint ?? string.Empty;
    }
}

/// <summary>
/// Explicit, one-time import of the small hero-progress aggregate.  This is
/// intentionally not a general local-save serializer: only the server-owned
/// fields are copied and the API validates every hero against its catalog.
/// </summary>
public sealed class RemoteLegacyHeroProgressMigration
{
    public RemoteHeroProgress[] Heroes { get; }
    public string SelectedHeroId { get; }

    public RemoteLegacyHeroProgressMigration(
        RemoteHeroProgress[] heroes,
        string selectedHeroId)
    {
        Heroes = heroes ?? Array.Empty<RemoteHeroProgress>();
        SelectedHeroId = selectedHeroId ?? string.Empty;
    }
}

/// <summary>
/// Explicit one-time import for permanent skill progress. Skill pieces are a
/// possible stage reward, so the server must own this aggregate before a
/// stage reward box can be marked claimed.
/// </summary>
public sealed class RemoteLegacySkillProgressMigration
{
    public RemoteSkillProgress[] Skills { get; }

    public RemoteLegacySkillProgressMigration(RemoteSkillProgress[] skills)
    {
        Skills = skills ?? Array.Empty<RemoteSkillProgress>();
    }
}

/// <summary>
/// Explicit one-time import for stage clear and reward-box state. It contains
/// state only; no historical reward is reissued during migration.
/// </summary>
public sealed class RemoteLegacyStageProgressMigration
{
    public RemoteStageProgress[] Stages { get; }

    public RemoteLegacyStageProgressMigration(RemoteStageProgress[] stages)
    {
        Stages = stages ?? Array.Empty<RemoteStageProgress>();
    }
}

public static class RemoteEconomyProjection
{
    public const string LegacyWalletMigrationVersion = "legacy-wallet-v1";
    public const string LegacyHeroProgressMigrationVersion = "legacy-hero-progress-v1";
    public const string LegacySkillsMigrationVersion = "legacy-skills-v1";
    public const string LegacyStageProgressMigrationVersion = "legacy-stage-progress-v1";
    public const string LegacyRunesMigrationVersion = "legacy-runes-v1";
    public const string BoxStateMigrationVersion = "server-box-state-v1";
    public const string ResourceStateMigrationVersion = "server-resource-state-v1";

    /// <summary>
    /// Converts the server-owned Box aggregate into the live presentation
    /// model. This is deliberately one-way: a SERVER_ONLY_V1 device never
    /// serializes this result back into box_progress.json.
    /// </summary>
    public static BoxProgressData CreateAuthoritativeBoxProgress(RemoteBoxState remoteBox)
    {
        if (remoteBox == null)
        {
            throw new ArgumentNullException(nameof(remoteBox));
        }

        Dictionary<string, BoxSkinProgressData> skinsById = new(StringComparer.Ordinal);
        if (remoteBox.skins != null)
        {
            foreach (RemoteBoxSkinProgress remoteSkin in remoteBox.skins)
            {
                if (remoteSkin == null || string.IsNullOrWhiteSpace(remoteSkin.skinId))
                {
                    throw new InvalidOperationException("The server Box snapshot contains an invalid skin record.");
                }

                string skinId = remoteSkin.skinId.Trim();
                if (skinsById.ContainsKey(skinId))
                {
                    throw new InvalidOperationException(
                        $"The server Box snapshot contains duplicate skin ID '{skinId}'.");
                }

                skinsById.Add(skinId, new BoxSkinProgressData
                {
                    skinId = skinId,
                    isUnlocked = remoteSkin.isUnlocked
                });
            }
        }

        List<BoxSkinProgressData> skins = new(skinsById.Values);
        skins.Sort((left, right) => string.CompareOrdinal(left.skinId, right.skinId));
        return new BoxProgressData
        {
            schemaVersion = 2,
            level = BoxProgressManager.ClampLevel(remoteBox.level),
            selectedSkinId = remoteBox.selectedSkinId?.Trim() ?? string.Empty,
            skins = skins
        };
    }

    public static RemoteLegacyHeroProgressMigration CreateLegacyHeroProgressMigration(
        UserHeroCollectionData heroProgress)
    {
        Dictionary<string, RemoteHeroProgress> heroesById = new(StringComparer.Ordinal);
        if (heroProgress?.heroes != null)
        {
            foreach (HeroProgressData hero in heroProgress.heroes)
            {
                if (hero == null || string.IsNullOrWhiteSpace(hero.heroId))
                {
                    continue;
                }

                string heroId = hero.heroId.Trim();
                if (heroesById.ContainsKey(heroId))
                {
                    throw new InvalidOperationException(
                        $"Local hero progress has duplicate hero ID '{heroId}'.");
                }

                heroesById.Add(heroId, new RemoteHeroProgress
                {
                    heroId = heroId,
                    isOwned = hero.isOwned,
                    level = Math.Max(1, hero.level),
                    exp = Math.Max(0, hero.exp)
                });
            }
        }

        List<RemoteHeroProgress> heroes = new(heroesById.Values);
        heroes.Sort((left, right) => string.CompareOrdinal(left.heroId, right.heroId));
        return new RemoteLegacyHeroProgressMigration(
            heroes.ToArray(),
            heroProgress?.selectedHeroId?.Trim() ?? string.Empty);
    }

    public static UserHeroCollectionData CreateAuthoritativeHeroCollection(
        RemoteHeroState remoteHeroes)
    {
        if (remoteHeroes == null)
        {
            throw new ArgumentNullException(nameof(remoteHeroes));
        }

        List<HeroProgressData> heroes = new();
        if (remoteHeroes.heroes != null)
        {
            foreach (RemoteHeroProgress remoteHero in remoteHeroes.heroes)
            {
                if (remoteHero == null || string.IsNullOrWhiteSpace(remoteHero.heroId))
                {
                    continue;
                }

                heroes.Add(new HeroProgressData
                {
                    heroId = remoteHero.heroId.Trim(),
                    isOwned = remoteHero.isOwned,
                    level = Math.Max(1, remoteHero.level),
                    exp = Math.Max(0, remoteHero.exp)
                });
            }
        }

        heroes.Sort((left, right) => string.CompareOrdinal(left.heroId, right.heroId));
        return new UserHeroCollectionData
        {
            schemaVersion = 1,
            selectedHeroId = remoteHeroes.selectedHeroId?.Trim() ?? string.Empty,
            heroes = heroes
        };
    }

    public static RemoteLegacySkillProgressMigration CreateLegacySkillProgressMigration(
        UserSkillCollectionData skillProgress)
    {
        Dictionary<int, RemoteSkillProgress> skillsById = new();
        if (skillProgress?.skills != null)
        {
            foreach (SkillProgressData skill in skillProgress.skills)
            {
                if (skill == null)
                {
                    continue;
                }

                int skillId = Math.Max(0, skill.skillId);
                if (skillsById.ContainsKey(skillId))
                {
                    throw new InvalidOperationException(
                        $"Local skill progress has duplicate skill ID '{skillId}'.");
                }

                skillsById.Add(skillId, new RemoteSkillProgress
                {
                    skillId = skillId,
                    isOwned = skill.isOwned,
                    level = Math.Max(0, skill.level),
                    exp = Math.Max(0, skill.exp)
                });
            }
        }

        List<RemoteSkillProgress> skills = new(skillsById.Values);
        skills.Sort((left, right) => left.skillId.CompareTo(right.skillId));
        return new RemoteLegacySkillProgressMigration(skills.ToArray());
    }

    public static UserSkillCollectionData CreateAuthoritativeSkillCollection(
        RemoteSkillState remoteSkills)
    {
        if (remoteSkills == null)
        {
            throw new ArgumentNullException(nameof(remoteSkills));
        }

        List<SkillProgressData> skills = new();
        if (remoteSkills.skills != null)
        {
            foreach (RemoteSkillProgress remoteSkill in remoteSkills.skills)
            {
                if (remoteSkill == null)
                {
                    continue;
                }

                skills.Add(new SkillProgressData
                {
                    skillId = Math.Max(0, remoteSkill.skillId),
                    isOwned = remoteSkill.isOwned,
                    level = Math.Max(0, remoteSkill.level),
                    exp = Math.Max(0, remoteSkill.exp)
                });
            }
        }

        skills.Sort((left, right) => left.skillId.CompareTo(right.skillId));
        return new UserSkillCollectionData
        {
            schemaVersion = 2,
            skills = skills
        };
    }

    public static RemoteLegacyStageProgressMigration CreateLegacyStageProgressMigration(
        UserStageProgressData stageProgress)
    {
        Dictionary<string, RemoteStageProgress> stagesById = new(StringComparer.Ordinal);
        if (stageProgress?.stages != null)
        {
            foreach (StageLevelProgressData stage in stageProgress.stages)
            {
                if (stage == null)
                {
                    continue;
                }

                int stageNumber = Math.Max(1, stage.stageNumber);
                int stageLevel = Math.Max(1, stage.stageLevel);
                string stageId = CreateStageId(stageNumber, stageLevel);
                if (stagesById.ContainsKey(stageId))
                {
                    throw new InvalidOperationException(
                        $"Local stage progress has duplicate stage ID '{stageId}'.");
                }

                stagesById.Add(stageId, new RemoteStageProgress
                {
                    stageNumber = stageNumber,
                    stageLevel = stageLevel,
                    cleared = stage.cleared,
                    rewardBoxes = CreateRemoteRewardBoxes(stage.rewardBoxes)
                });
            }
        }

        List<RemoteStageProgress> stages = new(stagesById.Values);
        stages.Sort(CompareStages);
        return new RemoteLegacyStageProgressMigration(stages.ToArray());
    }

    public static UserStageProgressData CreateAuthoritativeStageCollection(
        RemoteStageState remoteStages)
    {
        if (remoteStages == null)
        {
            throw new ArgumentNullException(nameof(remoteStages));
        }

        List<StageLevelProgressData> stages = new();
        if (remoteStages.stages != null)
        {
            foreach (RemoteStageProgress remoteStage in remoteStages.stages)
            {
                if (remoteStage == null)
                {
                    continue;
                }

                stages.Add(new StageLevelProgressData
                {
                    stageNumber = Math.Max(1, remoteStage.stageNumber),
                    stageLevel = Math.Max(1, remoteStage.stageLevel),
                    cleared = remoteStage.cleared,
                    rewardBoxes = CreateLocalRewardBoxes(remoteStage.rewardBoxes)
                });
            }
        }

        stages.Sort((left, right) => CompareStages(
            new RemoteStageProgress { stageNumber = left.stageNumber, stageLevel = left.stageLevel },
            new RemoteStageProgress { stageNumber = right.stageNumber, stageLevel = right.stageLevel }));
        return new UserStageProgressData
        {
            schemaVersion = 1,
            stages = stages
        };
    }

    public static RemoteLegacyRuneMigration CreateLegacyRuneMigration(
        RuneManager runeManager,
        UserHeroCollectionData heroProgress)
    {
        if (runeManager == null)
        {
            throw new ArgumentNullException(nameof(runeManager));
        }

        Dictionary<string, RemoteRuneHeroEligibility> heroById = BuildHeroEligibility(heroProgress);
        List<RemoteRuneInstance> instances = new();
        HashSet<string> ownedRuneIds = new(StringComparer.Ordinal);

        foreach (OwnedRuneData ownedRune in runeManager.GetInventoryOwnedRunesSnapshot())
        {
            instances.Add(CreateRuneInstance(
                ownedRune,
                RemoteRuneLocation.Inventory,
                string.Empty,
                -1,
                ownedRuneIds));
        }

        foreach (HeroRuneEquipData equipment in runeManager.HeroRuneEquipData)
        {
            if (equipment == null || string.IsNullOrWhiteSpace(equipment.heroId))
            {
                continue;
            }

            string heroId = equipment.heroId.Trim();
            bool canRemainEquipped = heroById.TryGetValue(heroId, out RemoteRuneHeroEligibility eligibility)
                && eligibility.isOwned;

            OwnedRuneData[] equippedRunes = equipment.equippedRunes;
            if (equippedRunes == null)
            {
                continue;
            }

            int slotCount = Math.Min(equippedRunes.Length, RuneManager.MaxRuneSlotCount);
            for (int slotIndex = 0; slotIndex < slotCount; slotIndex++)
            {
                if (equippedRunes[slotIndex] == null)
                {
                    continue;
                }

                // Legacy equipment can outlive hero ownership. Preserve the
                // rune instance, but serialize it as inventory until that hero
                // is owned again.
                instances.Add(CreateRuneInstance(
                    equippedRunes[slotIndex],
                    canRemainEquipped ? RemoteRuneLocation.Equipped : RemoteRuneLocation.Inventory,
                    canRemainEquipped ? heroId : string.Empty,
                    canRemainEquipped ? slotIndex : -1,
                    ownedRuneIds));
            }
        }

        instances.Sort((left, right) => string.CompareOrdinal(left.ownedRuneId, right.ownedRuneId));
        List<RemoteRuneHeroEligibility> eligibilityList = new(heroById.Values);
        eligibilityList.Sort((left, right) => string.CompareOrdinal(left.heroId, right.heroId));
        string fingerprint = ComputeFingerprint(instances, eligibilityList);

        return new RemoteLegacyRuneMigration(
            instances.ToArray(),
            fingerprint);
    }

    public static bool IsWalletMigrationComplete(RemoteWalletState wallet)
    {
        return wallet != null
            && string.Equals(
                wallet.migrationVersion,
                LegacyWalletMigrationVersion,
                StringComparison.Ordinal);
    }

    /// <summary>
    /// Resource state is created by the server for every SERVER_ONLY_V1 player
    /// and is never reconstructed from a device's currency JSON. Existing
    /// development players receive the same zeroed server row lazily.
    /// </summary>
    public static bool IsResourceStateComplete(RemoteResourceState resources)
    {
        return resources != null
            && resources.version >= 1
            && string.Equals(
                resources.migrationVersion,
                ResourceStateMigrationVersion,
                StringComparison.Ordinal)
            && resources.normalKey >= 0
            && resources.epicKey >= 0
            && resources.dungeonKey >= 0
            && resources.energy >= 0
            && resources.maxEnergy > 0
            && resources.energy <= CurrencyManager.MaxStoredEnergy
            && resources.energyPurchasesToday >= 0
            && resources.energyRecoverySeconds > 0
            && resources.serverNow > 0;
    }

    public static bool IsHeroMigrationComplete(RemoteHeroState heroes)
    {
        return heroes != null
            && string.Equals(
                heroes.migrationVersion,
                LegacyHeroProgressMigrationVersion,
                StringComparison.Ordinal)
            && heroes.version >= 1
            && heroes.heroes != null;
    }

    public static bool IsSkillMigrationComplete(RemoteSkillState skills)
    {
        return skills != null
            && string.Equals(
                skills.migrationVersion,
                LegacySkillsMigrationVersion,
                StringComparison.Ordinal)
            && skills.version >= 1
            && skills.skills != null;
    }

    public static bool IsStageMigrationComplete(RemoteStageState stages)
    {
        return stages != null
            && string.Equals(
                stages.migrationVersion,
                LegacyStageProgressMigrationVersion,
                StringComparison.Ordinal)
            && stages.version >= 1
            && stages.stages != null;
    }

    public static bool IsRuneMigrationComplete(RemoteRuneState runes)
    {
        return runes != null
            && string.Equals(
                runes.migrationVersion,
                LegacyRunesMigrationVersion,
                StringComparison.Ordinal)
            && string.Equals(runes.migrationStatus, "COMPLETE", StringComparison.Ordinal);
    }

    public static bool IsBoxStateComplete(RemoteBoxState box)
    {
        return box != null
            && box.version >= 1
            && string.Equals(
                box.migrationVersion,
                BoxStateMigrationVersion,
                StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(box.selectedSkinId)
            && box.skins != null;
    }

    static Dictionary<string, RemoteRuneHeroEligibility> BuildHeroEligibility(
        UserHeroCollectionData heroProgress)
    {
        Dictionary<string, RemoteRuneHeroEligibility> result = new(StringComparer.Ordinal);
        if (heroProgress?.heroes == null)
        {
            return result;
        }

        foreach (HeroProgressData hero in heroProgress.heroes)
        {
            if (hero == null || string.IsNullOrWhiteSpace(hero.heroId))
            {
                continue;
            }

            string heroId = hero.heroId.Trim();
            if (result.ContainsKey(heroId))
            {
                throw new InvalidOperationException(
                    $"Local hero progress has duplicate hero ID '{heroId}'.");
            }

            result.Add(heroId, new RemoteRuneHeroEligibility
            {
                heroId = heroId,
                isOwned = hero.isOwned,
                level = Math.Max(1, hero.level)
            });
        }

        return result;
    }

    static RemoteStageRewardBox[] CreateRemoteRewardBoxes(
        IReadOnlyList<StageRewardBoxProgressData> source)
    {
        Dictionary<int, RemoteStageRewardBox> boxesByIndex = new();
        if (source != null)
        {
            foreach (StageRewardBoxProgressData box in source)
            {
                if (box == null)
                {
                    continue;
                }

                int boxIndex = Math.Max(1, box.boxIndex);
                if (boxIndex > StageProgressManager.RewardBoxCount)
                {
                    throw new InvalidOperationException(
                        $"Local stage progress has unsupported reward box '{boxIndex}'.");
                }

                if (boxesByIndex.ContainsKey(boxIndex))
                {
                    throw new InvalidOperationException(
                        $"Local stage progress has duplicate reward box '{boxIndex}'.");
                }

                boxesByIndex.Add(boxIndex, new RemoteStageRewardBox
                {
                    boxIndex = boxIndex,
                    unlocked = box.unlocked,
                    claimed = box.claimed
                });
            }
        }

        for (int boxIndex = 1; boxIndex <= StageProgressManager.RewardBoxCount; boxIndex++)
        {
            if (!boxesByIndex.ContainsKey(boxIndex))
            {
                boxesByIndex.Add(boxIndex, new RemoteStageRewardBox { boxIndex = boxIndex });
            }
        }

        List<RemoteStageRewardBox> boxes = new(boxesByIndex.Values);
        boxes.Sort((left, right) => left.boxIndex.CompareTo(right.boxIndex));
        return boxes.ToArray();
    }

    static List<StageRewardBoxProgressData> CreateLocalRewardBoxes(
        IReadOnlyList<RemoteStageRewardBox> source)
    {
        Dictionary<int, StageRewardBoxProgressData> boxesByIndex = new();
        if (source != null)
        {
            foreach (RemoteStageRewardBox box in source)
            {
                if (box == null || box.boxIndex < 1 || box.boxIndex > StageProgressManager.RewardBoxCount)
                {
                    continue;
                }

                boxesByIndex[box.boxIndex] = new StageRewardBoxProgressData
                {
                    boxIndex = box.boxIndex,
                    unlocked = box.unlocked,
                    claimed = box.claimed
                };
            }
        }

        for (int boxIndex = 1; boxIndex <= StageProgressManager.RewardBoxCount; boxIndex++)
        {
            if (!boxesByIndex.ContainsKey(boxIndex))
            {
                boxesByIndex.Add(boxIndex, new StageRewardBoxProgressData { boxIndex = boxIndex });
            }
        }

        List<StageRewardBoxProgressData> boxes = new(boxesByIndex.Values);
        boxes.Sort((left, right) => left.boxIndex.CompareTo(right.boxIndex));
        return boxes;
    }

    static string CreateStageId(int stageNumber, int stageLevel)
    {
        return $"{stageNumber}-{stageLevel}";
    }

    static int CompareStages(RemoteStageProgress left, RemoteStageProgress right)
    {
        int stageComparison = left.stageNumber.CompareTo(right.stageNumber);
        return stageComparison != 0
            ? stageComparison
            : left.stageLevel.CompareTo(right.stageLevel);
    }

    static RemoteRuneInstance CreateRuneInstance(
        OwnedRuneData ownedRune,
        string location,
        string heroId,
        int slotIndex,
        ISet<string> ownedRuneIds)
    {
        if (ownedRune == null
            || ownedRune.runeData == null
            || string.IsNullOrWhiteSpace(ownedRune.ownedRuneId)
            || string.IsNullOrWhiteSpace(ownedRune.runeData.RuneId))
        {
            throw new InvalidOperationException("Local rune migration contains an incomplete rune instance.");
        }

        if (!ownedRuneIds.Add(ownedRune.ownedRuneId))
        {
            throw new InvalidOperationException(
                $"Local rune migration contains duplicate ownedRuneId '{ownedRune.ownedRuneId}'.");
        }

        return new RemoteRuneInstance
        {
            ownedRuneId = ownedRune.ownedRuneId,
            runeDefinitionId = ownedRune.runeData.RuneId,
            location = location,
            equippedHeroId = heroId,
            equippedSlotIndex = slotIndex
        };
    }

    static string ComputeFingerprint(
        IReadOnlyList<RemoteRuneInstance> instances,
        IReadOnlyList<RemoteRuneHeroEligibility> heroEligibility)
    {
        StringBuilder canonical = new();
        foreach (RemoteRuneHeroEligibility hero in heroEligibility)
        {
            canonical.Append("hero|")
                .Append(hero.heroId).Append('|')
                .Append(hero.isOwned ? '1' : '0').Append('|')
                .Append(hero.level).Append('\n');
        }

        foreach (RemoteRuneInstance rune in instances)
        {
            canonical.Append("rune|")
                .Append(rune.ownedRuneId).Append('|')
                .Append(rune.runeDefinitionId).Append('|')
                .Append(rune.location).Append('|')
                .Append(rune.equippedHeroId).Append('|')
                .Append(rune.equippedSlotIndex).Append('\n');
        }

        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(canonical.ToString()));
        StringBuilder hex = new(hash.Length * 2);
        foreach (byte value in hash)
        {
            hex.Append(value.ToString("x2"));
        }

        return hex.ToString();
    }
}
