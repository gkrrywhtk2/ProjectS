#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public sealed class KoreanTypographyTests
{
    [System.Serializable] sealed class BindingManifest { public BindingContract[] bindings; }
    [System.Serializable] sealed class BindingContract { public string path, table, key; }

    [Test] public void ReviewedStaticLabelsHaveLiveLocalizationCallbacksIncludingInheritedPrefabs()
    {
        var contract = JsonUtility.FromJson<BindingManifest>(System.IO.File.ReadAllText("Docs/TypographyReferences/Implementation/coverage-static-bindings.json"));
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var ui = scene.GetRootGameObjects().Single(g => g.name == "UIRoot").transform;
            foreach (var item in contract.bindings)
            {
                var target = ui.Find(item.path.Substring("UIRoot/".Length))?.GetComponent<TMP_Text>();
                Assert.That(target, Is.Not.Null, item.path);
                var localizer = target.GetComponents<UnityEngine.Localization.Components.LocalizeStringEvent>()
                    .SingleOrDefault(l => l.StringReference.TableReference.TableCollectionName == item.table && l.StringReference.TableEntryReference.Key == item.key);
                Assert.That(localizer, Is.Not.Null, item.path);
                Assert.That(Enumerable.Range(0, localizer.OnUpdateString.GetPersistentEventCount())
                    .Any(i => localizer.OnUpdateString.GetPersistentTarget(i) == target && localizer.OnUpdateString.GetPersistentMethodName(i) == "SetText"), Is.True, item.path);
            }
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
    }

    [TestCase("ko", "1일차", "7일차")]
    [TestCase("en", "DAY 1", "DAY 7")]
    [TestCase("ja", "1日目", "7日目")]
    public void DailyLoginDayLabelsUseTheSelectedLocale(string locale, string first, string last)
    {
        Select(locale);
        var method = typeof(DailyLoginBonus).GetMethod("GetDayLabel", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Assert.That(method.Invoke(null, new object[] { 1 }), Is.EqualTo(first));
        Assert.That(method.Invoke(null, new object[] { 7 }), Is.EqualTo(last));
    }

    [Test] public void RewardDescriptionsAndBossNamesDoNotUseUntranslatedFallbacksInKorean()
    {
        Select("ko");
        var key = AssetDatabase.LoadAssetAtPath<RewardItemData>("Assets/Scripts/Stage/Result/RewardsItem/Gold/RewardItem_DungeonKey.asset");
        Assert.That(key.Description, Is.EqualTo("일일 던전에 입장할 때 사용하는 열쇠입니다."));
        foreach (var item in new[] { ("Boss_01", "보스 01"), ("Boss_05", "보스 05"), ("BossSeason01_Bos04", "보스 04") })
        {
            var monster = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/" + item.Item1 + ".asset");
            Assert.That(monster.MonsterName, Is.EqualTo(item.Item2));
        }
    }
    GameObject root;
    Locale previous;
    [SetUp] public void SetUp()
    {
        previous = LocalizationSettings.SelectedLocale;
        root = new GameObject("Korean typography", typeof(RectTransform), typeof(Canvas));
        ((RectTransform)root.transform).sizeDelta = new Vector2(1170, 2532);
        Select("en");
    }
    [TearDown] public void TearDown()
    { Object.DestroyImmediate(root); LocalizationSettings.SelectedLocale = previous; }
    static void Select(string code)
    { LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code); }
    TMP_Text Text()
    {
        var t = new GameObject("Value", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        t.transform.SetParent(root.transform, false);
        t.rectTransform.sizeDelta = new Vector2(800, 180);
        t.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath("1b5c9a7370e424d53a1b8a999cf54a02"));
        t.fontSize = 40; t.enableAutoSizing = false;
        return t;
    }
    [Test] public void CloneCreatedInKoreanSelectsEachLocaleNumericTypefaceAndMaterial()
    {
        TMP_Text text = Text(); var font = text.font; var material = text.fontSharedMaterial;
        var style = UiTextStyle.SetRole(text, UiTextRole.Numeric);
        style.Apply("ko");
        var clone = Object.Instantiate(text.gameObject, root.transform).GetComponent<TMP_Text>();
        foreach (string code in new[] { "ja", "ko", "en" })
        {
            clone.GetComponent<UiTextStyle>().Apply(code);
            Assert.That(clone.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Numeric, code)));
            Assert.That(clone.GetComponent<UiTextStyle>().AuthoredFont, Is.SameAs(font));
        }
    }
    [Test] public void HeroPurchasePriceKeepsAuthoredStyleAndUpdatesAcrossLocales()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var sourceOwner = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<HeroDetail>(true)).Single();
            var source = sourceOwner.priceText_purchaseButton;
            Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentHeroPurchasePrice(source), Is.True);
            Assert.That(source.GetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>(), Is.Null);
            var font = source.font;
            var material = source.fontSharedMaterial;
            var manager = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LocalizedFontManager>(true)).First();
            var ownerObject = new GameObject("Price owner");
            ownerObject.SetActive(false);
            ownerObject.transform.SetParent(root.transform, false);
            var owner = ownerObject.AddComponent<HeroDetail>();
            var text = Object.Instantiate(source.gameObject, ownerObject.transform, false).GetComponent<TMP_Text>();
            owner.priceText_purchaseButton = text;
            var applyText = typeof(HeroDetail).GetMethod("ApplyText", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (string code in new[] { "ko", "en", "ja", "pt-PT", "pt-BR", "ko" })
            {
                Select(code);
                text.gameObject.SetActive(false); text.gameObject.SetActive(true);
                manager.ApplyFonts(ownerObject.transform);
                foreach (int price in new[] { 0, 1000, 3000 })
                {
                    applyText.Invoke(owner, new object[] { new HeroDetailViewData { purchasePrice = price, hasEnoughPurchaseGem = true } });
                    Assert.That(text.text, Is.EqualTo(price.ToString()), code);
                    Assert.That(text.font, Is.SameAs(font), code);
                    Assert.That(text.fontSharedMaterial, Is.SameAs(material), code);
                    Assert.That(text.fontSize, Is.EqualTo(source.fontSize), code);
                    Assert.That(text.enableAutoSizing, Is.EqualTo(source.enableAutoSizing), code);
                    Assert.That(text.rectTransform.sizeDelta, Is.EqualTo(source.rectTransform.sizeDelta), code);
                }
            }
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
    }
    [Test] public void WaveCountKeepsAuthoredFontWhileProgressAndLocalesChange()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var roots = scene.GetRootGameObjects();
            var source = roots.SelectMany(g => g.GetComponentsInChildren<WaveSliderUI>(true)).Single();
            var original = source.count;
            Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentWaveCount(original), Is.True);
            Assert.That(original.font.name, Is.EqualTo("Cairo_Line_Black SDF"));
            var manager = roots.SelectMany(g => g.GetComponentsInChildren<LocalizedFontManager>(true)).First();
            var slider = Object.Instantiate(source, root.transform, false);
            var text = slider.count;
            Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentWaveCount(text), Is.True);
            var codes = ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released)
                .Select(l => l.Code).Append("en");
            foreach (var code in codes)
            {
                Select(code);
                Assert.That(LocalizationSettings.SelectedLocale.Identifier.Code, Is.EqualTo(code));
                slider.gameObject.SetActive(false);
                slider.gameObject.SetActive(true);
                manager.ApplyFonts(slider.transform);
                foreach (var (wave, target) in new[] { (0, 20), (19, 20), (20, 20), (0, 5), (5, 5) })
                {
                    slider.Refresh(wave, target, (float)wave / target);
                    Assert.That(text.text, Is.EqualTo($"{wave}/{target}"), code);
                    Assert.That(text.font, Is.SameAs(original.font), code);
                    Assert.That(text.fontSharedMaterial, Is.SameAs(original.fontSharedMaterial), code);
                    Assert.That(text.enableAutoSizing, Is.EqualTo(original.enableAutoSizing), code);
                    Assert.That(text.fontSizeMin, Is.EqualTo(original.fontSizeMin), code);
                    Assert.That(text.fontSizeMax, Is.EqualTo(original.fontSizeMax), code);
                    Assert.That(text.rectTransform.sizeDelta, Is.EqualTo(original.rectTransform.sizeDelta), code);
                    Assert.That(text.rectTransform.anchoredPosition, Is.EqualTo(original.rectTransform.anchoredPosition), code);
                }
            }

            const string output = "Logs/WaveCountOriginalFont";
            System.IO.Directory.CreateDirectory(output);
            foreach (var code in new[] { "ko", "en", "ja" })
            {
                var frame = ProjectSKoreanTypographyValidation.Render(source.gameObject, "wave", code, "wave-authored",
                    1170, 2532, imageDirectory: output, bind: copy => copy.GetComponent<WaveSliderUI>().Refresh(20, 20, 1f));
                System.IO.File.WriteAllText(output + "/wave-" + code + ".json", JsonUtility.ToJson(frame, true));
                var value = frame.texts.Single(t => t.text == "20/20");
                Assert.That(value.font, Is.EqualTo(original.font.name), code);
                Assert.That(value.rendered && !value.truncated && !value.boundsOverflow, Is.True, code);
                // Keep viewport diagnostics separate from the authored typeface contract.
                float left = 1170f / 2 + value.centerX - value.glyphWidth / 2;
                if (value.overflow || left < 0)
                    Debug.LogWarning($"Wave count ({code}): left edge {left:F1}, TMP overflow {value.overflow}. See {frame.image}");
            }
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
    }
    [Test] public void CombatHealthKeepsAuthoredFontWhileValuesAndLocalesChange()
    {
        const string output = "Logs/HealthTextOriginalFont";
        System.IO.Directory.CreateDirectory(output);
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var sourceOwner = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Box_Health>(true)).Single();
            var source = sourceOwner.healthText;
            Assert.That(source.GetComponent<UiTextStyle>(), Is.Null);
            Assert.That(source.GetComponent<LocalizedFontIgnore>(), Is.Not.Null);
            Assert.That(source.GetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>(), Is.Null);
            Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentHealth(source, new[] { sourceOwner.healthText }), Is.True);
            var text = Object.Instantiate(source.gameObject, root.transform, false).GetComponent<TMP_Text>();
            var font = source.font; var material = source.fontSharedMaterial;
            var geometry = (source.rectTransform.anchorMin, source.rectTransform.anchorMax,
                source.rectTransform.anchoredPosition, source.rectTransform.sizeDelta);
            var manager = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LocalizedFontManager>(true)).First();
            var owner = new GameObject("Health value owner").AddComponent<Box_Health>();
            owner.transform.SetParent(root.transform, false);
            owner.healthText = text;
            // Ordinary MonoBehaviour.Awake is not dispatched by an Edit Mode fixture.
            typeof(Box_Health).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(owner, null);
            foreach (string code in new[] { "ko", "en", "ja", "pt-PT", "pt-BR", "ko" })
            {
                Select(code);
                text.gameObject.SetActive(false); text.gameObject.SetActive(true);
                manager.ApplyFonts(text.transform);
                foreach (float health in new[] { 3000f, 2875.5f, 1f, 0f })
                {
                    owner.SetMaxHealth(health, true);
                    Assert.That(text.text, Is.EqualTo(Mathf.CeilToInt(health).ToString()));
                    Assert.That(text.font, Is.SameAs(font), code);
                    Assert.That(text.fontSharedMaterial, Is.SameAs(material), code);
                    Assert.That(text.enableAutoSizing, Is.EqualTo(source.enableAutoSizing));
                    Assert.That(text.fontSizeMax, Is.EqualTo(source.fontSizeMax));
                    Assert.That(text.fontSizeMin, Is.EqualTo(source.fontSizeMin));
                    Assert.That((text.rectTransform.anchorMin, text.rectTransform.anchorMax,
                        text.rectTransform.anchoredPosition, text.rectTransform.sizeDelta), Is.EqualTo(geometry));
                }
                owner.SetMaxHealth(3000, true);
                var clone = Object.Instantiate(text.gameObject, root.transform, false).GetComponent<TMP_Text>();
                manager.ApplyFonts(clone.transform);
                Assert.That(clone.font, Is.SameAs(font));
                Assert.That(clone.fontSharedMaterial, Is.SameAs(material));
                Object.DestroyImmediate(clone.gameObject);
                var frame = ProjectSKoreanTypographyValidation.Render(source.gameObject, "health", code, "health-authored",
                    400, 180, imageDirectory: output);
                System.IO.File.WriteAllText(output + "/" + code + ".json", JsonUtility.ToJson(frame, true));
            }
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
    }
    [Test] public void ReapplyingKoreanDoesNotDriftAndRestoresAuthoredSpacingColorAndWrapping()
    {
        TMP_Text text = Text(); text.characterSpacing = -3; text.wordSpacing = 2; text.lineSpacing = 10;
        text.color = new Color32(10, 20, 30, 255); text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        var style = UiTextStyle.SetRole(text, UiTextRole.Body);
        style.Apply("ko"); float size = text.fontSize, lines = text.lineSpacing;
        for (int i = 0; i < 12; i++) style.Apply("ko");
        Assert.That(text.fontSize, Is.EqualTo(size)); Assert.That(text.lineSpacing, Is.EqualTo(lines));
        Assert.That(text.color, Is.EqualTo(Color.white));
        Assert.That(text.fontSharedMaterial.GetFloat(ShaderUtilities.ID_OutlineWidth), Is.GreaterThan(0));
        foreach (string locale in new[] { "en", "ja", "ko" })
        {
            style.Apply(locale);
            Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, locale)));
            Assert.That(text.color, Is.EqualTo(Color.white));
            Assert.That(text.horizontalAlignment, Is.EqualTo(HorizontalAlignmentOptions.Left));
        }
        Assert.That(text.fontSize, Is.EqualTo(size));
        Assert.That(text.lineSpacing, Is.EqualTo(lines));
    }
    [Test] public void RoleApplicationWorksWithLegacyFontMappingDisabled()
    {
        TMP_Text text = Text(); var style = UiTextStyle.SetRole(text, UiTextRole.Numeric);
        var manager = root.AddComponent<LocalizedFontManager>();
        var so = new SerializedObject(manager); so.FindProperty("applyMappedFontsByOriginalFont").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo();
        Select("ko"); text.font = style.AuthoredFont;
        manager.ApplyFonts(root.transform);
        Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.korean.label));
    }
    [Test] public void CenteredPromptKeepsItsSemanticAlignmentAcrossClonesAndLanguages()
    {
        TMP_Text text = Text(); text.alignment = TextAlignmentOptions.TopLeft;
        var style = UiTextStyle.SetRole(text, UiTextRole.Body);
        style.SetAlignment(TextAlignmentOptions.Midline);
        var clone = Object.Instantiate(text.gameObject, root.transform).GetComponent<TMP_Text>();
        foreach (string locale in new[] { "ko", "en", "ko-KR", "ja", "ko" })
        {
            clone.GetComponent<UiTextStyle>().Apply(locale);
            Assert.That(clone.horizontalAlignment,
                Is.EqualTo(HorizontalAlignmentOptions.Center), locale);
        }
    }
    [Test] public void LongDescriptionsAndStructuredRowsDoNotInheritPromptCentering()
    {
        foreach (var role in new[] { UiTextRole.Body, UiTextRole.Caption, UiTextRole.Label, UiTextRole.Numeric })
        {
            TMP_Text text = Text(); text.alignment = TextAlignmentOptions.TopLeft;
            var style = UiTextStyle.SetRole(text, role); style.Apply("ko");
            Assert.That(text.horizontalAlignment, Is.EqualTo(HorizontalAlignmentOptions.Left), role.ToString());
        }
    }
    [Test] public void ExplicitHudAlignmentIsPreserved()
    {
        TMP_Text text = Text(); text.alignment = TextAlignmentOptions.TopRight;
        var style = UiTextStyle.SetRole(text, UiTextRole.Timer);
        style.ConfigureKorean(UiTextSurface.Default, true); style.Apply("ko");
        Assert.That(text.alignment, Is.EqualTo(TextAlignmentOptions.TopRight));
    }
    [Test] public void BodyMaterialsAreSharedAndSeparateKoreanLightSurfaceAndLegacy()
    {
        var theme = UiTypographyTheme.Current; var font = theme.korean.body;
        Material a = theme.GetMaterial(font, UiTextRole.Body, "ko");
        Assert.That(a, Is.SameAs(theme.GetMaterial(font, UiTextRole.Body, "ko-KR")));
        Assert.That(a, Is.Not.SameAs(theme.GetMaterial(font, UiTextRole.Body, "en")));
        Assert.That(a.GetFloat(ShaderUtilities.ID_OutlineWidth), Is.GreaterThan(0));
        Assert.That(theme.GetMaterial(font, UiTextRole.Body, "en").GetFloat(ShaderUtilities.ID_OutlineWidth), Is.GreaterThan(0));
        Assert.That(theme.GetMaterial(font, UiTextRole.Body, "ko", UiTextSurface.Light).GetFloat(ShaderUtilities.ID_OutlineWidth), Is.Zero);
    }
    [Test] public void MixedScriptNamesAndSecondAtlasGlyphsUseMatchingMaterials()
    {
        TMP_Text text = Text(); text.text = "Player김승기日本語 똠힣 4.0초 100% ₩12,000";
        var style = UiTextStyle.SetRole(text, UiTextRole.Label); style.Apply("ko");
        text.ForceMeshUpdate(true, true);
        for (int i = 0; i < text.text.Length; i++)
        {
            var c = text.textInfo.characterInfo[i];
            Assert.That(c.character, Is.EqualTo(text.text[i]), "Missing glyph at " + i);
            if (!c.isVisible) continue;
            var material = text.textInfo.meshInfo[c.materialReferenceIndex].material;
            Assert.That(material.GetTexture(ShaderUtilities.ID_MainTex).GetInstanceID(), Is.EqualTo(c.fontAsset.atlasTextures[c.textElement.glyph.atlasIndex].GetInstanceID()));
        }
        Assert.That(text.isTextTruncated, Is.False);
    }
    [Test] public void CaptionUsesMediumAndNumericUnitsRemainTogether()
    {
        TMP_Text text = Text(); var style = UiTextStyle.SetRole(text, UiTextRole.Caption); style.Apply("ko");
        Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.korean.caption));
        text.text = "4.0초";
        UiTextStyle.SetRole(text, UiTextRole.Numeric).Apply("ko"); text.ForceMeshUpdate(true, true);
        Assert.That(text.textWrappingMode, Is.EqualTo(TextWrappingModes.NoWrap));
        Assert.That(text.textInfo.lineCount, Is.EqualTo(1));
    }
    [Test] public void DynamicStateColorsSurviveLocaleChanges()
    {
        TMP_Text text = Text(); var style = UiTextStyle.SetRole(text, UiTextRole.CombatNumeric);
        style.Apply("ko"); text.color = Color.yellow; style.Apply("ko"); style.Apply("ja");
        Assert.That(text.color, Is.EqualTo(Color.yellow));
    }
    [Test] public void KoreanUsesSolidFacesAndRestoresAuthoredGradients()
    {
        TMP_Text text = Text(); text.enableVertexGradient = true;
        var style = UiTextStyle.SetRole(text, UiTextRole.Numeric);
        style.Apply("ko"); Assert.That(text.enableVertexGradient, Is.False);
        style.Apply("en"); Assert.That(text.enableVertexGradient, Is.False);
    }
    [Test] public void LargeStatValuesKeepSeparateColumnsAcrossLanguages()
    {
        var view = Object.Instantiate(AssetDatabase.LoadAssetAtPath<SkillStat>("Assets/Scripts/Skill/SkillPage/SkillInfo/SkillStat.prefab"), root.transform);
        ((RectTransform)view.transform).sizeDelta = new Vector2(397, 120);
        var values = new[] { view.statName, view.statValue, view.statValue_Next };
        var anchors = values.Select(t => t.rectTransform.anchorMin).ToArray();
        var positions = values.Select(t => t.rectTransform.anchoredPosition).ToArray();
        view.Refresh("치명타 피해량", "999.9%", "+999.9%");
        foreach (var text in values)
        {
            text.GetComponent<UiTextStyle>().Apply("ko"); text.ForceMeshUpdate(true, true);
            Assert.That(text.isTextOverflowing, Is.False, text.name);
            Assert.That(text.isTextTruncated, Is.False, text.name);
            Assert.That(text.textBounds.size.x, Is.LessThanOrEqualTo(text.rectTransform.rect.width), text.name);
        }
        Assert.That(view.statValue_Next.rectTransform.anchorMax.y, Is.LessThanOrEqualTo(view.statValue.rectTransform.anchorMin.y));
        foreach (string locale in new[] { "en", "ja", "ko" })
        {
            foreach (var text in values) text.GetComponent<UiTextStyle>().Apply(locale);
            Assert.That(view.statName.rectTransform.anchorMax.x, Is.LessThanOrEqualTo(view.statValue.rectTransform.anchorMin.x));
            Assert.That(view.statValue_Next.rectTransform.anchorMax.y, Is.LessThanOrEqualTo(view.statValue.rectTransform.anchorMin.y));
        }
    }
    [Test] public void KoreanMinimumWidthIsSharedWithLayoutAndRestoredByClones()
    {
        var group = new GameObject("Price group", typeof(RectTransform), typeof(UnityEngine.UI.HorizontalLayoutGroup));
        group.transform.SetParent(root.transform, false);
        ((RectTransform)group.transform).sizeDelta = new Vector2(240, 100);
        TMP_Text text = Text(); text.transform.SetParent(group.transform, false);
        var style = UiTextStyle.SetRole(text, UiTextRole.Numeric);
        var serialized = new SerializedObject(style);
        serialized.FindProperty("koreanMinimumWidth").floatValue = 140; serialized.ApplyModifiedPropertiesWithoutUndo();
        Select("ko");
        for (int i = 0; i < 8; i++) style.Apply("ko");
        Assert.That(text.GetComponents<UnityEngine.UI.LayoutElement>().Length, Is.EqualTo(1));
        Assert.That(text.GetComponent<UnityEngine.UI.LayoutElement>().minWidth, Is.EqualTo(140));
        var clone = Object.Instantiate(text.gameObject, group.transform).GetComponent<TMP_Text>();
        Select("en"); clone.GetComponent<UiTextStyle>().Apply("en");
        Assert.That(clone.GetComponent<UnityEngine.UI.LayoutElement>().enabled, Is.False);
        Assert.That(clone.GetComponent<UnityEngine.UI.LayoutElement>().minWidth, Is.EqualTo(-1));
    }
    [Test] public void SingleStatValueSharesNameCenterAndReturnsAfterUpgradePreview()
    {
        Select("ko");
        var view = Object.Instantiate(AssetDatabase.LoadAssetAtPath<SkillStat>("Assets/Scripts/Skill/SkillPage/SkillInfo/SkillStat.prefab"), root.transform);
        ((RectTransform)view.transform).sizeDelta = new Vector2(397, 120);
        foreach (string next in new[] { null, "+25", null })
        {
            view.Refresh("피해량", "143", next);
            foreach (var text in new[] { view.statName, view.statValue, view.statValue_Next })
            { text.GetComponent<UiTextStyle>().Apply("ko"); text.ForceMeshUpdate(true, true); }
            float nameY = view.transform.InverseTransformPoint(view.statName.transform.TransformPoint(view.statName.textBounds.center)).y;
            float valueY = view.transform.InverseTransformPoint(view.statValue.transform.TransformPoint(view.statValue.textBounds.center)).y;
            if (next == null) Assert.That(valueY, Is.EqualTo(nameY).Within(.1f));
            else Assert.That(valueY, Is.GreaterThan(nameY));
            Assert.That(view.statValue_Next.gameObject.activeSelf, Is.EqualTo(next != null));
        }
    }
    [Test] public void CompactIconPriceFitsButtonAndCloneRestoresLegacyLayout()
    {
        Select("en");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/Prefabs/Prefabs_Component_Buttons/Button01_85_BtnIconText_Blue.prefab");
        var button = Object.Instantiate(prefab, root.transform);
        ((RectTransform)button.transform).sizeDelta = new Vector2(146.28f, 70);
        TMP_Text text = button.GetComponentInChildren<TMP_Text>(); text.text = "x300";
        var style = text.GetComponent<UiTextStyle>(); var settings = new SerializedObject(style);
        settings.FindProperty("koreanInlineIconSize").floatValue = 28;
        settings.FindProperty("koreanPointSize").floatValue = 26;
        settings.FindProperty("koreanMinimumWidth").floatValue = 0;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var layout = button.GetComponentInChildren<UnityEngine.UI.HorizontalLayoutGroup>();
        style.Apply("ko"); Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate(true, true);
        Assert.That(layout.enabled, Is.False); Assert.That(text.isTextOverflowing, Is.False);
        Vector3 left = button.transform.InverseTransformPoint(text.transform.TransformPoint(text.textBounds.min));
        Vector3 right = button.transform.InverseTransformPoint(text.transform.TransformPoint(text.textBounds.max));
        Assert.That(left.x, Is.GreaterThan(-73.14f)); Assert.That(right.x, Is.LessThan(73.14f));
        var clone = Object.Instantiate(button, root.transform);
        clone.GetComponentInChildren<UiTextStyle>().Apply("ja");
        Assert.That(clone.GetComponentInChildren<UnityEngine.UI.HorizontalLayoutGroup>().enabled, Is.True);
        style.Apply("en"); Assert.That(layout.enabled, Is.True);
    }
    [TestCase("ko", 200, 214, 15, 0)]
    [TestCase("en", 200, 214, 15, 0)]
    [TestCase("ja", 200, 214, 15, 0)]
    [TestCase("ko", 190, 190, 31.3f, 19)]
    [TestCase("en", 190, 190, 31.3f, 19)]
    [TestCase("ja", 190, 190, 31.3f, 19)]
    public void RewardCountsStayInsideAdjacentCardsAfterDeferredGridSizing(string code, float width, float height, float horizontalGap, float verticalGap)
    {
        Select(code);
        var gridObject = new GameObject("Reward grid", typeof(RectTransform), typeof(UnityEngine.UI.GridLayoutGroup));
        gridObject.transform.SetParent(root.transform, false);
        ((RectTransform)gridObject.transform).sizeDelta = new Vector2(width * 3 + horizontalGap * 2, height * 2 + verticalGap);
        var grid = gridObject.GetComponent<UnityEngine.UI.GridLayoutGroup>();
        grid.cellSize = new Vector2(width, height); grid.spacing = new Vector2(horizontalGap, verticalGap);
        grid.constraint = UnityEngine.UI.GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 3;
        var prefab = AssetDatabase.LoadAssetAtPath<ItemFrameData>("Assets/Scripts/Stage/Result/ItemFrame02_Basic_OffWhite.prefab");
        var gold = AssetDatabase.FindAssets("t:RewardItemData")
            .Select(g => AssetDatabase.LoadAssetAtPath<RewardItemData>(AssetDatabase.GUIDToAssetPath(g)))
            .First(t => t.ItemType == RewardItemType.Gold);
        var frames = Enumerable.Range(0, 6).Select(_ => Object.Instantiate(prefab, grid.transform)).ToArray();
        int[] counts = { 1000, 50, 9999999, 9999999, 1000, 50 };
        for (int i = 0; i < frames.Length; i++)
        { frames[i].showAnim.enabled = false; frames[i].Bind(gold, counts[i]); }
        // Counts deliberately keep the authored typeface/layout. Bind still runs before the grid sizes its cards.
        var manager = root.AddComponent<LocalizedFontManager>(); manager.ApplyFonts(grid.transform);
        Canvas.ForceUpdateCanvases();
        var visibleAreas = new System.Collections.Generic.List<Rect>();
        foreach (var frame in frames)
        {
            TMP_Text text = frame.count; text.ForceMeshUpdate(true, true);
            Assert.That(text.GetComponent<UiTextStyle>(), Is.Null);
            Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentRewardCount(text), Is.True);
            Assert.That(text.font, Is.SameAs(prefab.count.font));
            Assert.That(text.fontSharedMaterial, Is.SameAs(prefab.count.fontSharedMaterial));
            Assert.That(text.enableAutoSizing, Is.EqualTo(prefab.count.enableAutoSizing));
            Assert.That(text.fontSizeMin, Is.EqualTo(prefab.count.fontSizeMin));
            Assert.That(text.fontSizeMax, Is.EqualTo(prefab.count.fontSizeMax));
            Assert.That(text.rectTransform.anchoredPosition, Is.EqualTo(prefab.count.rectTransform.anchoredPosition));
            Assert.That(text.rectTransform.sizeDelta, Is.EqualTo(prefab.count.rectTransform.sizeDelta));
            // textBounds includes unused ascender/descender space. Containment concerns drawn glyphs plus SDF effects.
            Assert.That(ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out Bounds drawing), Is.True);
            Rect card = ((RectTransform)frame.transform).rect;
            Vector3 minimum = frame.transform.InverseTransformPoint(text.transform.TransformPoint(drawing.min));
            Vector3 maximum = frame.transform.InverseTransformPoint(text.transform.TransformPoint(drawing.max));
            Assert.That(minimum.x, Is.GreaterThanOrEqualTo(card.xMin)); Assert.That(maximum.x, Is.LessThanOrEqualTo(card.xMax));
            string geometry = text.text + " / " + text.alignment + " / size " + text.fontSize + " / rect " + text.rectTransform.rect
                + " / anchors " + text.rectTransform.anchorMin + ".." + text.rectTransform.anchorMax + " / position " + text.rectTransform.anchoredPosition
                + " / ink " + minimum + ".." + maximum;
            Assert.That(minimum.y, Is.GreaterThanOrEqualTo(card.yMin), geometry); Assert.That(maximum.y, Is.LessThanOrEqualTo(card.yMax), geometry);
            Assert.That(text.isTextOverflowing, Is.False);
            var gridMin = grid.transform.InverseTransformPoint(text.transform.TransformPoint(drawing.min));
            var gridMax = grid.transform.InverseTransformPoint(text.transform.TransformPoint(drawing.max));
            var area = Rect.MinMaxRect(gridMin.x, gridMin.y, gridMax.x, gridMax.y);
            foreach (Rect other in visibleAreas) Assert.That(area.Overlaps(other), Is.False, "Adjacent counts overlap");
            visibleAreas.Add(area);
        }
        Assert.That(frames.Select(frame => frame.count.text), Is.EqualTo(counts.Select(value => value.ToString())));
    }
    [Test] public void RuntimeMailboxStatusRemainsCenteredAfterKoreanFontReapplication()
    {
        Select("ko");
        var list = new GameObject("Mailbox content", typeof(RectTransform), typeof(UnityEngine.UI.VerticalLayoutGroup));
        list.transform.SetParent(root.transform, false); ((RectTransform)list.transform).sizeDelta = new Vector2(900, 1000);
        var controllerObject = new GameObject("Inactive mailbox"); controllerObject.SetActive(false); controllerObject.transform.SetParent(root.transform);
        var controller = controllerObject.AddComponent<MailUI>(); controller.mailListRoot = list.transform;
        controller.mailList = AssetDatabase.LoadAssetAtPath<MailList>("Assets/Scripts/UI/Mail/ListFrame03_Yellow.prefab");
        typeof(MailUI).GetMethod("ShowStatus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(controller, new object[] { "mail.empty", "No mail yet." });
        TMP_Text text = list.GetComponentInChildren<TMP_Text>();
        text.GetComponent<UiTextStyle>().Apply("ko"); Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate(true, true);
        Assert.That(text.horizontalAlignment, Is.EqualTo(HorizontalAlignmentOptions.Center));
        Assert.That(text.rectTransform.rect.width, Is.GreaterThan(800));
        Assert.That(text.textBounds.center.x, Is.EqualTo(text.rectTransform.rect.center.x).Within(1));
    }
}
#endif
