#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class NewPlayerBaselineV1Tests
{
    [Test]
    public void FreshHeroCollection_OwnsAndSelectsSuri()
    {
        UserHeroCollectionData data = new()
        {
            heroes = new List<HeroProgressData>
            {
                new() { heroId = "hero_shuri", isOwned = false, level = 0, exp = -10 },
                new() { heroId = "hero_enerzen", isOwned = false, level = 1, exp = 0 }
            }
        };

        bool changed = NewPlayerBaselineV1.ApplyFreshHeroCollection(data);

        Assert.That(changed, Is.True);
        Assert.That(data.selectedHeroId, Is.EqualTo(NewPlayerBaselineV1.DefaultSelectedHeroId));
        Assert.That(data.heroes[0].isOwned, Is.True);
        Assert.That(data.heroes[0].level, Is.EqualTo(NewPlayerBaselineV1.DefaultHeroLevel));
        Assert.That(data.heroes[0].exp, Is.Zero);
        Assert.That(data.heroes[1].isOwned, Is.False);
    }

    [Test]
    public void MissingDefaultHero_DoesNotSilentlyCreateAnInvalidSelection()
    {
        UserHeroCollectionData data = new()
        {
            heroes = new List<HeroProgressData>
            {
                new() { heroId = "hero_enerzen", isOwned = false, level = 1 }
            }
        };

        bool changed = NewPlayerBaselineV1.ApplyFreshHeroCollection(data);

        Assert.That(changed, Is.False);
        Assert.That(data.selectedHeroId, Is.Null.Or.Empty);
    }

    [Test]
    public void HeroProgressService_FreshCollection_AppliesTheBaselineAfterCatalogInitialization()
    {
        HeroData shuri = CreateHero("hero_shuri");
        HeroData funky = CreateHero("hero_enerzen");
        try
        {
            InMemoryHeroProgressDataStore store = new(new UserHeroCollectionData());
            HeroProgressService service = new(store);

            UserHeroCollectionData data = service.Load(new[] { funky, shuri });

            Assert.That(data.selectedHeroId, Is.EqualTo(NewPlayerBaselineV1.DefaultSelectedHeroId));
            Assert.That(data.heroes, Has.Count.EqualTo(2));
            Assert.That(data.heroes.Find(hero => hero.heroId == "hero_shuri").isOwned, Is.True);
            Assert.That(data.heroes.Find(hero => hero.heroId == "hero_enerzen").isOwned, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(shuri);
            Object.DestroyImmediate(funky);
        }
    }

    [Test]
    public void SkillProgress_NeverAcceptsALevelBelowOne()
    {
        InMemorySkillProgressDataStore store = new(new UserSkillCollectionData
        {
            skills = new List<SkillProgressData>
            {
                new() { skillId = 0, isOwned = true, level = NewPlayerBaselineV1.MinimumSkillLevel }
            }
        });
        SkillProgressService service = new(store);

        bool changed = service.TrySetProgress(null, 0, true, 0, 0);

        Assert.That(changed, Is.True);
        Assert.That(store.Current.skills[0].level, Is.EqualTo(NewPlayerBaselineV1.MinimumSkillLevel));
    }

    static HeroData CreateHero(string heroId)
    {
        HeroData hero = ScriptableObject.CreateInstance<HeroData>();
        SerializedObject serializedHero = new(hero);
        serializedHero.FindProperty("heroId").stringValue = heroId;
        serializedHero.ApplyModifiedPropertiesWithoutUndo();
        return hero;
    }

    sealed class InMemoryHeroProgressDataStore : IHeroProgressDataStore
    {
        public InMemoryHeroProgressDataStore(UserHeroCollectionData current)
        {
            Current = current;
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

    sealed class InMemorySkillProgressDataStore : ISkillProgressDataStore
    {
        public InMemorySkillProgressDataStore(UserSkillCollectionData current)
        {
            Current = current;
        }

        public UserSkillCollectionData Current { get; private set; }

        public Task<UserSkillCollectionData> LoadAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Current);
        }

        public Task SaveAsync(
            UserSkillCollectionData data,
            CancellationToken cancellationToken = default)
        {
            Current = data;
            return Task.CompletedTask;
        }
    }
}
#endif
