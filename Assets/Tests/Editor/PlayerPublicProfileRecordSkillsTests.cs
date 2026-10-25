#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

public sealed class PlayerPublicProfileRecordSkillsTests
{
    const string TargetPlayer = "1e4ec1f8-c74a-4506-bf9c-fb11354e3e70";
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    GameObject root;
    PlayerPublicProfilePopup view;
    ITableProvider previousProvider;
    Locale previousLocale;
    readonly List<UnityEngine.Object> temporaryObjects = new();

    sealed class Tables : ITableProvider
    {
        public AsyncOperationHandle<T> ProvideTableAsync<T>(string tableName, Locale locale) where T : LocalizationTable =>
            Addressables.ResourceManager.CreateCompletedOperation(AssetDatabase.LoadAssetAtPath<T>(
                "Assets/_Locale/Tables/" + tableName + "_" + locale.Identifier.Code + ".asset"), null);
    }

    [SetUp]
    public void SetUp()
    {
        previousProvider = LocalizationSettings.StringDatabase.TableProvider;
        previousLocale = LocalizationSettings.SelectedLocale;
        LocalizationSettings.StringDatabase.TableProvider = new Tables();
        Select("en");
        var prefab = AssetDatabase.LoadAssetAtPath<PlayerPublicProfilePopup>("Assets/Resources/UI/PlayerPublicProfilePopup.prefab");
        Assert.That(prefab, Is.Not.Null);
        view = UnityEngine.Object.Instantiate(prefab);
        root = view.gameObject;
        Assert.That(view.recordSkillGrid, Is.Not.Null, "Upgrade the real public-profile prefab with its record section first.");
        Assert.That(view.recordSkills, Has.Length.EqualTo(5));
        Assert.That(view.skills, Has.Length.GreaterThanOrEqualTo(5));
    }

    [TearDown]
    public void TearDown()
    {
        PlayerPublicProfileClient client = view != null ? Get("client") as PlayerPublicProfileClient : null;
        if (view != null)
            Invoke("OnDisable");
        if (root != null) UnityEngine.Object.DestroyImmediate(root);
        client?.Dispose();
        foreach (UnityEngine.Object value in temporaryObjects)
            if (value != null) UnityEngine.Object.DestroyImmediate(value);
        temporaryObjects.Clear();
        LocalizationSettings.StringDatabase.TableProvider = previousProvider;
        LocalizationSettings.SelectedLocale = previousLocale;
    }

    [Test]
    public void HeroCardUsesTheRecordHeroAndLevelWhileRuneContextNamesTheLatestSavedHero()
    {
        BossRankingEntry entry = Entry(5);
        SetTarget(entry);
        view.Render(Profile());

        HeroData recordedHero = view.heroes.Single(hero => hero.HeroId == entry.recordLoadout.heroId);
        HeroData savedHero = view.heroes.Single(hero => hero.HeroId == "hero_shuri");
        Assert.That(view.heroName.text, Is.EqualTo(recordedHero.HeroName));
        Assert.That(view.heroImage.sprite, Is.SameAs(recordedHero.CardImage));
        Assert.That(view.heroLevel.text, Is.EqualTo("Hero Lv. 37"));
        Assert.That(view.runesTitle.text, Does.Contain(savedHero.HeroName));
        Assert.That(view.recordCaption.text, Is.EqualTo("At this record · " + entry.score.ToString("N0")));
        Assert.That(view.recordStatus.gameObject.activeSelf, Is.False);
        Assert.That(view.runeLoadoutBody.activeSelf, Is.True);
    }

    [Test]
    public void FiveRecordedSkillsRenderOriginalIconsLocalizedNamesAndZeroBasedUpgradeLevels()
    {
        BossRankingEntry entry = Entry(5);
        SetTarget(entry);
        view.Render(Profile());

        Assert.That(view.recordSkillGrid.gameObject.activeSelf, Is.True);
        for (int i = 0; i < 5; i++)
        {
            BossRecordSkill record = entry.recordLoadout.skills[i];
            SkillDefinitionSO definition = view.skills.Single(skill => skill.SkillId == record.skillId);
            PublicProfileRecordSkillView slot = view.recordSkills[i];
            Assert.That(slot.gameObject.activeSelf, Is.True);
            Assert.That(slot.icon.sprite, Is.SameAs(definition.Icon));
            Assert.That(slot.icon.enabled, Is.True);
            Assert.That(slot.icon.preserveAspect, Is.True);
            Assert.That(slot.levelLabel.text, Is.EqualTo("Lv." + record.level));
            Assert.That(slot.nameLabel.text, Is.EqualTo(LocalizedName(definition)));
            Assert.That(slot.nameLabel.richText, Is.False);
        }
        Assert.That(view.recordSkills[0].levelLabel.text, Is.EqualTo("Lv.0"), "Acquisition does not invent a +1 upgrade.");
    }

    [Test]
    public void RebindingAFewerSkillRecordHidesThePreviousRecordsUnusedSlots()
    {
        SetTarget(Entry(5));
        view.Render(Profile());
        SetTarget(Entry(2));
        view.Render(Profile());

        Assert.That(view.recordSkills.Select(slot => slot.gameObject.activeSelf),
            Is.EqualTo(new[] { true, true, false, false, false }));
    }

    [Test]
    public void RecordSlotsReuseTheActualInGameFrameArtworkAndHaveNoInteractiveControls()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Ingame/SkillFrame_s.prefab");
        Transform occupied = source.transform.Find("SkillFrame_s_Occupied");
        Sprite background = occupied.Find("Bg").GetComponent<Image>().sprite;
        Sprite border = occupied.Find("Border").GetComponent<Image>().sprite;
        Assert.That(background, Is.Not.Null);
        Assert.That(border, Is.Not.Null);
        SetTarget(Entry(5));
        view.Render(Profile());

        foreach (PublicProfileRecordSkillView slot in view.recordSkills)
        {
            Assert.That(slot.background.sprite, Is.SameAs(background));
            Assert.That(slot.border.sprite, Is.SameAs(border));
            Assert.That(slot.GetComponentsInChildren<Selectable>(true), Is.Empty);
            Assert.That(slot.GetComponentsInChildren<Graphic>(true).All(graphic => !graphic.raycastTarget), Is.True);
            Assert.That(slot.frame.Find("Bg/Skill_CoolTime"), Is.Null, "A read-only record does not run cooldown visuals.");
        }
    }

    [Test]
    public void RenderingAnotherPlayersRecordDoesNotModifyDefinitionsHeroAssetsOrLocalSkillState()
    {
        var localRoot = new GameObject("Local skills must stay unchanged");
        localRoot.SetActive(false);
        temporaryObjects.Add(localRoot);
        SkillManager localSkills = localRoot.AddComponent<SkillManager>();
        SkillManager.RuntimeSkillSlot localSlot = new();
        typeof(SkillManager.RuntimeSkillSlot).GetField("skillId", PrivateInstance).SetValue(localSlot, 100);
        localSlot.SetState(true, false);
        typeof(SkillManager).GetField("runtimeSkillSlots", PrivateInstance)
            .SetValue(localSkills, new List<SkillManager.RuntimeSkillSlot> { localSlot });
        string localBefore = JsonUtility.ToJson(localSkills);
        string[] skillsBefore = view.skills.Select(JsonUtility.ToJson).ToArray();
        string[] heroesBefore = view.heroes.Select(JsonUtility.ToJson).ToArray();
        string[] runesBefore = view.runes.Select(JsonUtility.ToJson).ToArray();

        SetTarget(Entry(5));
        view.Render(Profile());

        Assert.That(JsonUtility.ToJson(localSkills), Is.EqualTo(localBefore));
        Assert.That(view.skills.Select(JsonUtility.ToJson), Is.EqualTo(skillsBefore));
        Assert.That(view.heroes.Select(JsonUtility.ToJson), Is.EqualTo(heroesBefore));
        Assert.That(view.runes.Select(JsonUtility.ToJson), Is.EqualTo(runesBefore));
    }

    [Test]
    public void OldRecordShowsTheLatestSavedHeroAndExplicitlyUnavailableRecordSkills()
    {
        BossRankingEntry old = Entry(1);
        old.recordLoadout = null;
        SetTarget(old);
        view.Render(Profile());

        Assert.That(view.heroImage.sprite, Is.SameAs(view.heroes.Single(hero => hero.HeroId == "hero_shuri").CardImage));
        Assert.That(view.heroLevel.text, Is.EqualTo("Hero Lv. 10"));
        Assert.That(view.recordCaption.text, Is.EqualTo("Latest saved hero"));
        Assert.That(view.recordStatus.gameObject.activeSelf, Is.True);
        Assert.That(view.recordStatus.text, Is.EqualTo("Skill data for this record is unavailable."));
        Assert.That(view.recordSkillGrid.gameObject.activeSelf, Is.False);
        Assert.That(view.recordSkills.All(slot => !slot.gameObject.activeSelf), Is.True);
    }

    [TestCase("NO_SELECTED_HERO")]
    [TestCase("UNAVAILABLE")]
    public void UnavailableCurrentLoadoutDoesNotHideTheRecordedHeroAndSkills(string status)
    {
        BossRankingEntry entry = Entry(3);
        SetTarget(entry);
        PlayerPublicProfileResponse profile = Profile();
        profile.loadout = new PublicPlayerLoadout { status = status };
        view.Render(profile);

        Assert.That(view.loadoutBody.activeSelf, Is.True);
        Assert.That(view.heroImage.sprite, Is.SameAs(view.heroes.Single(hero => hero.HeroId == entry.recordLoadout.heroId).CardImage));
        Assert.That(view.heroLevel.text, Is.EqualTo("Hero Lv. 37"));
        Assert.That(view.recordSkillGrid.gameObject.activeSelf, Is.True);
        Assert.That(view.recordSkills.Count(slot => slot.gameObject.activeSelf), Is.EqualTo(3));
        Assert.That(view.runeLoadoutBody.activeSelf, Is.False);
    }

    [Test]
    public void UnknownSkillRetainsItsRecordedUpgradeLevelWithoutInventingAnIcon()
    {
        BossRankingEntry entry = Entry(1);
        entry.recordLoadout.skills[0] = new BossRecordSkill { skillId = int.MaxValue, level = 11 };
        SetTarget(entry);
        view.Render(Profile());

        PublicProfileRecordSkillView slot = view.recordSkills[0];
        Assert.That(slot.gameObject.activeSelf, Is.True);
        Assert.That(slot.nameLabel.text, Is.EqualTo("Unknown skill"));
        Assert.That(slot.levelLabel.text, Is.EqualTo("Lv.11"));
        Assert.That(slot.icon.sprite, Is.Null);
        Assert.That(slot.icon.enabled, Is.False);
        Assert.That(view.recordStatus.gameObject.activeSelf, Is.False);
    }

    [Test]
    public async Task OpeningANewRecordForTheSamePlayerRebindsAndCopiesTheRecordBeforeReadingTheCurrentProfile()
    {
        var reader = new Reader { response = Profile() };
        var client = new PlayerPublicProfileClient(reader, () => "test-viewer", () => 0);
        (Get("client") as PlayerPublicProfileClient)?.Dispose();
        Set("client", client);
        // Warm the fake reader's cache so Show never touches a real backend.
        await client.LoadAsync(TargetPlayer);
        BossRankingEntry first = Entry(1);
        first.recordId = "record-first";
        view.Show(first);
        first.recordLoadout.heroLevel = 999;
        first.recordLoadout.skills[0].level = 20;
        view.Render(Profile());
        Assert.That(((BossRankingEntry)Get("target")).recordLoadout.heroLevel, Is.EqualTo(37));
        Assert.That(view.recordSkills[0].levelLabel.text, Is.EqualTo("Lv.0"));
        Assert.That(view.heroLevel.text, Is.EqualTo("Hero Lv. 37"));

        BossRankingEntry next = Entry(2);
        next.recordId = "record-next";
        next.recordLoadout.heroLevel = 41;
        next.recordLoadout.skills[0].level = 8;
        view.Show(next);
        view.Render(Profile());

        Assert.That(((BossRankingEntry)Get("target")).recordId, Is.EqualTo("record-next"));
        Assert.That(view.heroLevel.text, Is.EqualTo("Hero Lv. 41"));
        Assert.That(view.recordSkills[0].levelLabel.text, Is.EqualTo("Lv.8"));
        Assert.That(view.recordSkills.Count(slot => slot.gameObject.activeSelf), Is.EqualTo(2));
        Assert.That(reader.calls, Is.EqualTo(1), "The existing user profile may be cached while the record context changes.");
    }

    [Test]
    public void ChangingBetweenThreeLocalesKeepsRecordHeroAndUpgradeLevelsAndRetranslatesNames()
    {
        BossRankingEntry entry = Entry(5);
        SetTarget(entry);
        view.Render(Profile());
        Invoke("OnEnable");
        foreach (string code in new[] { "en", "ko", "ja", "en" })
        {
            Select(code);
            Assert.That(view.heroName.text, Is.EqualTo(view.heroes.Single(hero => hero.HeroId == entry.recordLoadout.heroId).HeroName), code);
            Assert.That(view.heroLevel.text, Does.Contain("37"), code);
            Assert.That(view.recordSkills[0].levelLabel.text, Does.Contain("0"), code);
            Assert.That(view.recordCaption.text, Does.Contain(entry.score.ToString("N0")), code);
            for (int i = 0; i < entry.recordLoadout.skills.Length; i++)
            {
                SkillDefinitionSO definition = view.skills.Single(skill => skill.SkillId == entry.recordLoadout.skills[i].skillId);
                Assert.That(view.recordSkills[i].nameLabel.text, Is.EqualTo(LocalizedName(definition)), code);
                Assert.That(view.recordSkills[i].levelLabel.text, Does.Contain(entry.recordLoadout.skills[i].level.ToString()), code);
            }
            Assert.That(((BossRankingEntry)Get("target")).recordLoadout.heroLevel, Is.EqualTo(37));
        }
    }

    BossRankingEntry Entry(int count) => new()
    {
        playerId = TargetPlayer, displayName = "Visitor", countryCode = "KR", profileIconId = "3",
        seasonId = "season-01", recordId = "record-" + count, score = 12345, recordedAt = 42,
        recordLoadout = new BossRecordLoadout { heroId = "hero_firero", heroLevel = 37,
            skills = view.skills.OrderBy(skill => skill.SkillId).Take(count)
                .Select((definition, index) => new BossRecordSkill { skillId = definition.SkillId, level = index * 2 }).ToArray() }
    };

    static PlayerPublicProfileResponse Profile() => new()
    {
        schemaVersion = 1,
        profile = new PublicPlayerIdentity { playerId = TargetPlayer, displayName = "Visitor", countryCode = "KR",
            profileIconId = "3", playerLevel = 25 },
        loadout = new PublicPlayerLoadout { status = "READY", selectedHero = new PublicSelectedHero { heroId = "hero_shuri", heroLevel = 10 },
            slots = Enumerable.Range(0, 6).Select(index => new PublicRuneSlot { slotIndex = index, status = "EMPTY" }).ToArray() }
    };

    static string LocalizedName(SkillDefinitionSO definition) => LocalizationSettings.StringDatabase.GetLocalizedString(
        definition.DisplayName.TableKey, definition.DisplayName.Key);
    static void Select(string code)
    {
        string name = code == "ko" ? "Korean (ko)" : code == "ja" ? "Japanese (ja)" : "English (en)";
        LocalizationSettings.SelectedLocale = AssetDatabase.LoadAssetAtPath<Locale>("Assets/_Locale/" + name + ".asset");
        LocalizationSettings.InitializationOperation.WaitForCompletion();
    }
    void SetTarget(BossRankingEntry entry) => Set("target", entry);
    object Get(string field) => typeof(PlayerPublicProfilePopup).GetField(field, PrivateInstance).GetValue(view);
    void Set(string field, object value) => typeof(PlayerPublicProfilePopup).GetField(field, PrivateInstance).SetValue(view, value);
    void Invoke(string method) => typeof(PlayerPublicProfilePopup).GetMethod(method, PrivateInstance).Invoke(view, null);

    sealed class Reader : IRemotePublicProfileReader
    {
        public int calls;
        public PlayerPublicProfileResponse response;
        public Task<PlayerPublicProfileResponse> LoadPublicProfileAsync(string id, CancellationToken token = default)
        {
            calls++;
            return Task.FromResult(response);
        }
    }
}
#endif
