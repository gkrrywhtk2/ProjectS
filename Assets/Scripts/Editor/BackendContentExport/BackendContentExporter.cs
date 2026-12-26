using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class BackendContentExporter
{
    const string DefaultSettingsAssetPath = "Assets/BackendContent/BackendContentExportSettings.asset";

    [MenuItem("ProjectS/Backend/Create Content Export Settings")]
    public static void CreateContentExportSettings()
    {
        BackendContentExportSettings settings = FindSettings();
        if (settings != null)
        {
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
            return;
        }

        string directory = Path.GetDirectoryName(DefaultSettingsAssetPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        settings = ScriptableObject.CreateInstance<BackendContentExportSettings>();
        settings.heroProgression = HeroProgressionExport.CreateDefault();
        AssetDatabase.CreateAsset(settings, DefaultSettingsAssetPath);
        AssetDatabase.SaveAssets();
        Selection.activeObject = settings;
        EditorGUIUtility.PingObject(settings);
        Debug.Log($"[BackendContentExporter] Created settings: {DefaultSettingsAssetPath}. Review hero progression values before exporting.");
    }

    [MenuItem("ProjectS/Backend/Export Content v1")]
    public static void ExportContent()
    {
        BackendContentExportSettings settings = FindSettings();
        if (settings == null)
        {
            Debug.LogError("[BackendContentExporter] Missing BackendContentExportSettings. Use ProjectS/Backend/Create Content Export Settings, set the hero progression values, then export.");
            return;
        }

        BackendContentExportDocument document = BuildDocument(settings);
        List<string> errors = Validate(document);
        if (errors.Count > 0)
        {
            Debug.LogError("[BackendContentExporter] Export stopped:\n- " + string.Join("\n- ", errors));
            return;
        }

        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string outputPath = Path.GetFullPath(Path.Combine(projectRoot, settings.outputRelativePath));
        if (!outputPath.StartsWith(projectRoot, StringComparison.Ordinal))
        {
            Debug.LogError($"[BackendContentExporter] Output path must remain within the project: {settings.outputRelativePath}");
            return;
        }

        string outputDirectory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        File.WriteAllText(outputPath, JsonUtility.ToJson(document, true), new UTF8Encoding(false));
        if (outputPath == Path.Combine(projectRoot, "Docs", "BackendContent", "content.v1.json"))
            HeroPriceSync.Generate();
        AssetDatabase.Refresh();
        Debug.Log($"[BackendContentExporter] Exported {document.contentVersion} to {outputPath}");
    }

    public static BackendContentExportDocument BuildDocument(BackendContentExportSettings settings)
    {
        if (settings == null)
        {
            throw new ArgumentNullException(nameof(settings));
        }

        settings.heroProgression ??= HeroProgressionExport.CreateDefault();
        settings.heroProgression.Normalize();
        settings.newPlayerBaseline ??= NewPlayerBaselineExport.CreateDefault();
        settings.newPlayerBaseline.Normalize();
        settings.stageProfilePathPrefixes ??= BackendContentExportSettings.CreateDefaultStageProfilePathPrefixes();
        if (settings.stageProfilePathPrefixes.Count == 0)
        {
            settings.stageProfilePathPrefixes = BackendContentExportSettings.CreateDefaultStageProfilePathPrefixes();
        }

        BackendContentExportDocument document = new()
        {
            schemaVersion = Mathf.Max(1, settings.contentSchemaVersion),
            releaseId = settings.releaseId?.Trim() ?? string.Empty,
            newPlayerBaseline = CopyNewPlayerBaseline(settings.newPlayerBaseline),
            heroProgression = ApplyHeroUpgradeGoldCostCsv(CopyHeroProgression(settings.heroProgression)),
            boxProgression = BuildBoxProgression(),
            boxSkins = BuildBoxSkins(),
            heroes = BuildHeroes(),
            runes = BuildRunes(),
            skills = BuildSkills(),
            rewardItems = BuildRewardItems(),
            shopBoxes = BuildShopBoxes(),
            stageRewardBoxes = BuildStageRewardBoxes(),
            stages = BuildStages(settings.stageProfilePathPrefixes),
            dailyDeals = BuildDailyDeals()
        };

        // Hash only stable gameplay content. The output intentionally has no generated timestamp,
        // so an unchanged content set keeps the same version in source control and on the server.
        document.heroContentVersion = "sha256:" + CalculateSha256(JsonUtility.ToJson(new HeroContentVersionExport
        {
            heroProgression = document.heroProgression,
            heroes = document.heroes
        }));
        document.skillContentVersion = "sha256:" + CalculateSha256(JsonUtility.ToJson(new SkillContentVersionExport
        {
            skills = document.skills
        }));
        document.stageContentVersion = "sha256:" + CalculateSha256(JsonUtility.ToJson(new StageContentVersionExport
        {
            rewardItems = document.rewardItems,
            stageRewardBoxes = document.stageRewardBoxes,
            stages = document.stages
        }));
        document.boxContentVersion = "sha256:" + CalculateSha256(JsonUtility.ToJson(new BoxContentVersionExport
        {
            boxProgression = document.boxProgression,
            boxSkins = document.boxSkins
        }));
        document.contentVersion = "sha256:" + CalculateSha256(JsonUtility.ToJson(document));
        return document;
    }

    static List<HeroContentExport> BuildHeroes()
    {
        List<HeroContentExport> heroes = new();
        foreach (HeroData hero in LoadAssets<HeroData>())
        {
            heroes.Add(new HeroContentExport
            {
                heroId = hero.HeroId,
                rank = hero.rank.ToString(),
                purchaseGemPrice = hero.price,
                baseAttackPower = hero.BaseAttackPower,
                attackSpeed = hero.AttackSpeed,
                criticalChance = hero.CriticalChance,
                criticalDamage = hero.CriticalDamage
            });
        }

        heroes.Sort((left, right) => string.CompareOrdinal(left.heroId, right.heroId));
        return heroes;
    }

    static List<RuneContentExport> BuildRunes()
    {
        List<RuneContentExport> runes = new();
        foreach (RuneData rune in LoadAssets<RuneData>())
        {
            RuneContentExport exportedRune = new()
            {
                runeId = rune.RuneId,
                grade = rune.Grade.ToString(),
                sellGold = Mathf.Max(0, rune.SellPrice)
            };

            IReadOnlyList<RuneEffect> effects = rune.Effects;
            if (effects != null)
            {
                for (int index = 0; index < effects.Count; index++)
                {
                    RuneEffect effect = effects[index];
                    exportedRune.effects.Add(new RuneEffectContentExport
                    {
                        effectType = effect.EffectType.ToString(),
                        value = effect.Value,
                        skillId = effect.SkillId
                    });
                }
            }

            runes.Add(exportedRune);
        }

        runes.Sort((left, right) => string.CompareOrdinal(left.runeId, right.runeId));
        return runes;
    }

    static List<SkillContentExport> BuildSkills()
    {
        List<SkillContentExport> skills = new();
        foreach (SkillDefinitionSO skill in LoadAssets<SkillDefinitionSO>())
        {
            SkillContentExport exportedSkill = new()
            {
                skillId = skill.SkillId,
                maxLevel = skill.MaxPermanentLevel,
                ownedOnFirstLaunch = skill.OwnedOnFirstLaunch,
                requiredPlayerLevel = skill.RequiredPlayerLevel,
                released = skill.IsReleased
            };

            for (int currentLevel = 1; currentLevel < exportedSkill.maxLevel; currentLevel++)
            {
                exportedSkill.upgrades.Add(new SkillUpgradeContentExport
                {
                    currentLevel = currentLevel,
                    requiredExp = skill.GetUpgradeExpCostForLevel(currentLevel),
                    goldCost = skill.GetUpgradeGoldCostForLevel(currentLevel, 0)
                });
            }

            skills.Add(exportedSkill);
        }

        skills.Sort((left, right) => left.skillId.CompareTo(right.skillId));
        return skills;
    }

    static List<RewardItemContentExport> BuildRewardItems()
    {
        List<RewardItemContentExport> items = new();
        Dictionary<string, RewardItemContentExport> itemsById = new(StringComparer.Ordinal);
        foreach (RewardItemData item in LoadAssets<RewardItemData>())
        {
            RewardItemContentExport exportedItem = BuildRewardItem(item);
            if (string.IsNullOrWhiteSpace(exportedItem.itemId)
                || !itemsById.TryGetValue(exportedItem.itemId, out RewardItemContentExport existingItem))
            {
                items.Add(exportedItem);
                if (!string.IsNullOrWhiteSpace(exportedItem.itemId))
                {
                    itemsById.Add(exportedItem.itemId, exportedItem);
                }

                continue;
            }

            // Two visual assets may represent the same logical reward (the current project has
            // two Gem assets). Keep one only when their server-facing semantics are identical.
            // A semantic mismatch remains in the list and is rejected as a duplicate by Validate.
            if (!HasSameRewardSemantics(existingItem, exportedItem))
            {
                items.Add(exportedItem);
            }
        }

        items.Sort((left, right) => string.CompareOrdinal(left.itemId, right.itemId));
        return items;
    }

    static List<ShopBoxContentExport> BuildShopBoxes()
    {
        List<ShopBoxContentExport> boxes = new();
        foreach (ShopBoxData box in LoadAssets<ShopBoxData>())
        {
            ShopBoxContentExport exportedBox = new()
            {
                boxId = box.BoxId,
                grade = box.Grade.ToString(),
                gemPrice = box.GemPrice
            };

            ShopBoxDropPool dropPool = box.DropPool;
            if (dropPool != null)
            {
                exportedBox.drawCount = dropPool.DrawCount;
                exportedBox.mergeDuplicateItems = dropPool.MergeDuplicateItems;
                IReadOnlyList<WeightedRewardEntry> entries = dropPool.Entries;
                if (entries != null)
                {
                    for (int index = 0; index < entries.Count; index++)
                    {
                        WeightedRewardEntry entry = entries[index];
                        int selectionWeight = dropPool.GetSelectionWeight(entry);
                        if (selectionWeight <= 0)
                        {
                            continue;
                        }

                        exportedBox.dropEntries.Add(new WeightedRewardContentExport
                        {
                            itemId = entry.Item != null ? entry.Item.ItemId : string.Empty,
                            minCount = entry.MinCount,
                            maxCount = entry.MaxCount,
                            // Flatten internal tiers into equivalent v1 weights, keeping server odds identical.
                            weight = selectionWeight
                        });
                    }
                }
            }

            boxes.Add(exportedBox);
        }

        boxes.Sort((left, right) => string.CompareOrdinal(left.boxId, right.boxId));
        return boxes;
    }

    static List<StageRewardBoxContentExport> BuildStageRewardBoxes()
    {
        List<StageRewardBoxContentExport> boxes = new();
        foreach (StageRewardBoxTable table in LoadAssets<StageRewardBoxTable>())
        {
            IReadOnlyList<StageRewardBoxRewardEntry> entries = table.Rewards;
            if (entries == null)
            {
                continue;
            }

            for (int index = 0; index < entries.Count; index++)
            {
                StageRewardBoxRewardEntry entry = entries[index];
                if (entry == null)
                {
                    continue;
                }

                StageRewardBoxContentExport exportedBox = new()
                {
                    stageNumber = entry.StageNumber,
                    stageLevel = entry.StageLevel,
                    boxIndex = entry.BoxIndex
                };
                AddRewardStacks(exportedBox.rewards, entry.Rewards);
                boxes.Add(exportedBox);
            }
        }

        boxes.Sort(CompareStageRewardBoxes);
        return boxes;
    }

    static List<StageContentExport> BuildStages(IReadOnlyList<string> includedPathPrefixes)
    {
        List<StageContentExport> stages = new();
        foreach (StageSpawnProfile stage in LoadAssets<StageSpawnProfile>())
        {
            if (!IsIncludedStageProfile(stage, includedPathPrefixes))
            {
                continue;
            }

            StageContentExport exportedStage = new()
            {
                stageNumber = stage.StageNumber,
                stageLevel = stage.StageLevel,
                playMode = stage.PlayMode.ToString(),
                recordStageClearProgress = stage.RecordStageClearProgress,
                targetWaveCount = stage.TargetWaveCount,
                waveDurationSeconds = stage.WaveDurationSeconds,
                minimumCompletionSeconds = Mathf.CeilToInt(stage.TargetDurationSeconds)
            };

            StageResultReward resultReward = stage.ResultReward;
            if (resultReward != null)
            {
                AddRewardStacks(exportedStage.perfectClearRewards, resultReward.PerfectClearRewards);
                AddRewardStacks(exportedStage.clearRewards, resultReward.ClearRewards);
                AddRewardStacks(exportedStage.giveUpRewards, resultReward.GiveUpRewards);
            }

            IReadOnlyList<StageUnlockRequirement> requirements = stage.UnlockRequirements;
            if (requirements != null)
            {
                for (int index = 0; index < requirements.Count; index++)
                {
                    StageUnlockRequirement requirement = requirements[index];
                    if (requirement == null)
                    {
                        continue;
                    }

                    exportedStage.unlockRequirements.Add(new StageUnlockRequirementContentExport
                    {
                        stageNumber = requirement.RequiredStageNumber,
                        stageLevel = requirement.RequiredStageLevel
                    });
                }
            }

            stages.Add(exportedStage);
        }

        stages.Sort((left, right) =>
        {
            int stageComparison = left.stageNumber.CompareTo(right.stageNumber);
            return stageComparison != 0 ? stageComparison : left.stageLevel.CompareTo(right.stageLevel);
        });
        return stages;
    }

    static List<DailyDealContentExport> BuildDailyDeals()
    {
        List<DailyDealContentExport> deals = new();
        foreach (DailydealsDefinition definition in LoadAssets<DailydealsDefinition>())
        {
            AddDailyDeals(deals, definition.GuaranteedItems, "guaranteed");
            AddDailyDeals(deals, definition.RandomItems, "random");
        }

        deals.Sort((left, right) => string.CompareOrdinal(left.itemId, right.itemId));
        return deals;
    }

    static void AddDailyDeals(
        List<DailyDealContentExport> target,
        IReadOnlyList<DailyDealItemDefinition> source,
        string pool)
    {
        if (source == null)
        {
            return;
        }

        for (int index = 0; index < source.Count; index++)
        {
            DailyDealItemDefinition deal = source[index];
            if (deal == null)
            {
                continue;
            }

            target.Add(new DailyDealContentExport
            {
                itemId = deal.ItemId,
                pool = pool,
                paymentType = deal.PaymentType.ToString(),
                price = deal.Price,
                weight = deal.Weight,
                enabled = deal.IsEnabled,
                reward = BuildRewardStack(deal.CreateRewardStack())
            });
        }
    }

    // HeroUpgradeGoldCost.csv is the single source of truth for hero level-up gold costs (client + server).
    static HeroProgressionExport ApplyHeroUpgradeGoldCostCsv(HeroProgressionExport progression)
    {
        TextAsset csv = HeroUpgradeGoldCostTable.LoadDefaultAsset();
        if (csv == null)
        {
            return progression;
        }

        if (!HeroUpgradeGoldCostTable.TryParse(csv.text, out Dictionary<string, HeroUpgradeGoldCostTable.Entry> entries))
        {
            throw new InvalidOperationException("HeroUpgradeGoldCost.csv could not be parsed. Expected rows: rank,baseGoldCost,increaseGoldCostPerLevel.");
        }

        progression.rankUpgradeCosts.Clear();
        foreach (HeroData.Rank rank in Enum.GetValues(typeof(HeroData.Rank)))
        {
            // Always export the enum spelling so the server's rank lookup matches regardless of CSV casing.
            if (!entries.TryGetValue(rank.ToString(), out HeroUpgradeGoldCostTable.Entry entry))
            {
                throw new InvalidOperationException($"HeroUpgradeGoldCost.csv is missing a row for rank '{rank}'.");
            }

            progression.rankUpgradeCosts.Add(new HeroRankUpgradeCostExport
            {
                rank = rank.ToString(),
                baseGoldCost = entry.BaseGoldCost,
                increaseGoldCostPerLevel = entry.IncreaseGoldCostPerLevel
            });
        }

        progression.rankUpgradeCosts.Sort((left, right) => string.CompareOrdinal(left.rank, right.rank));
        return progression;
    }

    static HeroProgressionExport CopyHeroProgression(HeroProgressionExport source)
    {
        HeroProgressionExport copy = new()
        {
            maxLevel = source.maxLevel,
            expPerLevel = source.expPerLevel
        };

        if (source.rankUpgradeCosts == null)
        {
            return copy;
        }

        for (int index = 0; index < source.rankUpgradeCosts.Count; index++)
        {
            HeroRankUpgradeCostExport cost = source.rankUpgradeCosts[index];
            if (cost == null)
            {
                continue;
            }

            copy.rankUpgradeCosts.Add(new HeroRankUpgradeCostExport
            {
                rank = cost.rank,
                baseGoldCost = cost.baseGoldCost,
                increaseGoldCostPerLevel = cost.increaseGoldCostPerLevel
            });
        }

        copy.rankUpgradeCosts.Sort((left, right) => string.CompareOrdinal(left.rank, right.rank));
        return copy;
    }

    static NewPlayerBaselineExport CopyNewPlayerBaseline(NewPlayerBaselineExport source)
    {
        return new NewPlayerBaselineExport
        {
            version = source.version,
            displayName = source.displayName,
            equippedProfileIconId = source.equippedProfileIconId,
            tutorialComplete = source.tutorialComplete,
            initialGold = source.initialGold,
            initialGem = source.initialGem,
            initialNormalKey = source.initialNormalKey,
            initialEpicKey = source.initialEpicKey,
            initialDungeonKey = source.initialDungeonKey,
            initialEnergy = source.initialEnergy,
            defaultMaxEnergy = source.defaultMaxEnergy,
            energyRecoverySeconds = source.energyRecoverySeconds,
            defaultSelectedHeroId = source.defaultSelectedHeroId,
            defaultHeroLevel = source.defaultHeroLevel,
            minimumSkillLevel = source.minimumSkillLevel,
            stageProgressStartsEmpty = source.stageProgressStartsEmpty,
            initialRuneInstanceCount = source.initialRuneInstanceCount,
            defaultBoxLevel = source.defaultBoxLevel,
            defaultBoxSkinId = source.defaultBoxSkinId
        };
    }

    static BoxProgressionContentExport BuildBoxProgression()
    {
        BoxProgressionContentExport progression = new()
        {
            minLevel = BoxProgressManager.MinLevel,
            maxLevel = BoxProgressManager.MaxLevel,
            baseMaxHealth = BoxProgressManager.BaseMaxHealth,
            maxHealthIncreasePerLevel = BoxProgressManager.MaxHealthIncreasePerLevel,
            maxLevelMaxHealth = BoxProgressManager.MaxLevelMaxHealth,
            baseUpgradeGoldCost = BoxProgressManager.BaseUpgradeCost,
            upgradeGoldCostIncreasePerLevel = BoxProgressManager.UpgradeCostIncreasePerLevel
        };

        for (int level = progression.minLevel; level <= progression.maxLevel; level++)
        {
            progression.levels.Add(new BoxLevelContentExport
            {
                level = level,
                maxHealth = BoxProgressManager.GetMaxHealthForLevel(level),
                upgradeGoldCost = BoxProgressManager.GetUpgradeCostForLevel(level)
            });
        }

        return progression;
    }

    static List<BoxSkinContentExport> BuildBoxSkins()
    {
        List<BoxSkinContentExport> skins = new();
        foreach (BoxSkinSO skin in LoadAssets<BoxSkinSO>())
        {
            skins.Add(new BoxSkinContentExport
            {
                skinId = skin.SkinId,
                unlockConditionType = skin.UnlockConditionType.ToString(),
                requiredStageNumber = skin.RequiredStageNumber,
                requiredStageLevel = skin.RequiredStageLevel,
                requiredBoxLevel = skin.RequiredBoxLevel,
                isDefaultSkin = skin.IsDefaultSkin,
                displayOrder = skin.DisplayOrder
            });
        }

        skins.Sort((left, right) => string.CompareOrdinal(left.skinId, right.skinId));
        return skins;
    }

    static RewardItemContentExport BuildRewardItem(RewardItemData item)
    {
        return new RewardItemContentExport
        {
            itemId = item != null ? item.ItemId : string.Empty,
            itemType = item != null ? item.ItemType.ToString() : string.Empty,
            skillId = item != null && item.SkillDefinition != null ? item.SkillDefinition.SkillId : -1,
            runeId = item != null && item.RuneData != null ? item.RuneData.RuneId : string.Empty,
            heroId = item != null && item.HeroData != null ? item.HeroData.HeroId : string.Empty
        };
    }

    static bool HasSameRewardSemantics(RewardItemContentExport left, RewardItemContentExport right)
    {
        return string.Equals(left.itemType, right.itemType, StringComparison.Ordinal)
            && left.skillId == right.skillId
            && string.Equals(left.runeId, right.runeId, StringComparison.Ordinal)
            && string.Equals(left.heroId, right.heroId, StringComparison.Ordinal);
    }

    static bool IsIncludedStageProfile(StageSpawnProfile stage, IReadOnlyList<string> includedPathPrefixes)
    {
        if (stage == null || includedPathPrefixes == null || includedPathPrefixes.Count == 0)
        {
            return false;
        }

        string path = AssetDatabase.GetAssetPath(stage);
        for (int index = 0; index < includedPathPrefixes.Count; index++)
        {
            string prefix = includedPathPrefixes[index]?.Trim().Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(prefix))
            {
                continue;
            }

            // Stage content sources are directories. Require the path boundary
            // so a prefix such as ".../Stage1/" never pulls in experimental
            // siblings such as StageSpawnProfile0.asset.
            if (!prefix.EndsWith("/", StringComparison.Ordinal))
            {
                prefix += "/";
            }

            if (path.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    static RewardStackContentExport BuildRewardStack(RewardItemStack stack)
    {
        return new RewardStackContentExport
        {
            itemId = stack.Item != null ? stack.Item.ItemId : string.Empty,
            count = stack.Count
        };
    }

    static void AddRewardStacks(List<RewardStackContentExport> target, IReadOnlyList<RewardItemStack> stacks)
    {
        if (stacks == null)
        {
            return;
        }

        for (int index = 0; index < stacks.Count; index++)
        {
            target.Add(BuildRewardStack(stacks[index]));
        }
    }

    static List<T> LoadAssets<T>() where T : UnityEngine.Object
    {
        string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");
        List<T> assets = new();
        for (int index = 0; index < guids.Length; index++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[index]);
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset != null)
            {
                assets.Add(asset);
            }
        }

        assets.Sort((left, right) => string.CompareOrdinal(AssetDatabase.GetAssetPath(left), AssetDatabase.GetAssetPath(right)));
        return assets;
    }

    static BackendContentExportSettings FindSettings()
    {
        List<BackendContentExportSettings> settings = LoadAssets<BackendContentExportSettings>();
        return settings.Count > 0 ? settings[0] : null;
    }

    public static List<string> Validate(BackendContentExportDocument document)
    {
        List<string> errors = new();
        ValidateUniqueIds(document.heroes, value => value.heroId, "heroId", errors);
        foreach (var hero in document.heroes)
        {
            bool starter = hero.heroId == document.newPlayerBaseline?.defaultSelectedHeroId;
            if (starter ? hero.purchaseGemPrice != 0 : hero.purchaseGemPrice <= 0)
                errors.Add($"Invalid gem price for '{hero.heroId}'. Only the starter must cost zero.");
        }
        ValidateUniqueIds(document.runes, value => value.runeId, "runeId", errors);
        ValidateUniqueIds(document.rewardItems, value => value.itemId, "reward itemId", errors);
        ValidateUniqueIds(document.shopBoxes, value => value.boxId, "shop boxId", errors);
        ValidateUniqueIds(document.dailyDeals, value => value.itemId, "daily deal itemId", errors);
        ValidateUniqueIds(document.boxSkins, value => value.skinId, "box skinId", errors);
        ValidateUniqueStageIds(document.stages, errors);
        ValidateUniqueStageRewardBoxIds(document.stageRewardBoxes, errors);
        ValidateNewPlayerBaseline(document, errors);

        HashSet<string> heroIds = new(StringComparer.Ordinal);
        foreach (HeroContentExport hero in document.heroes) heroIds.Add(hero.heroId);
        foreach (RewardItemContentExport item in document.rewardItems)
        {
            if (item.itemType == nameof(RewardItemType.HeroExp)
                && (string.IsNullOrWhiteSpace(item.heroId) || !heroIds.Contains(item.heroId)))
                errors.Add($"Hero EXP reward '{item.itemId}' references missing hero '{item.heroId}'.");
        }

        for (int stageIndex = 0; stageIndex < document.stages.Count; stageIndex++)
        {
            StageContentExport stage = document.stages[stageIndex];
            if (stage.recordStageClearProgress && stage.minimumCompletionSeconds < 1)
            {
                errors.Add(
                    $"Stage '{stage.stageNumber}-{stage.stageLevel}' records clear progress but has no server completion duration.");
            }
        }

        for (int index = 0; index < document.shopBoxes.Count; index++)
        {
            ShopBoxContentExport box = document.shopBoxes[index];
            if (string.IsNullOrWhiteSpace(box.boxId))
            {
                errors.Add("A ShopBoxData asset has an empty boxId.");
            }

            if (box.dropEntries.Count == 0)
            {
                errors.Add($"Shop box '{box.boxId}' has no drop entries.");
            }
        }

        ValidateRewardReferences(document, errors);
        return errors;
    }

    static void ValidateNewPlayerBaseline(BackendContentExportDocument document, List<string> errors)
    {
        NewPlayerBaselineExport baseline = document.newPlayerBaseline;
        if (baseline == null)
        {
            errors.Add("NewPlayerBaselineV2 is missing.");
            return;
        }

        if (baseline.version != NewPlayerBaselineV2.Version
            || !string.Equals(baseline.displayName, NewPlayerBaselineV2.DefaultDisplayName, StringComparison.Ordinal)
            || !string.Equals(
                baseline.equippedProfileIconId,
                NewPlayerBaselineV2.DefaultEquippedProfileIconId,
                StringComparison.Ordinal)
            || baseline.tutorialComplete != NewPlayerBaselineV2.InitialTutorialComplete
            || baseline.initialGold != NewPlayerBaselineV2.InitialGold
            || baseline.initialGem != NewPlayerBaselineV2.InitialGem
            || baseline.initialNormalKey != NewPlayerBaselineV2.InitialNormalKey
            || baseline.initialEpicKey != NewPlayerBaselineV2.InitialEpicKey
            || baseline.initialDungeonKey != NewPlayerBaselineV2.InitialDungeonKey
            || baseline.initialEnergy != NewPlayerBaselineV2.InitialEnergy
            || baseline.defaultMaxEnergy != NewPlayerBaselineV2.DefaultMaxEnergy
            || baseline.energyRecoverySeconds != NewPlayerBaselineV2.EnergyRecoverySeconds
            || !string.Equals(
                baseline.defaultSelectedHeroId,
                NewPlayerBaselineV2.DefaultSelectedHeroId,
                StringComparison.Ordinal)
            || baseline.defaultHeroLevel != NewPlayerBaselineV2.DefaultHeroLevel
            || baseline.minimumSkillLevel != NewPlayerBaselineV2.MinimumSkillLevel
            || baseline.stageProgressStartsEmpty != NewPlayerBaselineV2.InitialStageProgressIsEmpty
            || baseline.initialRuneInstanceCount != NewPlayerBaselineV2.InitialRuneInstanceCount
            || baseline.defaultBoxLevel != NewPlayerBaselineV2.InitialBoxLevel
            || !string.Equals(
                baseline.defaultBoxSkinId,
                NewPlayerBaselineV2.DefaultBoxSkinId,
                StringComparison.Ordinal))
        {
            errors.Add("NewPlayerBaselineV2 must exactly match the runtime contract.");
        }

        bool hasDefaultHero = false;
        for (int index = 0; index < document.heroes.Count; index++)
        {
            if (string.Equals(
                    document.heroes[index].heroId,
                    baseline.defaultSelectedHeroId,
                    StringComparison.Ordinal))
            {
                hasDefaultHero = true;
                break;
            }
        }

        if (!hasDefaultHero)
        {
            errors.Add($"NewPlayerBaselineV2 references missing hero '{baseline.defaultSelectedHeroId}'.");
        }

        if (baseline.defaultHeroLevel > document.heroProgression.maxLevel)
        {
            errors.Add("NewPlayerBaselineV2 defaultHeroLevel exceeds hero progression maxLevel.");
        }

        for (int index = 0; index < document.skills.Count; index++)
        {
            SkillContentExport skill = document.skills[index];
            if (skill.maxLevel < baseline.minimumSkillLevel)
            {
                errors.Add($"NewPlayerBaselineV2 minimumSkillLevel exceeds skill {skill.skillId} maxLevel.");
            }
        }

        BoxSkinContentExport defaultBoxSkin = null;
        for (int index = 0; index < document.boxSkins.Count; index++)
        {
            BoxSkinContentExport skin = document.boxSkins[index];
            if (skin.isDefaultSkin)
            {
                if (defaultBoxSkin != null)
                {
                    errors.Add("Box content must contain exactly one default skin.");
                    break;
                }

                defaultBoxSkin = skin;
            }
        }

        if (defaultBoxSkin == null)
        {
            errors.Add("Box content has no default skin.");
        }
        else if (!string.Equals(defaultBoxSkin.skinId, baseline.defaultBoxSkinId, StringComparison.Ordinal))
        {
            errors.Add("NewPlayerBaselineV2 defaultBoxSkinId must reference the default Box skin.");
        }

        if (baseline.defaultBoxLevel < document.boxProgression.minLevel
            || baseline.defaultBoxLevel > document.boxProgression.maxLevel)
        {
            errors.Add("NewPlayerBaselineV2 defaultBoxLevel is outside Box progression bounds.");
        }
    }

    static void ValidateRewardReferences(BackendContentExportDocument document, List<string> errors)
    {
        HashSet<string> rewardItemIds = new(StringComparer.Ordinal);
        for (int index = 0; index < document.rewardItems.Count; index++)
        {
            string itemId = document.rewardItems[index].itemId;
            if (!string.IsNullOrWhiteSpace(itemId))
            {
                rewardItemIds.Add(itemId);
            }
        }

        for (int boxIndex = 0; boxIndex < document.shopBoxes.Count; boxIndex++)
        {
            ShopBoxContentExport box = document.shopBoxes[boxIndex];
            for (int entryIndex = 0; entryIndex < box.dropEntries.Count; entryIndex++)
            {
                string itemId = box.dropEntries[entryIndex].itemId;
                if (!rewardItemIds.Contains(itemId))
                {
                    errors.Add($"Shop box '{box.boxId}' references missing reward item '{itemId}'.");
                }
            }
        }

        for (int boxIndex = 0; boxIndex < document.stageRewardBoxes.Count; boxIndex++)
        {
            StageRewardBoxContentExport box = document.stageRewardBoxes[boxIndex];
            ValidateRewardStackReferences(box.rewards, rewardItemIds, $"stage reward {box.stageNumber}-{box.stageLevel}-{box.boxIndex}", errors);
        }

        for (int stageIndex = 0; stageIndex < document.stages.Count; stageIndex++)
        {
            StageContentExport stage = document.stages[stageIndex];
            string source = $"stage result {stage.stageNumber}-{stage.stageLevel}";
            ValidateRewardStackReferences(stage.perfectClearRewards, rewardItemIds, $"{source} perfect clear", errors);
            ValidateRewardStackReferences(stage.clearRewards, rewardItemIds, $"{source} clear", errors);
            ValidateRewardStackReferences(stage.giveUpRewards, rewardItemIds, $"{source} give up", errors);
        }

        for (int dealIndex = 0; dealIndex < document.dailyDeals.Count; dealIndex++)
        {
            DailyDealContentExport deal = document.dailyDeals[dealIndex];
            if (deal.reward == null || !rewardItemIds.Contains(deal.reward.itemId))
            {
                errors.Add($"Daily deal '{deal.itemId}' references missing reward item '{deal.reward?.itemId}'.");
            }
        }
    }

    static void ValidateRewardStackReferences(
        List<RewardStackContentExport> rewards,
        HashSet<string> rewardItemIds,
        string source,
        List<string> errors)
    {
        for (int index = 0; index < rewards.Count; index++)
        {
            string itemId = rewards[index].itemId;
            if (!rewardItemIds.Contains(itemId))
            {
                errors.Add($"{source} references missing reward item '{itemId}'.");
            }
        }
    }

    static void ValidateUniqueIds<T>(List<T> values, Func<T, string> getId, string label, List<string> errors)
    {
        HashSet<string> ids = new(StringComparer.Ordinal);
        for (int index = 0; index < values.Count; index++)
        {
            string id = getId(values[index]);
            if (string.IsNullOrWhiteSpace(id))
            {
                errors.Add($"An exported {label} is empty.");
                continue;
            }

            if (!ids.Add(id))
            {
                errors.Add($"Duplicate {label}: '{id}'.");
            }
        }
    }

    static void ValidateUniqueStageIds(List<StageContentExport> stages, List<string> errors)
    {
        HashSet<string> ids = new(StringComparer.Ordinal);
        for (int index = 0; index < stages.Count; index++)
        {
            StageContentExport stage = stages[index];
            string id = $"{stage.stageNumber}-{stage.stageLevel}";
            if (!ids.Add(id))
            {
                errors.Add($"Duplicate stage identity: '{id}'.");
            }
        }
    }

    static void ValidateUniqueStageRewardBoxIds(List<StageRewardBoxContentExport> boxes, List<string> errors)
    {
        HashSet<string> ids = new(StringComparer.Ordinal);
        for (int index = 0; index < boxes.Count; index++)
        {
            StageRewardBoxContentExport box = boxes[index];
            string id = $"{box.stageNumber}-{box.stageLevel}-{box.boxIndex}";
            if (!ids.Add(id))
            {
                errors.Add($"Duplicate stage reward box identity: '{id}'.");
            }
        }
    }

    static int CompareStageRewardBoxes(StageRewardBoxContentExport left, StageRewardBoxContentExport right)
    {
        int stageComparison = left.stageNumber.CompareTo(right.stageNumber);
        if (stageComparison != 0)
        {
            return stageComparison;
        }

        int levelComparison = left.stageLevel.CompareTo(right.stageLevel);
        return levelComparison != 0 ? levelComparison : left.boxIndex.CompareTo(right.boxIndex);
    }

    static string CalculateSha256(string value)
    {
        using SHA256 sha256 = SHA256.Create();
        byte[] bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty));
        StringBuilder builder = new(bytes.Length * 2);
        for (int index = 0; index < bytes.Length; index++)
        {
            builder.Append(bytes[index].ToString("x2"));
        }

        return builder.ToString();
    }
}

[Serializable]
public sealed class BackendContentExportDocument
{
    public int schemaVersion;
    public string releaseId;
    public string contentVersion;
    public string heroContentVersion;
    public string skillContentVersion;
    public string stageContentVersion;
    public string boxContentVersion;
    public NewPlayerBaselineExport newPlayerBaseline;
    public HeroProgressionExport heroProgression;
    public BoxProgressionContentExport boxProgression;
    public List<BoxSkinContentExport> boxSkins = new();
    public List<HeroContentExport> heroes = new();
    public List<RuneContentExport> runes = new();
    public List<SkillContentExport> skills = new();
    public List<RewardItemContentExport> rewardItems = new();
    public List<ShopBoxContentExport> shopBoxes = new();
    public List<StageRewardBoxContentExport> stageRewardBoxes = new();
    public List<StageContentExport> stages = new();
    public List<DailyDealContentExport> dailyDeals = new();
}

[Serializable]
public sealed class HeroContentVersionExport
{
    public HeroProgressionExport heroProgression;
    public List<HeroContentExport> heroes = new();
}

[Serializable]
public sealed class SkillContentVersionExport
{
    public List<SkillContentExport> skills = new();
}

[Serializable]
public sealed class StageContentVersionExport
{
    public List<RewardItemContentExport> rewardItems = new();
    public List<StageRewardBoxContentExport> stageRewardBoxes = new();
    public List<StageContentExport> stages = new();
}

[Serializable]
public sealed class BoxContentVersionExport
{
    public BoxProgressionContentExport boxProgression;
    public List<BoxSkinContentExport> boxSkins = new();
}

[Serializable]
public sealed class HeroContentExport
{
    public string heroId;
    public string rank;
    public int purchaseGemPrice;
    public int baseAttackPower;
    public float attackSpeed;
    public float criticalChance;
    public float criticalDamage;
}

[Serializable]
public sealed class RuneContentExport
{
    public string runeId;
    public string grade;
    public int sellGold;
    public List<RuneEffectContentExport> effects = new();
}

[Serializable]
public sealed class RuneEffectContentExport
{
    public string effectType;
    public float value;
    public int skillId;
}

[Serializable]
public sealed class SkillContentExport
{
    public int skillId;
    public int maxLevel;
    public bool ownedOnFirstLaunch;
    public int requiredPlayerLevel;
    public bool released;
    public List<SkillUpgradeContentExport> upgrades = new();
}

[Serializable]
public sealed class SkillUpgradeContentExport
{
    public int currentLevel;
    public int requiredExp;
    public int goldCost;
}

[Serializable]
public sealed class RewardItemContentExport
{
    public string itemId;
    public string itemType;
    public int skillId;
    public string runeId;
    public string heroId;
}

[Serializable]
public sealed class RewardStackContentExport
{
    public string itemId;
    public int count;
}

[Serializable]
public sealed class WeightedRewardContentExport
{
    public string itemId;
    public int minCount;
    public int maxCount;
    public int weight;
}

[Serializable]
public sealed class ShopBoxContentExport
{
    public string boxId;
    public string grade;
    public int gemPrice;
    public int drawCount;
    public bool mergeDuplicateItems;
    public List<WeightedRewardContentExport> dropEntries = new();
}

[Serializable]
public sealed class StageRewardBoxContentExport
{
    public int stageNumber;
    public int stageLevel;
    public int boxIndex;
    public List<RewardStackContentExport> rewards = new();
}

[Serializable]
public sealed class StageContentExport
{
    public int stageNumber;
    public int stageLevel;
    public string playMode;
    public bool recordStageClearProgress;
    public int targetWaveCount;
    public float waveDurationSeconds;
    public int minimumCompletionSeconds;
    public List<StageUnlockRequirementContentExport> unlockRequirements = new();
    public List<RewardStackContentExport> perfectClearRewards = new();
    public List<RewardStackContentExport> clearRewards = new();
    public List<RewardStackContentExport> giveUpRewards = new();
}

[Serializable]
public sealed class StageUnlockRequirementContentExport
{
    public int stageNumber;
    public int stageLevel;
}

[Serializable]
public sealed class DailyDealContentExport
{
    public string itemId;
    public string pool;
    public string paymentType;
    public int price;
    public int weight;
    public bool enabled;
    public RewardStackContentExport reward;
}

[Serializable]
public sealed class BoxProgressionContentExport
{
    public int minLevel;
    public int maxLevel;
    public int baseMaxHealth;
    public int maxHealthIncreasePerLevel;
    public int maxLevelMaxHealth;
    public int baseUpgradeGoldCost;
    public int upgradeGoldCostIncreasePerLevel;
    public List<BoxLevelContentExport> levels = new();
}

[Serializable]
public sealed class BoxLevelContentExport
{
    public int level;
    public int maxHealth;
    public int upgradeGoldCost;
}

[Serializable]
public sealed class BoxSkinContentExport
{
    public string skinId;
    public string unlockConditionType;
    public int requiredStageNumber;
    public int requiredStageLevel;
    public int requiredBoxLevel;
    public bool isDefaultSkin;
    public int displayOrder;
}
