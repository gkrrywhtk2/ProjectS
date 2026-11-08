#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class CombatPowerOwnershipTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    readonly List<Object> created = new();
    object previousState, previousHandshake;
    HeroData[] catalog;
    HeroManager heroes;
    HeroProgressManager progress;
    CPManager cp;

    [SetUp]
    public void SetUp()
    {
        // Use only an isolated, in-memory server projection. Do not load the open
        // scene's account, local files, credentials or real progression services.
        previousState = typeof(BackendSession).GetField("state", Static).GetValue(null);
        previousHandshake = typeof(BackendSession).GetField("handshakeResult", Static).GetValue(null);
        var state = new RemotePlayerState { playerId = "combat-power-test", storageMode = RemotePlayerState.ServerOnlyStorageMode };
        var handshake = new RemoteGuestBootstrapResult(new RemotePlayerBootstrapResponse { state = state },
            new RemoteEconomySnapshotResponse { profileState = state },
            new RemoteBootstrapServerStateValidation(default, true, true));
        typeof(BackendSession).GetField("state", Static).SetValue(null, BackendSessionState.Ready);
        typeof(BackendSession).GetField("handshakeResult", Static).SetValue(null, handshake);

        catalog = new[] { "Shuri", "Enerzen", "Firero", "Cozic", "Dunk", "Hook", "Opti", "Soni" }
            .Select(name => AssetDatabase.LoadAssetAtPath<HeroData>("Assets/Scripts/Hero/SO/HeroData_" + name + ".asset")).ToArray();
        Assert.That(catalog.All(hero => hero != null), Is.True);
        heroes = Component<HeroManager>(); Set(heroes, "heroDataSO", catalog); Set(heroes, "selectedHeroIndex", 0);
        progress = Component<HeroProgressManager>();
        Own("hero_shuri", "hero_enerzen");

        var rune = Track(ScriptableObject.CreateInstance<RuneData>()); Set(rune, "grade", RuneGrade.Grade1);
        var runes = Component<RuneManager>();
        var equipped = new HeroRuneEquipData { heroId = "hero_shuri" };
        for (int slot = 0; slot < 3; slot++)
            equipped.equippedRunes[slot] = new OwnedRuneData { ownedRuneId = "test-rune-" + slot, runeData = rune };
        Set(runes, "heroRuneEquipData", new List<HeroRuneEquipData> { equipped }); Set(runes, "isLoaded", true);

        var skills = Component<SkillManager>();
        var definitions = new List<SkillDefinitionSO>();
        var slots = new List<SkillManager.RuntimeSkillSlot>();
        int[] ownedSkills = { 0, 1, 3, 4, 5, 6, 7, 9 };
        foreach (int id in ownedSkills)
        {
            var definition = Track(ScriptableObject.CreateInstance<SkillDefinitionSO>()); Set(definition, "skillId", id);
            var slot = new SkillManager.RuntimeSkillSlot(); Set(slot, "skillDefinition", definition);
            definitions.Add(definition); slots.Add(slot);
        }
        Set(skills, "runtimeSkillSlots", slots);
        var skillProgress = Component<SkillProgressManager>();
        skillProgress.ApplyAuthoritativeSkillSnapshot(new RemoteSkillState
        {
            skills = ownedSkills.Select(id => new RemoteSkillProgress { skillId = id, isOwned = true, level = 1 }).ToArray()
        }, definitions);
        var box = Component<BoxProgressManager>(); Set(box, "cachedData", new BoxProgressData { level = 1 });
        var global = Component<GlobalStat>();
        cp = Component<CPManager>();
        Set(cp, "heroManager", heroes); Set(cp, "heroProgressManager", progress); Set(cp, "runeManager", runes);
        Set(cp, "skillManager", skills); Set(cp, "skillProgressManager", skillProgress);
        Set(cp, "boxProgressManager", box); Set(cp, "globalStat", global);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
        typeof(BackendSession).GetField("state", Static).SetValue(null, previousState);
        typeof(BackendSession).GetField("handshakeResult", Static).SetValue(null, previousHandshake);
    }

    [Test]
    public void ReportedValuesReproduceAndTheUnownedFireroDoesNotSetTheMaximum()
    {
        Assert.That(cp.GetCombatPowerValue(catalog[0]), Is.EqualTo(1255), "Selected Shuri: base 1025 + runes 150 + skills 80.");
        Assert.That(cp.GetCombatPowerValue(catalog[1]), Is.EqualTo(1536), "Owned Enerzen: base 1456 + skills 80.");
        Assert.That(cp.GetCombatPowerValue(catalog[2]), Is.EqualTo(1812), "Locked Firero remains available for previews.");
        Assert.That(cp.GetSelectedHeroCombatPower().TotalPower, Is.EqualTo(1255));
        Assert.That(cp.GetHighestCombatPowerValue(), Is.EqualTo(1536), "Highest means the strongest owned hero, including one not selected.");
    }

    [Test]
    public void OnlyOwningShuriMakesTheMaximumEqualTheSelected1255()
    {
        Own("hero_shuri");
        Assert.That(cp.GetHighestCombatPowerValue(), Is.EqualTo(1255));
        Assert.That(cp.GetCombatPowerValue(catalog[2]), Is.EqualTo(1812));
    }

    [Test]
    public void OwnershipChangesAndAccountReplacementUseCurrentOwnershipWithoutCachingTheOldMaximum()
    {
        Assert.That(cp.GetHighestCombatPowerValue(), Is.EqualTo(1536));
        Own("hero_shuri", "hero_enerzen", "hero_firero");
        Assert.That(cp.GetHighestCombatPowerValue(), Is.EqualTo(1812));
        Own("hero_shuri");
        Assert.That(cp.GetHighestCombatPowerValue(), Is.EqualTo(1255));
        Own();
        Assert.That(cp.GetHighestCombatPowerValue(), Is.Zero);
    }

    [Test]
    public void MissingOwnershipEntriesDoNotGrantCatalogHeroes()
    {
        progress.ApplyAuthoritativeHeroSnapshot(new RemoteHeroState
        {
            selectedHeroId = "hero_shuri", heroes = new[] { new RemoteHeroProgress { heroId = "hero_shuri", isOwned = true, level = 1 } }
        }, catalog);
        Assert.That(cp.GetHighestCombatPowerValue(), Is.EqualTo(1255));
        Assert.That(progress.EnsureLoaded(catalog).heroes.Count, Is.EqualTo(1), "Calculation must not manufacture server ownership rows.");
    }

    [Test]
    public void EmptyCatalogAndNullEntriesAreSafe()
    {
        Set(heroes, "heroDataSO", new HeroData[] { null });
        Assert.That(cp.GetHighestCombatPowerValue(), Is.Zero);
        Set(heroes, "heroDataSO", null);
        Assert.That(cp.GetHighestCombatPowerValue(), Is.Zero);
    }

    [Test]
    public void ProfileAndLobbyDisplayTheOwnedMaximumWhileStageDisplaysTheSelectedHero()
    {
        var profile = Component<UserProfileUI>(); Set(profile, "cpManager", cp);
        profile.bestCombatPower = Component<TextMeshProUGUI>();
        typeof(UserProfileUI).GetMethod("RefreshBestCombatPower", Hidden).Invoke(profile, null);
        var lobby = Component<UserProfile_Lobby>(); Set(lobby, "cpManager", cp);
        lobby.CombatPower = Component<TextMeshProUGUI>();
        typeof(UserProfile_Lobby).GetMethod("RefreshCombatPower", Hidden).Invoke(lobby, null);
        var stage = Component<HeroStatusFrameRoot>(); Set(stage, "cpManager", cp);
        stage.CP_Text = Component<TextMeshProUGUI>();
        typeof(HeroStatusFrameRoot).GetMethod("RefreshCombatPower", Hidden, null, new[] { typeof(HeroData) }, null)
            .Invoke(stage, new object[] { catalog[0] });
        Assert.That(profile.bestCombatPower.text, Is.EqualTo("1536"));
        Assert.That(lobby.CombatPower.text, Is.EqualTo("1536"));
        Assert.That(stage.CP_Text.text, Is.EqualTo("1255"));
    }

    [Test]
    public void CalculatingTheMaximumDoesNotChangeSelectionOrHeroProgress()
    {
        string before = JsonUtility.ToJson(progress.EnsureLoaded(catalog));
        cp.GetHighestCombatPowerValue(); cp.GetHighestCombatPowerValue();
        Assert.That(JsonUtility.ToJson(progress.EnsureLoaded(catalog)), Is.EqualTo(before));
        Assert.That(heroes.SelectedHeroIndex, Is.Zero);
    }

    void Own(params string[] ids)
    {
        progress.ApplyAuthoritativeHeroSnapshot(new RemoteHeroState
        {
            selectedHeroId = "hero_shuri",
            heroes = catalog.Select(hero => new RemoteHeroProgress { heroId = hero.HeroId, isOwned = ids.Contains(hero.HeroId), level = 1 }).ToArray()
        }, catalog);
    }
    T Component<T>() where T : Component
    {
        var root = Track(new GameObject(typeof(T).Name, typeof(RectTransform))); root.SetActive(false);
        return root.AddComponent<T>();
    }
    T Track<T>(T value) where T : Object { created.Add(value); return value; }
    static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Hidden).SetValue(owner, value);
}
#endif
