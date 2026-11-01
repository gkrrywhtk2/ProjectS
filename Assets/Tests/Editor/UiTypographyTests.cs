#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public sealed class UiTypographyTests
{
    GameObject root;
    Locale previousLocale;

    [SetUp]
    public void SetUp()
    {
        previousLocale = LocalizationSettings.SelectedLocale;
        root = new GameObject("Typography test", typeof(RectTransform), typeof(Canvas));
        ((RectTransform)root.transform).sizeDelta = new Vector2(1170, 2532);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(root);
        LocalizationSettings.SelectedLocale = previousLocale;
    }

    static void Select(string code)
    {
        LocalizationSettings.SelectedLocale = AssetDatabase.LoadAssetAtPath<Locale>("Assets/_Locale/" +
            (code == "ko" ? "Korean (ko)" : code == "ja" ? "Japanese (ja)" : "English (en)") + ".asset");
        LocalizationSettings.InitializationOperation.WaitForCompletion();
    }

    [Test]
    public void ClonedRolesSurviveLanguageChangesAndLegacyIgnore()
    {
        Select("ko");
        var source = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LocalizedFontIgnore));
        source.transform.SetParent(root.transform, false);
        var text = source.GetComponent<TMP_Text>();
        text.fontSize = 54;
        UiTextStyle.SetRole(text, UiTextRole.Title);
        var clone = Object.Instantiate(source, root.transform).GetComponent<TMP_Text>();
        var manager = root.AddComponent<LocalizedFontManager>();
        foreach (string code in new[] { "en", "ko", "ja", "en" })
        {
            Select(code);
            manager.ApplyFonts(root.transform);
            Assert.That(clone.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Title, code)));
            Assert.That(clone.fontSharedMaterial.GetTexture(ShaderUtilities.ID_MainTex).GetInstanceID(), Is.EqualTo(clone.font.atlasTexture.GetInstanceID()));
            Assert.That(clone.fontSharedMaterial, Is.SameAs(text.fontSharedMaterial));
            Assert.That(clone.fontSize, Is.EqualTo(code == "ko" ? 56 : code == "ja" ? 60 : 64));
        }
    }

    [Test]
    public void RewardCountsKeepAuthoredStyleAcrossBindingCloningAndLocaleChanges()
    {
        Select("en");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Stage/Result/ItemFrame02_Basic_OffWhite.prefab");
        var authored = prefab.GetComponent<ItemFrameData>().count;
        var frame = Object.Instantiate(prefab, root.transform).GetComponent<ItemFrameData>();
        var reward = AssetDatabase.LoadAssetAtPath<RewardItemData>("Assets/Scripts/Stage/Result/RewardsItem/Gold/RewardItem_Gold.asset");
        Assert.That(reward, Is.Not.Null);
        var manager = root.AddComponent<LocalizedFontManager>();
        foreach (string code in new[] { "en", "ja", "ko", "en" })
        {
            Select(code);
            frame.Bind(reward, 9999);
            frame.gameObject.SetActive(false); frame.gameObject.SetActive(true);
            var clone = Object.Instantiate(frame, root.transform);
            clone.Bind(reward, 50);
            manager.ApplyFonts(root.transform);
            foreach (var card in new[] { frame, clone })
            {
                TMP_Text text = card.count;
                Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentRewardCount(text), Is.True);
                Assert.That(text.font, Is.SameAs(authored.font));
                Assert.That(text.fontSharedMaterial, Is.SameAs(authored.fontSharedMaterial));
                Assert.That(text.characterSpacing, Is.EqualTo(authored.characterSpacing));
                Assert.That(text.enableAutoSizing, Is.EqualTo(authored.enableAutoSizing));
                Assert.That(text.fontSizeMin, Is.EqualTo(authored.fontSizeMin));
                Assert.That(text.fontSizeMax, Is.EqualTo(authored.fontSizeMax));
                Assert.That(text.rectTransform.anchorMin, Is.EqualTo(authored.rectTransform.anchorMin));
                Assert.That(text.rectTransform.anchorMax, Is.EqualTo(authored.rectTransform.anchorMax));
                Assert.That(text.rectTransform.anchoredPosition, Is.EqualTo(authored.rectTransform.anchoredPosition));
            }
            Assert.That(frame.count.text, Is.EqualTo("9999"));
            Assert.That(clone.count.text, Is.EqualTo("50"));
            Object.DestroyImmediate(clone.gameObject);
        }
    }

    [TestCase("en", "QUIT", "You will not receive rewards for this battle. Return to the lobby?", "CONFIRM", "CANCEL")]
    [TestCase("ko", "종료", "이 게임에서 아무것도 얻지 못합니다. 그래도 로비로 돌아가시겠습니까?", "확인", "취소")]
    [TestCase("ja", "終了", "このバトルの報酬は獲得できません。ロビーに戻りますか？", "確認", "キャンセル")]
    public void ActualConfirmationPrefabFitsItsTitleBodyAndButtons(string code, string title, string body, string confirm, string cancel)
    {
        Select(code);
        var view = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ConfirmUI.prefab"), root.transform);
        var panel = view.transform.Find("Popup04_TopBar");
        Check(panel.Find("Top/Text_Title").GetComponent<TMP_Text>(), title, UiTextRole.Title, code);
        Check(panel.Find("Text_Info").GetComponent<TMP_Text>(), body, UiTextRole.Body, code);
        Check(panel.Find("HorizatialLayout/Confirm/Text (TMP)").GetComponent<TMP_Text>(), confirm, UiTextRole.Action, code);
        Check(panel.Find("HorizatialLayout/Cancel/Text (TMP)").GetComponent<TMP_Text>(), cancel, UiTextRole.Action, code);
    }

    [TestCase("ko", "3회")]
    [TestCase("ko", "4.0초")]
    [TestCase("ja", "3回")]
    [TestCase("ja", "4.0秒")]
    [TestCase("en", "4.0s")]
    public void NumericSkillStatsUseTheirLocaleFaceIncludingUnits(string code, string value)
    {
        Select("en");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Skill/SkillPage/SkillInfo/SkillStat.prefab");
        var stat = Object.Instantiate(prefab, root.transform).GetComponent<SkillStat>();
        var font = stat.statValue.font;
        var material = stat.statValue.fontSharedMaterial;
        Select(code);
        stat.Refresh("Stat", value, "+" + value);
        foreach (var style in stat.GetComponentsInChildren<UiTextStyle>(true)) style.Apply(code);
        Canvas.ForceUpdateCanvases();

        var expectedFont = UiTypographyTheme.Current.GetFont(UiTextRole.Numeric, code);
        Assert.That(stat.statValue.font, Is.SameAs(expectedFont));
        foreach (TMP_Text text in new[] { stat.statValue, stat.statValue_Next })
        {
            text.ForceMeshUpdate(true, true);
            Assert.That(text.textInfo.characterCount, Is.EqualTo(text.text.Length));
            for (int i = 0; i < text.text.Length; i++)
            {
                var character = text.textInfo.characterInfo[i];
                char expected = text.text[i];
                Assert.That(character.character, Is.EqualTo(expected), "Missing glyph: " + expected);
                Assert.That(character.fontAsset, Is.SameAs(expectedFont), "Numbers and native units must use one locale face.");
                var renderedMaterial = text.textInfo.meshInfo[character.materialReferenceIndex].material;
                Assert.That(renderedMaterial.GetTexture(ShaderUtilities.ID_MainTex).GetInstanceID(),
                    Is.EqualTo(character.fontAsset.atlasTextures[character.textElement.glyph.atlasIndex].GetInstanceID()));
            }
            Assert.That(text.isTextTruncated, Is.False);
        }
    }

    [Test]
    public void UnstyledSenTextAlsoHasKoreanFallbackAndMatchingOutline()
    {
        var text = new GameObject("Legacy Sen", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        text.transform.SetParent(root.transform, false);
        text.rectTransform.sizeDelta = new Vector2(600, 100);
        text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath("1b5c9a7370e424d53a1b8a999cf54a02"));
        text.text = "한글 3회 4.0초";
        text.ForceMeshUpdate(true, true);
        Assert.That(TMP_Settings.matchMaterialPreset, Is.True);
        for (int i = 0; i < text.text.Length; i++)
            Assert.That(text.textInfo.characterInfo[i].character, Is.EqualTo(text.text[i]));
    }

    [TestCase("en", "SHURIKEN", "Throws a shuriken that bounces off walls and damages enemies.")]
    [TestCase("ko", "수리검", "벽에 튕기며 적을 공격하는 수리검을 던집니다.")]
    [TestCase("ja", "手裏剣", "壁に跳ね返りながら敵を攻撃する手裏剣を投げます。")]
    public void SkillChoiceSeparatesTitleAndDescriptionWithoutClipping(string code, string title, string description)
    {
        Select(code);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/UI/SelectEvent/RandomSkillFrame.prefab");
        var view = Object.Instantiate(prefab, root.transform).GetComponent<RandomSkillFrame>();
        Check(view.title, title, UiTextRole.SectionTitle, code);
        Check(view.desc, description, UiTextRole.Body, code);
        if (code == "ko")
        {
            Assert.That(view.title.font, Is.SameAs(view.desc.font));
            Assert.That(view.title.fontSharedMaterial, Is.Not.SameAs(view.desc.fontSharedMaterial));
        }
        else Assert.That(view.title.font, Is.Not.SameAs(view.desc.font));
        Assert.That(view.count_text.GetComponent<UiTextStyle>().Role, Is.EqualTo(UiTextRole.Numeric));
    }

    [TestCase("en")]
    [TestCase("ko")]
    [TestCase("ja")]
    public void CompactNavigationLabelFitsOnOneLine(string code)
    {
        Select(code);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/Prefabs/Prefabs_DemoScene_Panels/Hero_Home.prefab");
        var view = Object.Instantiate(prefab, root.transform);
        var text = view.transform.Find("BottomMenu/Inventory/Text_Inventory").GetComponent<TMP_Text>();
        Check(text, "Inventory", UiTextRole.Label, code);
        Assert.That(text.textInfo.lineCount, Is.EqualTo(1));
    }

    [TestCase("en")]
    [TestCase("ko")]
    [TestCase("ja")]
    public void PlayerNamesSupportMixedScriptsWithoutMissingGlyphs(string code)
    {
        var font = UiTypographyTheme.Current.GetFont(UiTextRole.Label, code);
        Assert.That(font.HasCharacters("Player김승기日本語", out uint[] missing, true, true), Is.True,
            "Missing glyphs: " + string.Join(",", missing ?? System.Array.Empty<uint>()));
    }

    static void Check(TMP_Text text, string value, UiTextRole role, string code)
    {
        text.text = value;
        text.GetComponent<UiTextStyle>().Apply(code);
        Canvas.ForceUpdateCanvases();
        text.ForceMeshUpdate(true, true);
        Assert.That(text.GetComponent<UiTextStyle>().Role, Is.EqualTo(role));
        Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(role, code)));
        Assert.That(text.font.HasCharacters(value, out uint[] missing, true, true), Is.True,
            text.name + " missing glyphs: " + string.Join(",", missing ?? System.Array.Empty<uint>()));
        Assert.That(text.isTextOverflowing, Is.False, text.name + ": " + code);
        Assert.That(text.isTextTruncated, Is.False, text.name + ": " + code);
    }
}
#endif
