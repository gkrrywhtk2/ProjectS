#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class PlayerDataFixtureContractTests
{
    const string FixtureDirectory = "Docs/BackendFixtures/PlayerData/v1";

    [Test]
    public void SampleFiles_DeserializeIntoTheirCurrentDataContracts()
    {
        Assert.That(ReadSample<CurrencyData>("currency.json").schemaVersion, Is.EqualTo(1));
        Assert.That(ReadSample<UserHeroCollectionData>("hero_progress.json").heroes, Is.Not.Empty);
        Assert.That(ReadSample<RuneEquipCollectionData>("hero_runes.json").heroes, Is.Not.Empty);
        Assert.That(ReadSample<RuneInventoryCollectionData>("rune_inventory.json").ownedRunes.Length, Is.EqualTo(RuneManager.MaxOwnedRuneInventoryCount));
        Assert.That(ReadSample<UserSkillCollectionData>("skill_progress.json").skills, Is.Not.Empty);
        Assert.That(ReadSample<UserStageProgressData>("stage_progress.json").stages, Is.Not.Empty);
        Assert.That(ReadSample<BoxProgressData>("box_progress.json").level, Is.GreaterThanOrEqualTo(BoxProgressManager.MinLevel));
        Assert.That(ReadSample<UserProfileData>("user_profile.json").schemaVersion, Is.EqualTo(3));
    }

    [Test]
    public void SampleFiles_MatchTheCommittedFixtureManifest()
    {
        FixtureManifest manifest = JsonUtility.FromJson<FixtureManifest>(
            File.ReadAllText(Path.Combine(ProjectRoot, FixtureDirectory, "manifest.json")));

        Assert.That(manifest, Is.Not.Null);
        Assert.That(manifest.files, Has.Count.EqualTo(8));

        foreach (FixtureFileHash entry in manifest.files)
        {
            string path = Path.Combine(ProjectRoot, FixtureDirectory, "samples", entry.name);
            Assert.That(File.Exists(path), Is.True, $"Missing fixture: {path}");
            Assert.That(CalculateSha256(File.ReadAllBytes(path)), Is.EqualTo(entry.sampleSha256), entry.name);
        }
    }

    [Test]
    public void DefaultFiles_PreserveInitialStateRules()
    {
        CurrencyData currency = ReadDefault<CurrencyData>("currency.json");
        Assert.That(currency.gold, Is.Zero);
        Assert.That(currency.gem, Is.Zero);

        UserHeroCollectionData heroes = ReadDefault<UserHeroCollectionData>("hero_progress.json");
        Assert.That(heroes.selectedHeroId, Is.Empty);
        Assert.That(heroes.heroes, Is.Empty);

        RuneInventoryCollectionData runeInventory = ReadDefault<RuneInventoryCollectionData>("rune_inventory.json");
        Assert.That(runeInventory.ownedRunes, Is.Not.Null);
        Assert.That(runeInventory.ownedRunes.Length, Is.EqualTo(RuneManager.MaxOwnedRuneInventoryCount));

        BoxProgressData box = ReadDefault<BoxProgressData>("box_progress.json");
        Assert.That(box.level, Is.EqualTo(BoxProgressManager.MinLevel));

        UserProfileData profile = ReadDefault<UserProfileData>("user_profile.json");
        Assert.That(profile.userName, Is.EqualTo("Player"));
        Assert.That(profile.level, Is.EqualTo(1));
    }

    [Test]
    public void HeroUpgrade_WhenRequirementsAreMet_ConsumesExpAndIncreasesLevel()
    {
        InMemoryHeroProgressDataStore store = new(new UserHeroCollectionData
        {
            heroes = new List<HeroProgressData>
            {
                new HeroProgressData { heroId = "hero-a", isOwned = true, level = 1, exp = 100 }
            }
        });
        HeroProgressService service = new(store);

        bool didUpgrade = service.TryUpgrade(null, "hero-a", 100, 10);
        HeroProgressData progress = store.Current.heroes[0];

        Assert.That(didUpgrade, Is.True);
        Assert.That(progress.level, Is.EqualTo(2));
        Assert.That(progress.exp, Is.Zero);
        Assert.That(service.HasUnsavedChanges, Is.True);
    }

    [Test]
    public void HeroUpgrade_WhenExpIsInsufficient_DoesNotMutateProgress()
    {
        InMemoryHeroProgressDataStore store = new(new UserHeroCollectionData
        {
            heroes = new List<HeroProgressData>
            {
                new HeroProgressData { heroId = "hero-a", isOwned = true, level = 1, exp = 99 }
            }
        });
        HeroProgressService service = new(store);

        bool didUpgrade = service.TryUpgrade(null, "hero-a", 100, 10);
        HeroProgressData progress = store.Current.heroes[0];

        Assert.That(didUpgrade, Is.False);
        Assert.That(progress.level, Is.EqualTo(1));
        Assert.That(progress.exp, Is.EqualTo(99));
    }

    [Test]
    public void HeroEquip_RequiresOwnership_AndUnequipRequiresCurrentSelection()
    {
        InMemoryHeroProgressDataStore store = new(new UserHeroCollectionData
        {
            heroes = new List<HeroProgressData>
            {
                new HeroProgressData { heroId = "owned", isOwned = true },
                new HeroProgressData { heroId = "locked", isOwned = false }
            }
        });
        HeroProgressService service = new(store);

        Assert.That(service.TryEquip(null, "locked"), Is.False);
        Assert.That(service.TryEquip(null, "owned"), Is.True);
        Assert.That(store.Current.selectedHeroId, Is.EqualTo("owned"));
        Assert.That(service.TryUnequip(null, "locked"), Is.False);
        Assert.That(service.TryUnequip(null, "owned"), Is.True);
        Assert.That(store.Current.selectedHeroId, Is.Empty);
    }

    static T ReadSample<T>(string filename)
    {
        return Read<T>("samples", filename);
    }

    static T ReadDefault<T>(string filename)
    {
        return Read<T>("defaults", filename);
    }

    static T Read<T>(string fixtureType, string filename)
    {
        string path = Path.Combine(ProjectRoot, FixtureDirectory, fixtureType, filename);
        Assert.That(File.Exists(path), Is.True, $"Missing fixture: {path}");
        T value = JsonUtility.FromJson<T>(File.ReadAllText(path));
        Assert.That(value, Is.Not.Null, $"Fixture did not deserialize: {path}");
        return value;
    }

    static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    static string CalculateSha256(byte[] bytes)
    {
        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(bytes);
        StringBuilder builder = new(hash.Length * 2);
        for (int index = 0; index < hash.Length; index++)
        {
            builder.Append(hash[index].ToString("x2"));
        }

        return builder.ToString();
    }

    [System.Serializable]
    sealed class FixtureManifest
    {
        public List<FixtureFileHash> files = new();
    }

    [System.Serializable]
    sealed class FixtureFileHash
    {
        public string name;
        public string sampleSha256;
    }

    sealed class InMemoryHeroProgressDataStore : IHeroProgressDataStore
    {
        public InMemoryHeroProgressDataStore(UserHeroCollectionData initial)
        {
            Current = initial;
        }

        public UserHeroCollectionData Current { get; private set; }

        public Task<UserHeroCollectionData> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Current);
        }

        public Task SaveAsync(UserHeroCollectionData data, CancellationToken cancellationToken = default)
        {
            Current = data;
            return Task.CompletedTask;
        }
    }
}
#endif
