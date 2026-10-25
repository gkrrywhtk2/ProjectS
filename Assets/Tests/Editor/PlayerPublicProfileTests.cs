#if UNITY_INCLUDE_TESTS
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System.Reflection;

public sealed class PlayerPublicProfileTests
{
    GameObject root;
    PlayerPublicProfilePopup view;

    [SetUp]
    public void SetUp()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<PlayerPublicProfilePopup>("Assets/Resources/UI/PlayerPublicProfilePopup.prefab");
        Assert.That(prefab, Is.Not.Null);
        view = UnityEngine.Object.Instantiate(prefab);
        root = view.gameObject;
    }

    [TearDown]
    public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

    static PlayerPublicProfileResponse Response() => new()
    {
        schemaVersion = 1,
        profile = new PublicPlayerIdentity { playerId = "other", displayName = "<size=999>Player</size>",
            countryCode = "KR", profileIconId = "3", playerLevel = 25 },
        loadout = new PublicPlayerLoadout { status = "READY", selectedHero = new PublicSelectedHero { heroId = "hero_shuri", heroLevel = 10 },
            slots = new[] {
                new PublicRuneSlot { slotIndex = 0, status = "EQUIPPED", runeDefinitionId = "100101", grade = 1,
                    effects = new[] { new PublicRuneEffect { effectType = "AttackFlat", value = 999 } } },
                new PublicRuneSlot { slotIndex = 1, status = "EMPTY" },
                new PublicRuneSlot { slotIndex = 2, status = "EMPTY" },
                new PublicRuneSlot { slotIndex = 3, status = "EMPTY" },
                new PublicRuneSlot { slotIndex = 4, status = "EMPTY" },
                new PublicRuneSlot { slotIndex = 5, status = "LOCKED", unlockHeroLevel = 15 }
            } }
    };

    [Test]
    public void PrefabContainsExistingThemeAssetsAndCompleteCatalogs()
    {
        Assert.That(Resources.Load<PlayerPublicProfilePopup>(PlayerPublicProfilePopup.ResourcePath), Is.Not.Null);
        Assert.That(view.heroes.Length, Is.EqualTo(8));
        Assert.That(view.runes.Length, Is.EqualTo(24));
        Assert.That(view.profiles.Length, Is.GreaterThanOrEqualTo(9));
        Assert.That(view.runeSlots.Length, Is.EqualTo(6));
        var runeInfoSource = AssetDatabase.LoadAssetAtPath<RuneInfo_HeroDetail>("Assets/Scripts/Rune/RuneInfo_Inven.prefab");
        Assert.That(view.runeInfoPanel.Find("Bg").GetComponent<Image>().sprite,
            Is.SameAs(runeInfoSource.transform.Find("Popup/Bg").GetComponent<Image>().sprite));
        Assert.That(view.runeInfo.runeName_Text.font, Is.SameAs(runeInfoSource.runeName_Text.font));
        Assert.That(view.runeInfo.GetComponentsInChildren<Button>(true).Length, Is.EqualTo(2), "Only backdrop and close actions");
        Assert.That(view.runeInfo.GetComponentsInChildren<MonoBehaviour>(true)
            .Any(item => item.GetType().Name is "RuneInfo_Inven" or "RuneInfo_Inven_EquipModule" or "RuneInfo_SellModule"), Is.False);
        foreach (var slot in view.runeSlots)
        {
            Assert.That(AssetDatabase.GetAssetPath(slot.frame.sprite), Does.Contain("Assets/AssetDownloads/VerticalUI/"));
            Assert.That(slot.icon.raycastTarget, Is.False);
        }
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject), Is.Zero, child.name);
    }

    [Test]
    public void DisplaysRemoteProfileAndDistinctPlayerAndHeroLevels()
    {
        var response = Response(); view.Render(response);
        Assert.That(view.nameLabel.text, Is.EqualTo(response.profile.displayName));
        Assert.That(view.nameLabel.richText, Is.False);
        Assert.That(view.playerLevel.text, Does.Contain("25"));
        Assert.That(view.heroLevel.text, Does.Contain("10"));
        Assert.That(view.profileIcon.Definition.IconId, Is.EqualTo("3"));
        Assert.That(view.flag.sprite, Is.SameAs(BossCountryFlags.Get("KR")));
    }

    [Test]
    public void EveryHeroRendersAtItsOriginalSpriteAspectRatio()
    {
        var populate = typeof(Image).GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic,
            null, new[] { typeof(VertexHelper) }, null);
        foreach (var hero in view.heroes)
        {
            var response = Response(); response.loadout.selectedHero.heroId = hero.HeroId;
            view.Render(response);
            using var vertices = new VertexHelper();
            var mesh = new Mesh();
            try
            {
                populate.Invoke(view.heroImage, new object[] { vertices }); vertices.FillMesh(mesh);
                var bounds = mesh.bounds;
                var padding = UnityEngine.Sprites.DataUtility.GetPadding(hero.CardImage);
                float width = hero.CardImage.rect.width - padding.x - padding.z;
                float height = hero.CardImage.rect.height - padding.y - padding.w;
                Assert.That(bounds.size.x / bounds.size.y, Is.EqualTo(width / height).Within(.001f), hero.HeroId);
                Assert.That(bounds.size.x, Is.LessThanOrEqualTo(view.heroImage.rectTransform.rect.width + .01f));
                Assert.That(bounds.size.y, Is.LessThanOrEqualTo(view.heroImage.rectTransform.rect.height + .01f));
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }

    [Test]
    public void RemoteEffectValuesAreDisplayedWithoutChangingLocalRuneAssets()
    {
        RuneData rune = view.runes.First(item => item.RuneId == "100101");
        string before = JsonUtility.ToJson(rune);
        view.Render(Response());
        Assert.That(view.effectsText.text, Does.Contain("999"));
        Assert.That(JsonUtility.ToJson(rune), Is.EqualTo(before));
        Assert.That(view.runeSlots[0].icon.enabled, Is.True);
        Assert.That(view.runeSlots[1].icon.enabled, Is.False);
        Assert.That(view.runeSlots[1].button.interactable, Is.False);
        Assert.That(view.runeSlots[5].label.text, Is.EqualTo("Lv.15"));
        OpenRune(Response().loadout.slots[0]);
        Assert.That(view.runeInfo.runeEffectValue_Text.text, Is.EqualTo("+999"));
        // OnEnable/locale refresh must not replace the remote value with this device's catalog value.
        view.runeInfo.Refresh();
        Assert.That(view.runeInfo.runeEffectValue_Text.text, Is.EqualTo("+999"));
        Assert.That(JsonUtility.ToJson(rune), Is.EqualTo(before));
        view.runeInfo.Refresh(rune);
        Assert.That(view.runeInfo.runeEffectValue_Text.text, Is.EqualTo("+5"), "Normal inventory rendering still uses RuneData");
    }

    [TestCase("NO_SELECTED_HERO")]
    [TestCase("UNAVAILABLE")]
    public void ExplicitLoadoutStateSuppressesInventedHero(string status)
    {
        var response = Response(); response.loadout.status = status;
        view.Render(response);
        Assert.That(view.loadoutBody.activeSelf, Is.False);
        Assert.That(view.statusLabel.gameObject.activeSelf, Is.True);
    }

    [Test]
    public void MissingCountryDoesNotBecomeTheViewersLanguageCountry()
    {
        var response = Response(); response.profile.countryCode = ""; view.Render(response);
        Assert.That(view.flag.enabled, Is.False);
        Assert.That(view.countryLabel.text, Is.Not.EqualTo("KR"));
    }

    [Test]
    public void UnknownRuneRetainsRemoteGradeAndEffects()
    {
        var response = Response(); response.loadout.slots[0].runeDefinitionId = "new-content";
        response.loadout.slots[0].grade = 6; view.Render(response);
        Assert.That(view.runeSlots[0].icon.enabled, Is.False);
        Assert.That(view.runeSlots[0].label.text, Does.Contain("VI"));
        Assert.That(view.effectsText.text, Does.Contain("999"));
        OpenRune(response.loadout.slots[0]);
        Assert.That(view.runeInfo.runeIcon.enabled, Is.False);
        Assert.That(view.runeInfo.runeRankLabel_Text.text, Does.Contain("VI"));
        Assert.That(view.runeInfo.runeEffectValue_Text.text, Is.EqualTo("+999"));
    }

    void OpenRune(PublicRuneSlot slot) => typeof(PlayerPublicProfilePopup)
        .GetMethod("ShowRune", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, new object[] { slot });

    [Test]
    public void RowRebindingTargetsTheCurrentUserExactlyOnceAndIgnoresDrag()
    {
        var row = root.AddComponent<BossRankingRowProfileButton>();
        string opened = null; int clicks = 0;
        Action<BossRankingEntry> click = entry => { opened = entry.playerId; clicks++; };
        row.Bind(new BossRankingEntry { playerId = "old" }, click);
        row.Bind(new BossRankingEntry { playerId = "new" }, click);
        var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left, eligibleForClick = true, dragging = true };
        row.OnPointerClick(pointer); Assert.That(clicks, Is.Zero);
        pointer.dragging = false; pointer.eligibleForClick = false;
        row.OnPointerClick(pointer); Assert.That(clicks, Is.Zero);
        pointer.eligibleForClick = true; row.OnPointerClick(pointer);
        Assert.That(opened, Is.EqualTo("new")); Assert.That(clicks, Is.EqualTo(1));
    }

    [Test]
    public void EffectSummaryAddsStatsMultipliesRewardsAndKeepsSkillsSeparate()
    {
        PublicRuneSlot Slot(int index, params PublicRuneEffect[] effects) => new() { slotIndex = index, status = "EQUIPPED", effects = effects };
        PublicRuneEffect Effect(string type, float value, int skill = 0) => new() { effectType = type, value = value, skillId = skill };
        var slots = new[] {
            Slot(0, Effect("AttackFlat", 5), Effect("EndGameGoldRewardMultiplier", 1.2f), Effect("SkillDamagePercent", 10, 1)),
            Slot(1, Effect("AttackFlat", 10), Effect("EndGameGoldRewardMultiplier", 1.5f), Effect("SkillDamagePercent", 20, 2)),
            Slot(2, Effect("AttackPercent", 3), Effect("AllSkillDamagePercent", 5))
        };
        var sums = PublicProfilePresentation.Sum(slots);
        Assert.That(sums.Single(x => x.effectType == "AttackFlat").value, Is.EqualTo(15));
        Assert.That(sums.Single(x => x.effectType == "AttackPercent").value, Is.EqualTo(3));
        Assert.That(sums.Single(x => x.effectType == "EndGameGoldRewardMultiplier").value, Is.EqualTo(1.8f).Within(.0001f));
        Assert.That(sums.Count(x => x.effectType == "SkillDamagePercent"), Is.EqualTo(2));
        Assert.That(slots[0].effects[0].value, Is.EqualTo(5), "Summation must not mutate source effects.");
    }

    [Test]
    public void MalformedEffectsAndUnavailableSlotsAreNotCounted()
    {
        var slot = new PublicRuneSlot { slotIndex = 0, status = "EQUIPPED", effects = new[] {
            new PublicRuneEffect { effectType = "AttackFlat", value = 5 },
            new PublicRuneEffect { effectType = "AttackFlat", value = float.NaN },
            new PublicRuneEffect { effectType = "FutureType", value = 999 } } };
        Assert.That(PublicProfilePresentation.Sum(new[] { slot, slot }).Single().value, Is.EqualTo(5));
        slot.status = "UNAVAILABLE";
        Assert.That(PublicProfilePresentation.Sum(new[] { slot }), Is.Empty);
    }
}
#endif
