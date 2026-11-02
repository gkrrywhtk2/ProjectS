#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public sealed class StageEntryTipRotationTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    GameObject root;
    StageEntryLoading view;
    StageEntryLoadingStyle style;
    [SetUp] public void SetUp()
    {
        InvokeStatic("ResetStatics");
        root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSStageEntryLoadingInstaller.PrefabPath));
        view = root.GetComponent<StageEntryLoading>();
        style = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath);
    }
    [TearDown] public void TearDown()
    {
        if (root != null) Object.DestroyImmediate(root);
        InvokeStatic("ResetStatics");
    }

    [Test]
    public void AuthoredCatalogContainsExactlyTheSevenApprovedTipsAndEightRealHeroImages()
    {
        Assert.That(style.tips, Has.Length.EqualTo(7));
        string[] expected = {
            "영웅마다 시작 스킬이 달라요. 첫 스킬부터 원하는 전투 조합을 만들어 보세요.",
            "영웅마다 공격력·공격 속도·치명타 확률이 달라요. 시작 스킬과 능력치를 함께 살펴보세요.",
            "룬 장착 상태는 영웅마다 달라요. 영웅을 바꿨다면 출전 전에 룬도 확인해 주세요.",
            "같은 종류·같은 레벨의 룬 3개를 모으면 한 단계 높은 룬으로 합성할 수 있어요.",
            "한 전투에서 사용할 수 있는 스킬은 최대 5개예요. 남은 자리에 어떤 스킬을 넣을지 생각해 보세요.",
            "잠긴 스킬의 조각도 미리 모을 수 있어요. 필요한 플레이어 레벨에 도달하면 스킬이 열려요.",
            "치명타 확률은 발동 기회를, 치명타 피해는 위력을 높여요. 두 능력치를 함께 살펴보세요."
        };
        Assert.That(style.tips.Select(t => t.korean), Is.EqualTo(expected));
        foreach (var tip in style.tips)
        {
            Assert.That(tip.english, Is.Not.Empty);
            Assert.That(tip.japanese, Is.Not.Empty);
            Assert.That(tip.GetText("en-US"), Is.EqualTo(tip.english));
            Assert.That(tip.GetText("ja-JP"), Is.EqualTo(tip.japanese));
        }
        Assert.That(style.tipHeroes, Has.Length.EqualTo(8));
        Assert.That(style.tipHeroes.Distinct().Count(), Is.EqualTo(8));
        var heroes = AssetDatabase.FindAssets("t:HeroData", new[] { "Assets/Scripts/Hero/SO" })
            .Select(g => AssetDatabase.LoadAssetAtPath<HeroData>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
        Assert.That(style.tipHeroes, Is.EquivalentTo(heroes.Select(h => h.CardImage)));
        foreach (var image in style.tipHeroes)
            Assert.That(AssetDatabase.GetAssetPath(image), Does.StartWith("Assets/AssetDownloads/"));
    }

    [TestCase(7)] [TestCase(8)]
    public void RotationVisitsEveryEntryOncePerCycleAndNeverRepeatsAcrossCycleBoundaries(int count)
    {
        var rotation = new StageEntryRotation();
        int previous = -1;
        for (int cycle = 0; cycle < 100; cycle++)
        {
            var seen = new HashSet<int>();
            for (int entry = 0; entry < count; entry++)
            {
                int next = rotation.Next(count);
                Assert.That(next, Is.InRange(0, count - 1));
                Assert.That(next, Is.Not.EqualTo(previous));
                Assert.That(seen.Add(next), Is.True);
                previous = next;
            }
        }
        Assert.That(rotation.Next(0), Is.EqualTo(-1));
        Assert.That(rotation.Next(1), Is.Zero);
        rotation.Reset();
        Assert.That(rotation.Next(1), Is.Zero);
        Assert.That(rotation.Next(count), Is.InRange(0, count - 1));
    }

    [Test]
    public void EntrancesAndLongWaitsRotateArtworkWithoutRebuildingUiOrConsumingCombatRandom()
    {
        int[] hierarchy = root.GetComponentsInChildren<Transform>(true).Select(t => t.GetInstanceID()).ToArray();
        var image = Get<Image>("selectedHero");
        var tip = Get<TMP_Text>("tipText");
        Sprite previousHero = null;
        string previousTip = null;
        var seenHeroes = new HashSet<Sprite>();
        var seenTips = new HashSet<string>();
        var randomState = Random.state;
        for (int entry = 0; entry < 56; entry++)
        {
            if (entry % 2 == 0) Invoke("PrepareView");
            else
            {
                Set("closed", false);
                Set("tipElapsed", style.tipIntervalSeconds + 1);
                Invoke("Update");
            }
            Assert.That(image.sprite, Is.Not.EqualTo(previousHero));
            Assert.That(tip.text, Is.Not.EqualTo(previousTip));
            seenHeroes.Add(image.sprite); seenTips.Add(tip.text);
            if ((entry + 1) % 8 == 0) { Assert.That(seenHeroes.Count, Is.EqualTo(8)); seenHeroes.Clear(); }
            if ((entry + 1) % 7 == 0) { Assert.That(seenTips.Count, Is.EqualTo(7)); seenTips.Clear(); }
            previousHero = image.sprite; previousTip = tip.text;
            // The same prepared view and all authored objects are retained.
            Assert.That(root.GetComponentsInChildren<Transform>(true).Select(t => t.GetInstanceID()), Is.EqualTo(hierarchy));
        }
        Assert.That(Random.state, Is.EqualTo(randomState), "Presentation rotation must not consume the combat RNG.");
    }

    [Test]
    public void LanguageChangesKeepTheCurrentTipAndHeroAndEmptyArtCatalogUsesTheFallback()
    {
        Invoke("PrepareView");
        var image = Get<Image>("selectedHero");
        var hero = image.sprite;
        int index = Get<int>("tipIndex");
        foreach (string code in new[] { "en", "ja", "ko", "en" })
        {
            Invoke("RefreshText", code);
            Assert.That(Get<TMP_Text>("tipText").text, Is.EqualTo(style.tips[index].GetText(code)));
            Assert.That(image.sprite, Is.SameAs(hero));
            Assert.That(Get<int>("tipIndex"), Is.EqualTo(index));
            Assert.That(Get<TMP_Text>("tipText").font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, code)));
        }
        var empty = Object.Instantiate(style);
        try
        {
            empty.tipHeroes = System.Array.Empty<Sprite>();
            Set("style", empty);
            Invoke("PrepareView");
            Assert.That(image.sprite, Is.SameAs(style.fallbackHero));
        }
        finally { Object.DestroyImmediate(empty); }
    }

    T Get<T>(string field) => (T)typeof(StageEntryLoading).GetField(field, Hidden).GetValue(view);
    void Set(string field, object value) => typeof(StageEntryLoading).GetField(field, Hidden).SetValue(view, value);
    void Invoke(string method, params object[] args) => typeof(StageEntryLoading).GetMethod(method, Hidden).Invoke(view, args);
    static void InvokeStatic(string method) => typeof(StageEntryLoading).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
}
#endif
