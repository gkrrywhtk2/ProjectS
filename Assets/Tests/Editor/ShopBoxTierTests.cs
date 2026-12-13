#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using System.IO;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class ShopBoxTierTests
{
    readonly List<Object> created = new();
    Random.State previousRandom;
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    [SetUp] public void Setup() => previousRandom = Random.state;
    [TearDown] public void Cleanup()
    {
        Random.state = previousRandom;
        foreach (var obj in created) if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
    }

    [TestCase("Normal", 1, 2)]
    [TestCase("Epic", 2, 3)]
    public void AuthoredPoolsContainTwentyFourDistinctRewardsPerTier(string name, int min, int max)
    {
        var pool = AssetDatabase.LoadAssetAtPath<ShopBoxDropPool>(
            $"Assets/Scripts/Shop/ShopBox/Data/DropPools/DropPool_{name}ShopBox.asset");
        Assert.That(pool.UseTiers, Is.True);
        Assert.That((int)pool.MinTier, Is.EqualTo(min));
        Assert.That((int)pool.MaxTier, Is.EqualTo(max));
        Assert.That(pool.Entries.Count, Is.EqualTo(48));
        Assert.That(pool.DrawCount, Is.EqualTo(1));
        Assert.That(pool.Entries.All(e => e != null && e.IsValid), Is.True);
        foreach (int tier in new[] { min, max })
        {
            var entries = pool.Entries.Where(e => (int)e.Tier == tier).ToArray();
            Assert.That(entries.Length, Is.EqualTo(24));
            Assert.That(entries.Select(e => e.Item.ItemId).Distinct().Count(), Is.EqualTo(24));
            Assert.That(entries.All(e => e.MinCount == e.MaxCount), Is.True);
            Assert.That(entries.Single(e => e.Item.ItemType == RewardItemType.Gold).MinCount,
                Is.EqualTo(new[] { 0, 1000, 5000, 10000 }[tier]));
            Assert.That(entries.Single(e => e.Item.ItemType == RewardItemType.Energe).MinCount,
                Is.EqualTo(new[] { 0, 5, 15, 30 }[tier]));
            var skills = entries.Where(e => e.Item.ItemType == RewardItemType.SkillPiece).ToArray();
            Assert.That(skills.Length, Is.EqualTo(10));
            Assert.That(skills.All(e => e.MinCount == new[] { 0, 10, 50, 100 }[tier]
                && e.Item.SkillDefinition != null && e.Item.SkillDefinition.IsReleased), Is.True);
            var released = AssetDatabase.FindAssets("t:SkillDefinitionSO").Select(g =>
                AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>(AssetDatabase.GUIDToAssetPath(g))).Where(s => s.IsReleased);
            Assert.That(skills.Select(e => e.Item.SkillDefinition), Is.EquivalentTo(released));
            var fragments = entries.Where(e => e.Item.ItemType == RewardItemType.HeroExp).ToArray();
            string[] heroIds = { "hero_cozic", "hero_dunk", "hero_enerzen", "hero_firero",
                "hero_hook", "hero_opti", "hero_shuri", "hero_soni" };
            Assert.That(fragments.Length, Is.EqualTo(8));
            Assert.That(fragments.All(e => e.Item.HeroData != null && e.MinCount == new[] { 0, 10, 50, 100 }[tier]), Is.True);
            Assert.That(fragments.Select(e => e.Item.HeroData.HeroId), Is.EquivalentTo(heroIds));
            Assert.That(fragments.All(e => pool.GetSelectionWeight(e) == pool.GetSelectionWeight(skills[0])), Is.True);
            var runes = entries.Where(e => e.Item.ItemType == RewardItemType.Rune).ToArray();
            Assert.That(runes.Length, Is.EqualTo(4));
            Assert.That(runes.All(e => e.MinCount == 1 && e.Item.RuneData != null
                && (int)e.Item.RuneData.Grade == tier), Is.True);
            var authoredRunes = AssetDatabase.FindAssets("t:RuneData").Select(g =>
                AssetDatabase.LoadAssetAtPath<RuneData>(AssetDatabase.GUIDToAssetPath(g))).Where(r => (int)r.Grade == tier);
            Assert.That(runes.Select(e => e.Item.RuneData), Is.EquivalentTo(authoredRunes));
            Assert.That((double)entries.Sum(e => pool.GetSelectionWeight(e)) / pool.TotalWeight,
                Is.EqualTo(tier == min ? .8 : .2));
        }
        var odds = new List<ShopBoxDropProbability>();
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds.Count, Is.EqualTo(48), "Different quantities of the same item must stay separate.");
        Assert.That(odds.Take(24).All(o => o.Probability == 1d / 30 && o.PercentageText == "3.333%"), Is.True);
        Assert.That(odds.Skip(24).All(o => o.Probability == 1d / 120 && o.PercentageText == "0.833%"), Is.True);
        Assert.That(pool.RollRewards(10, false).Count, Is.EqualTo(10));
    }

    [Test]
    public void WeightedTiersIgnoreTierSizesAndRawEntryWeights()
    {
        var a = Create<RewardItemData>(); var b = Create<RewardItemData>(); var c = Create<RewardItemData>();
        var pool = Pool(Entry(a, 1, 1), Entry(b, 1, 900), Entry(c, 2, 7),
            Entry(a, 3, 999), Entry(b, 1, 0), Entry(null, 2, 500), null);
        Set(pool, "tier1Weight", 4);
        var odds = new List<ShopBoxDropProbability>();
        var before = Random.state;
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(Random.state, Is.EqualTo(before));
        Assert.That(odds.Select(o => o.Probability), Is.EqualTo(new[] { .4, .4, .2 }));
        Random.InitState(271828);
        int countA = 0, countB = 0, countC = 0;
        for (int i = 0; i < 12000; i++)
        {
            Assert.That(pool.TryRoll(out var stack), Is.True);
            if (stack.Item == a) countA++;
            else if (stack.Item == b) countB++;
            else if (stack.Item == c) countC++;
            else Assert.Fail("An excluded reward was drawn.");
        }
        Assert.That(countA / 12000d, Is.EqualTo(.4).Within(.02));
        Assert.That(countB / 12000d, Is.EqualTo(.4).Within(.02));
        Assert.That(countC / 12000d, Is.EqualTo(.2).Within(.02));
    }

    [Test]
    public void EmptyConfiguredTierFailsAndRuntimeEntryChangesRecomputeOdds()
    {
        var a = Create<RewardItemData>(); var b = Create<RewardItemData>();
        var pool = Pool(Entry(a, 1), Entry(b, 2));
        var odds = new List<ShopBoxDropProbability>();
        Set(pool.Entries[1], "weight", 0);
        Assert.That(pool.HasValidEntries, Is.False);
        Assert.That(pool.TryRoll(out _), Is.False);
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds, Is.Empty);
        Set(pool.Entries[1], "weight", 1);
        Assert.That(pool.HasValidEntries, Is.True);
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds.Select(o => o.Probability), Is.EqualTo(new[] { .5, .5 }));
        Set(pool, "tier1Weight", 4);
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds.Select(o => o.Probability), Is.EqualTo(new[] { .8, .2 }));
        Set(pool, "tier2Weight", 4);
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds.Select(o => o.Probability), Is.EqualTo(new[] { .5, .5 }));
        Set(pool, "minTier", ShopBoxRewardTier.Tier2);
        Set(pool, "maxTier", ShopBoxRewardTier.Tier3);
        Assert.That(pool.HasValidEntries, Is.False);
    }

    [Test]
    public void ThreeWeightedTiersAndDuplicateOutcomesHaveExactCombinedOdds()
    {
        var a = Create<RewardItemData>(); var b = Create<RewardItemData>(); var c = Create<RewardItemData>();
        var pool = Pool(Entry(a, 1), Entry(b, 1), Entry(a, 2), Entry(c, 3));
        Set(pool, "maxTier", ShopBoxRewardTier.Tier3);
        Set(pool, "tier1Weight", 6); Set(pool, "tier2Weight", 3);
        var odds = new List<ShopBoxDropProbability>();
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds.Select(o => o.Probability), Is.EqualTo(new[] { .6, .3, .1 }));
        Assert.That(pool.Entries.Sum(pool.GetSelectionWeight), Is.EqualTo(pool.TotalWeight));
        Random.InitState(12345);
        var rewards = pool.RollRewards(12000, false);
        Assert.That(rewards.Count, Is.EqualTo(12000));
        Assert.That(rewards.Count(r => r.Item == a) / 12000d, Is.EqualTo(.6).Within(.02));
        Assert.That(rewards.Count(r => r.Item == b) / 12000d, Is.EqualTo(.3).Within(.02));
        Assert.That(rewards.Count(r => r.Item == c) / 12000d, Is.EqualTo(.1).Within(.02));
    }

    [TestCase(1)]
    [TestCase(2)]
    public void UnrepresentableTierWeightsFailWithoutDrawingOrPublishingOdds(int firstTierCount)
    {
        var a = Create<RewardItemData>(); var b = Create<RewardItemData>();
        var entries = Enumerable.Range(0, firstTierCount).Select(_ => Entry(a, 1)).Append(Entry(b, 2)).ToArray();
        var pool = Pool(entries);
        Set(pool, "tier1Weight", int.MaxValue);
        var before = Random.state;
        Assert.That(pool.TotalWeight, Is.Zero);
        Assert.That(pool.TryRoll(out _), Is.False);
        var odds = new List<ShopBoxDropProbability>();
        ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds, Is.Empty);
        Assert.That(Random.state, Is.EqualTo(before));
        Set(pool, "tier1Weight", int.MaxValue / 2);
        Assert.That(pool.HasValidEntries, Is.EqualTo(firstTierCount == 1));
    }

    [Test]
    public void ServerExportUsesTheSameFinalProbabilitiesAndIncludesNewRuneRewards()
    {
        var settings = AssetDatabase.LoadAssetAtPath<BackendContentExportSettings>(
            "Assets/BackendContent/BackendContentExportSettings.asset");
        var document = BackendContentExporter.BuildDocument(settings);
        foreach (var box in document.shopBoxes)
        {
            var pool = AssetDatabase.LoadAssetAtPath<ShopBoxDropPool>(
                $"Assets/Scripts/Shop/ShopBox/Data/DropPools/DropPool_{box.grade}ShopBox.asset");
            Assert.That(box.dropEntries.Count, Is.EqualTo(48));
            int total = box.dropEntries.Sum(e => e.weight);
            Assert.That(total, Is.EqualTo(pool.TotalWeight));
            for (int i = 0; i < box.dropEntries.Count; i++)
            {
                Assert.That(box.dropEntries[i].weight, Is.EqualTo(pool.GetSelectionWeight(pool.Entries[i])));
                Assert.That((double)box.dropEntries[i].weight / total, Is.EqualTo(i < 24 ? 1d / 30 : 1d / 120));
            }
            Assert.That(box.dropEntries.All(e => document.rewardItems.Any(r => r.itemId == e.itemId)), Is.True);
        }
    }

    [TestCase("ko", 2532)]
    [TestCase("en", 2532)]
    [TestCase("ja", 2532)]
    [TestCase("ko", 2080)]
    [TestCase("en", 2080)]
    [TestCase("ja", 2080)]
    public void ActualPopupShowsBothQuantitiesAndExactOddsAfterReopenAndLocaleRoundTrip(string locale, int height)
    {
        var previousLocale = LocalizationSettings.SelectedLocale;
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var preview = EditorSceneManager.NewPreviewScene();
        var previousTarget = RenderTexture.active;
        RenderTexture target = null;
        Camera camera = null;
        try
        {
            var source = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ShopBoxDropInfoPopup>(true)).Single();
            var cameraObject = new GameObject("Tier odds capture camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, preview);
            camera = cameraObject.GetComponent<Camera>(); camera.scene = preview;
            camera.orthographic = true; camera.orthographicSize = height / 2f;
            camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.08f, .09f, .14f);
            target = new RenderTexture(1170, height, 24);
            camera.targetTexture = target;
            var root = new GameObject("Tier odds canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(root, preview);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            ((RectTransform)root.transform).sizeDelta = new Vector2(1170, height);
            root.SetActive(false);
            var view = Object.Instantiate(source, root.transform);
            view.enabled = false; // Explicit Refresh calls; no Edit Mode polling or gameplay services.
            var rect = (RectTransform)view.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(1170, height); rect.anchoredPosition = Vector2.zero;
            root.SetActive(true);
            Directory.CreateDirectory("Logs/ShopBoxTiers");
            foreach (var grade in new[] { ShopBoxGrade.Normal, ShopBoxGrade.Epic })
            {
                foreach (string code in new[] { locale, "ko", locale })
                {
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                    if (grade == ShopBoxGrade.Normal) view.OpenNormal(); else view.OpenEpic();
                    view.Refresh();
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(view.scrollRect.content);
                    Canvas.ForceUpdateCanvases();
                    var rows = view.scrollRect.content.GetComponentsInChildren<ShopBoxDropInfoRow>(true)
                        .Where(r => r != view.rowTemplate && r.gameObject.activeSelf).ToArray();
                    Assert.That(rows.Length, Is.EqualTo(48));
                    Assert.That(rows.Take(24).All(r => r.probability.text == "3.333%"), Is.True);
                    Assert.That(rows.Skip(24).All(r => r.probability.text == "0.833%"), Is.True);
                    Assert.That(rows[0].quantity.text, Is.EqualTo(grade == ShopBoxGrade.Normal ? "x1,000" : "x5,000"));
                    Assert.That(rows[24].quantity.text, Is.EqualTo(grade == ShopBoxGrade.Normal ? "x5,000" : "x10,000"));
                    Assert.That(rows.All(r => !r.itemName.text.Contains("Tier") && !r.itemName.text.Contains("티어")), Is.True);
                    foreach (var row in rows)
                        foreach (TMP_Text text in new[] { row.itemName, row.quantity, row.probability })
                        {
                            text.ForceMeshUpdate(true, true);
                            Assert.That(text.isTextOverflowing || text.isTextTruncated, Is.False, code + ": " + text.text);
                            Assert.That(text.GetComponent<UiTextStyle>(), Is.Not.Null);
                            Assert.That(ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out var ink), Is.True, text.text);
                            Assert.That(ProjectSKoreanTypographyValidation.Outside(ink, text.rectTransform.rect), Is.False, code + ": " + text.text);
                            foreach (var character in text.textInfo.characterInfo.Take(text.textInfo.characterCount))
                                if (!char.IsWhiteSpace(character.character))
                                    Assert.That(character.textElement?.unicode, Is.EqualTo((uint)character.character), code + ": " + text.text);
                        }
                    if (code == locale)
                    {
                        foreach (int position in new[] { 1, 0 })
                        {
                            view.scrollRect.verticalNormalizedPosition = position;
                            Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                            var image = new Texture2D(1170, height, TextureFormat.RGB24, false);
                            try
                            {
                                image.ReadPixels(new Rect(0, 0, 1170, height), 0, 0); image.Apply();
                                File.WriteAllBytes($"Logs/ShopBoxTiers/{grade}-{locale}-{height}-{position}.png", image.EncodeToPNG());
                            }
                            finally { Object.DestroyImmediate(image); }
                        }
                    }
                    view.Close();
                }
            }
        }
        finally
        {
            if (camera != null) camera.targetTexture = null;
            RenderTexture.active = previousTarget;
            EditorSceneManager.ClosePreviewScene(preview);
            EditorSceneManager.ClosePreviewScene(scene);
            LocalizationSettings.SelectedLocale = previousLocale;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
        }
    }

    T Create<T>() where T : ScriptableObject
    { var obj = ScriptableObject.CreateInstance<T>(); created.Add(obj); return obj; }
    ShopBoxDropPool Pool(params WeightedRewardEntry[] entries)
    {
        var pool = Create<ShopBoxDropPool>();
        Set(pool, "useTiers", true); Set(pool, "entries", entries);
        return pool;
    }
    static WeightedRewardEntry Entry(RewardItemData item, int tier, int weight = 1)
    {
        var entry = new WeightedRewardEntry();
        Set(entry, "item", item); Set(entry, "tier", (ShopBoxRewardTier)tier); Set(entry, "weight", weight);
        return entry;
    }
    static void Set(object target, string field, object value)
        => target.GetType().GetField(field, Fields).SetValue(target, value);
}
#endif
