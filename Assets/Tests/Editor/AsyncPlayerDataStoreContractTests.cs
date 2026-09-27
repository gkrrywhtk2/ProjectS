#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class AsyncPlayerDataStoreContractTests
{
    const string TempDirectoryPrefix = "ProjectS-AsyncStoreContract-";
    string temporaryDirectoryPath;
    readonly List<UnityEngine.Object> createdObjects = new();

    [SetUp]
    public void SetUp()
    {
        temporaryDirectoryPath = Path.Combine(
            Path.GetTempPath(),
            $"{TempDirectoryPrefix}{Guid.NewGuid():N}");
    }

    [TearDown]
    public void TearDown()
    {
        if (!string.IsNullOrWhiteSpace(temporaryDirectoryPath)
            && Path.GetFileName(temporaryDirectoryPath).StartsWith(TempDirectoryPrefix, StringComparison.Ordinal)
            && Directory.Exists(temporaryDirectoryPath))
        {
            Directory.Delete(temporaryDirectoryPath, true);
        }

        for (int index = createdObjects.Count - 1; index >= 0; index--)
        {
            if (createdObjects[index] != null)
            {
                UnityEngine.Object.DestroyImmediate(createdObjects[index]);
            }
        }

        createdObjects.Clear();
    }

    [Test]
    public async Task LocalAndMockCurrencyStores_UseTheSameImmediateAsyncRoundTripContract()
    {
        ICurrencyDataStore[] stores =
        {
            new LocalCurrencyDataStore(temporaryDirectoryPath),
            new InMemoryCurrencyDataStore()
        };

        foreach (ICurrencyDataStore store in stores)
        {
            CurrencyData expected = new()
            {
                gold = 123,
                gem = 45,
                normalKey = 6,
                epicKey = 7,
                dungeonKey = 8,
                nowEnerge = 9,
                energeRecoveryTimeRemained = 10.5f,
                lastUpdatedUnixTime = 123456789
            };

            Task saveTask = store.SaveAsync(expected);
            Assert.That(saveTask.IsCompleted, Is.True);
            await saveTask;

            Task<CurrencyData> loadTask = store.LoadAsync();
            Assert.That(loadTask.IsCompleted, Is.True);
            CurrencyData actual = await loadTask;

            Assert.That(actual.gold, Is.EqualTo(expected.gold));
            Assert.That(actual.gem, Is.EqualTo(expected.gem));
            Assert.That(actual.normalKey, Is.EqualTo(expected.normalKey));
            Assert.That(actual.epicKey, Is.EqualTo(expected.epicKey));
            Assert.That(actual.dungeonKey, Is.EqualTo(expected.dungeonKey));
            Assert.That(actual.nowEnerge, Is.EqualTo(expected.nowEnerge));
            Assert.That(actual.energeRecoveryTimeRemained, Is.EqualTo(expected.energeRecoveryTimeRemained));
            Assert.That(actual.lastUpdatedUnixTime, Is.EqualTo(expected.lastUpdatedUnixTime));
        }
    }

    [Test]
    public async Task LocalAndMockStageStores_UseTheSameAsyncExistenceAndRoundTripContract()
    {
        IStageProgressDataStore[] stores =
        {
            new LocalStageProgressDataStore(temporaryDirectoryPath),
            new InMemoryStageProgressDataStore()
        };

        foreach (IStageProgressDataStore store in stores)
        {
            Task<bool> beforeSaveExistsTask = store.ExistsAsync();
            Assert.That(beforeSaveExistsTask.IsCompleted, Is.True);
            Assert.That(await beforeSaveExistsTask, Is.False);

            UserStageProgressData expected = new()
            {
                stages = new List<StageLevelProgressData>
                {
                    new()
                    {
                        stageNumber = 11,
                        stageLevel = 2,
                        cleared = true,
                        rewardBoxes = new List<StageRewardBoxProgressData>
                        {
                            new() { boxIndex = 1, unlocked = true, claimed = true }
                        }
                    }
                }
            };

            Task saveTask = store.SaveAsync(expected);
            Assert.That(saveTask.IsCompleted, Is.True);
            await saveTask;

            Assert.That(await store.ExistsAsync(), Is.True);
            UserStageProgressData actual = await store.LoadAsync();
            StageLevelProgressData savedStage = actual.stages.Find(
                stage => stage != null && stage.stageNumber == 11 && stage.stageLevel == 2);

            Assert.That(savedStage, Is.Not.Null);
            Assert.That(savedStage.cleared, Is.True);
            Assert.That(savedStage.rewardBoxes.Find(box => box.boxIndex == 1).claimed, Is.True);
        }
    }

    [Test]
    public async Task LocalAndMockRemainingPlayerStores_UseTheSameImmediateAsyncRoundTripContract()
    {
        await AssertRoundTripAsync(
            new LocalHeroProgressDataStore(temporaryDirectoryPath),
            new InMemoryHeroProgressDataStore(),
            () => new UserHeroCollectionData
            {
                selectedHeroId = "hero-a",
                heroes = new List<HeroProgressData>
                {
                    new() { heroId = "hero-a", isOwned = true, level = 3, exp = 20 }
                }
            },
            actual =>
            {
                Assert.That(actual.selectedHeroId, Is.EqualTo("hero-a"));
                Assert.That(actual.heroes[0].level, Is.EqualTo(3));
            });

        await AssertRoundTripAsync(
            new LocalRuneEquipDataStore(temporaryDirectoryPath),
            new InMemoryRuneEquipDataStore(),
            () => new RuneEquipCollectionData
            {
                heroes = new List<HeroRuneEquipSaveData>
                {
                    new() { heroId = "hero-a" }
                }
            },
            actual => Assert.That(actual.heroes[0].heroId, Is.EqualTo("hero-a")));

        await AssertRoundTripAsync(
            new LocalRuneInventoryDataStore(temporaryDirectoryPath),
            new InMemoryRuneInventoryDataStore(),
            () =>
            {
                RuneInventoryCollectionData data = new();
                data.ownedRunes[0] = new OwnedRuneSaveData { ownedRuneId = "owned-a", runeId = "rune-a" };
                return data;
            },
            actual =>
            {
                Assert.That(actual.ownedRunes[0].ownedRuneId, Is.EqualTo("owned-a"));
                Assert.That(actual.ownedRunes[0].runeId, Is.EqualTo("rune-a"));
            });

        await AssertRoundTripAsync(
            new LocalSkillProgressDataStore(temporaryDirectoryPath),
            new InMemorySkillProgressDataStore(),
            () => new UserSkillCollectionData
            {
                schemaVersion = 2,
                skills = new List<SkillProgressData>
                {
                    new() { skillId = 7, isOwned = true, level = 4, exp = 30 }
                }
            },
            actual =>
            {
                Assert.That(actual.skills[0].skillId, Is.EqualTo(7));
                Assert.That(actual.skills[0].level, Is.EqualTo(4));
            });

        await AssertRoundTripAsync(
            new LocalBoxProgressDataStore(temporaryDirectoryPath),
            new InMemoryBoxProgressDataStore(),
            () => new BoxProgressData
            {
                level = 3,
                selectedSkinId = "skin-a",
                skins = new List<BoxSkinProgressData>
                {
                    new() { skinId = "skin-a", isUnlocked = true }
                }
            },
            actual =>
            {
                Assert.That(actual.level, Is.EqualTo(3));
                Assert.That(actual.selectedSkinId, Is.EqualTo("skin-a"));
            });

        await AssertRoundTripAsync(
            new LocalUserProfileDataStore(temporaryDirectoryPath),
            new InMemoryUserProfileDataStore(),
            () => new UserProfileData
            {
                uid = "LOCAL-test",
                userName = "Tester",
                level = 2,
                exp = 50,
                unlockedProfileIconIds = new List<string> { "0" }
            },
            actual =>
            {
                Assert.That(actual.uid, Is.EqualTo("LOCAL-test"));
                Assert.That(actual.userName, Is.EqualTo("Tester"));
                Assert.That(actual.level, Is.EqualTo(2));
            });
    }

    [Test]
    public async Task Coordinator_RetriesAFailedDataStoreWriteBeforeReportingSuccess()
    {
        CurrencyManager wallet = CreateComponent<CurrencyManager>();
        FlakyCurrencyDataStore store = new(failureCount: 1);
        wallet.SetDataStore(store);
        await wallet.LoadAsync();
        wallet.SetGold(99);

        PlayerDataCoordinator coordinator = CreateComponent<PlayerDataCoordinator>();
        SetPrivateField(coordinator, "currencyManager", wallet);
        SetPrivateField(coordinator, "maxOperationAttempts", 2);
        SetPrivateField(coordinator, "retryDelaySeconds", 0f);

        PlayerDataOperationResult result = await coordinator.SaveAsync(PlayerDataDomain.Wallet);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.AttemptCount, Is.EqualTo(2));
        Assert.That(store.SaveAttempts, Is.EqualTo(2));
        Assert.That(store.Current.gold, Is.EqualTo(99));
    }

    static async Task AssertRoundTripAsync<TData>(
        IAsyncPlayerDataStore<TData> localStore,
        IAsyncPlayerDataStore<TData> mockStore,
        Func<TData> createExpected,
        Action<TData> assertData)
    {
        IAsyncPlayerDataStore<TData>[] stores = { localStore, mockStore };
        foreach (IAsyncPlayerDataStore<TData> store in stores)
        {
            TData expected = createExpected();
            Task saveTask = store.SaveAsync(expected);
            Assert.That(saveTask.IsCompleted, Is.True);
            await saveTask;

            Task<TData> loadTask = store.LoadAsync();
            Assert.That(loadTask.IsCompleted, Is.True);
            assertData(await loadTask);
        }
    }

    T CreateComponent<T>() where T : Component
    {
        GameObject gameObject = new(typeof(T).Name);
        createdObjects.Add(gameObject);
        return gameObject.AddComponent<T>();
    }

    static void SetPrivateField<T>(object target, string fieldName, T value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing field '{fieldName}' on {target.GetType().Name}");
        field.SetValue(target, value);
    }

    class InMemoryDataStore<TData> : IAsyncPlayerDataStore<TData>
    {
        TData current;

        public Task<TData> LoadAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(current);
        }

        public virtual Task SaveAsync(TData data, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            current = data;
            return Task.CompletedTask;
        }
    }

    sealed class InMemoryCurrencyDataStore : InMemoryDataStore<CurrencyData>, ICurrencyDataStore
    {
    }

    sealed class FlakyCurrencyDataStore : ICurrencyDataStore
    {
        int remainingFailures;

        public FlakyCurrencyDataStore(int failureCount)
        {
            remainingFailures = Mathf.Max(0, failureCount);
        }

        public CurrencyData Current { get; private set; } = new();
        public int SaveAttempts { get; private set; }

        public Task<CurrencyData> LoadAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Current);
        }

        public Task SaveAsync(CurrencyData data, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SaveAttempts++;
            if (remainingFailures > 0)
            {
                remainingFailures--;
                return Task.FromException(new IOException("Simulated transient write failure."));
            }

            Current = data;
            return Task.CompletedTask;
        }
    }

    sealed class InMemoryHeroProgressDataStore : InMemoryDataStore<UserHeroCollectionData>, IHeroProgressDataStore
    {
    }

    sealed class InMemoryRuneEquipDataStore : InMemoryDataStore<RuneEquipCollectionData>, IRuneEquipDataStore
    {
    }

    sealed class InMemoryRuneInventoryDataStore : InMemoryDataStore<RuneInventoryCollectionData>, IRuneInventoryDataStore
    {
    }

    sealed class InMemorySkillProgressDataStore : InMemoryDataStore<UserSkillCollectionData>, ISkillProgressDataStore
    {
    }

    sealed class InMemoryBoxProgressDataStore : InMemoryDataStore<BoxProgressData>, IBoxProgressDataStore
    {
    }

    sealed class InMemoryUserProfileDataStore : InMemoryDataStore<UserProfileData>, IUserProfileDataStore
    {
    }

    sealed class InMemoryStageProgressDataStore : InMemoryDataStore<UserStageProgressData>, IStageProgressDataStore
    {
        bool exists;

        public bool Exists => exists;

        public Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(exists);
        }

        public override Task SaveAsync(UserStageProgressData data, CancellationToken cancellationToken = default)
        {
            Task saveTask = base.SaveAsync(data, cancellationToken);
            exists = true;
            return saveTask;
        }
    }
}
#endif
