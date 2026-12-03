#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine.UI;

public sealed class MultilingualTypographyTests
{
    GameObject root;
    UnityEngine.Localization.Locale previous;
    [SetUp] public void SetUp()
    {
        previous = LocalizationSettings.SelectedLocale;
        root = new GameObject("Locale typography", typeof(RectTransform), typeof(Canvas));
        ((RectTransform)root.transform).sizeDelta = new Vector2(1170, 2532);
    }
    [TearDown] public void TearDown()
    { Object.DestroyImmediate(root); LocalizationSettings.SelectedLocale = previous; }

    [TestCase("en")]
    [TestCase("ja")]
    public void MobileShaderReallyEnablesOutlineAndLightSurfaceDisablesIt(string locale)
    {
        var theme = UiTypographyTheme.Current;
        var font = theme.GetFont(UiTextRole.Body, locale);
        var material = theme.GetMaterial(font, UiTextRole.Body, locale);
        Assert.That(material.IsKeywordEnabled("OUTLINE_ON"), Is.True);
        Assert.That(material.GetFloat(ShaderUtilities.ID_OutlineWidth), Is.GreaterThan(0));
        Assert.That(material.GetTexture(ShaderUtilities.ID_MainTex).GetInstanceID(), Is.EqualTo(font.atlasTexture.GetInstanceID()));
        Assert.That(material, Is.SameAs(theme.GetMaterial(font, UiTextRole.Body, locale + "-XX")));
        Assert.That(material, Is.Not.SameAs(theme.GetMaterial(font, UiTextRole.Body, locale == "en" ? "ja" : "en")));
        Assert.That(theme.GetMaterial(font, UiTextRole.Body, locale, UiTextSurface.Light).IsKeywordEnabled("OUTLINE_ON"), Is.False);
    }

    [TestCase("ko")]
    [TestCase("en")]
    [TestCase("ja")]
    public void RealRuneFusionLabelFitsItsTextAreaAndPhysicalButtonAfterLocaleRoundTrips(string locale)
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var source = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Button>(true))
                .Single(b => ProjectSKoreanTypographyValidation.PathOf(b.transform) == "UIRoot/Canvas/Hero_HomeAndRune/RunePage/Bottom/Topbar/Button_Fusion");
            root.SetActive(false);
            var copy = Object.Instantiate(source.gameObject, root.transform, false);
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)) behaviour.enabled = false;
            copy.SetActive(true); root.SetActive(true);
            var label = copy.GetComponentInChildren<TMP_Text>(true);
            foreach (string code in new[] { locale, "ko", locale })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                ProjectSKoreanTypographyValidation.Localize(copy, code);
                label.GetComponent<UiTextStyle>().Apply(code);
                Canvas.ForceUpdateCanvases(); label.ForceMeshUpdate(true, true);
                Assert.That(label.isTextOverflowing || label.isTextTruncated, Is.False, code);
                Assert.That(ProjectSKoreanTypographyValidation.TryDrawingBounds(label, out var ink), Is.True);
                Assert.That(ProjectSKoreanTypographyValidation.Outside(ink, label.rectTransform.rect), Is.False, "Text area: " + code);
                Assert.That(ProjectSKoreanTypographyValidation.TryControlBounds(label, ink, out var control, out var controlInk), Is.True);
                Assert.That(ProjectSKoreanTypographyValidation.Outside(controlInk, control.rect), Is.False, "Physical button: " + code);
                Assert.That(label.textInfo.lineCount, Is.EqualTo(code == "en" ? 2 : 1));
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [TestCase("ko")]
    [TestCase("en")]
    [TestCase("ja")]
    public void RuneFusionMaximumGoldCostFitsItsLabelAndButton(string locale)
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var page = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<RuneFusionPage>(true)).Single();
            root.SetActive(false);
            var copy = Object.Instantiate(page.fusionButton.gameObject, root.transform, false);
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)) behaviour.enabled = false;
            copy.SetActive(true); root.SetActive(true);
            var label = copy.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "Text_Cost");
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            label.GetComponent<UiTextStyle>().Apply(locale);
            label.text = "100,000,000";
            Canvas.ForceUpdateCanvases(); label.ForceMeshUpdate(true, true);
            Assert.That(label.isTextOverflowing || label.isTextTruncated, Is.False, locale);
            Assert.That(ProjectSKoreanTypographyValidation.TryDrawingBounds(label, out var ink), Is.True, locale);
            Assert.That(ProjectSKoreanTypographyValidation.Outside(ink, label.rectTransform.rect), Is.False, "Text area: " + locale);
            Assert.That(ProjectSKoreanTypographyValidation.TryControlBounds(label, ink, out var button, out var buttonInk), Is.True, locale);
            Assert.That(ProjectSKoreanTypographyValidation.Outside(buttonInk, button.rect), Is.False, "Button: " + locale);
            var icon = (RectTransform)label.transform.parent.Find("Icon");
            Assert.That(icon, Is.Not.Null, locale);
            var iconCorners = new Vector3[4];
            icon.GetWorldCorners(iconCorners);
            float iconRight = button.InverseTransformPoint(iconCorners[2]).x;
            float inkLeft = button.InverseTransformPoint(label.transform.TransformPoint(ink.min)).x;
            Assert.That(inkLeft, Is.GreaterThanOrEqualTo(iconRight), "Gold icon: " + locale);
            Assert.That(label.textInfo.lineCount, Is.EqualTo(1), locale);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [TestCase("ko")]
    [TestCase("en")]
    [TestCase("ja")]
    public void RealFusionResultFitsEveryAuthoredRuneAndGrade(string locale)
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var source = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<RuneFusion_ResultPage>(true)).Single();
            root.SetActive(false);
            var copy = Object.Instantiate(source.gameObject, root.transform, false);
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)) behaviour.enabled = false;
            copy.SetActive(true); root.SetActive(true);
            var view = copy.GetComponent<RuneFusion_ResultPage>();
            var data = AssetDatabase.FindAssets("t:RuneData").Select(g => AssetDatabase.LoadAssetAtPath<RuneData>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
            Assert.That(data.Length, Is.GreaterThan(0));
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            foreach (var rune in data)
            {
                view.Open(rune, null);
                ProjectSKoreanTypographyValidation.Localize(copy, locale);
                foreach (var style in copy.GetComponentsInChildren<UiTextStyle>(true)) style.Apply(locale);
                Canvas.ForceUpdateCanvases();
                foreach (var text in copy.GetComponentsInChildren<TMP_Text>())
                {
                    text.ForceMeshUpdate(true, true);
                    Assert.That(text.isTextOverflowing || text.isTextTruncated, Is.False, locale + "/" + rune.name + "/" + text.name);
                    if (ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out var ink))
                        Assert.That(ProjectSKoreanTypographyValidation.Outside(ink, text.rectTransform.rect), Is.False, locale + "/" + rune.name + "/" + text.name);
                }
                var parent = (RectTransform)view.rankLabel_Text.transform.parent;
                Assert.That(parent.rect.width, Is.GreaterThanOrEqualTo(view.rankLabel_Text.rectTransform.rect.width));
                var nameArea = view.runeDescName.rectTransform; var valueArea = view.runeDescValue.rectTransform;
                Assert.That(nameArea.anchorMax.x, Is.LessThanOrEqualTo(valueArea.anchorMin.x));
                ProjectSKoreanTypographyValidation.TryDrawingBounds(view.runeDescName, out var nameInk);
                ProjectSKoreanTypographyValidation.TryDrawingBounds(view.runeDescValue, out var valueInk);
                float nameY = nameArea.parent.InverseTransformPoint(nameArea.TransformPoint(nameInk.center)).y;
                float valueY = valueArea.parent.InverseTransformPoint(valueArea.TransformPoint(valueInk.center)).y;
                Assert.That(Mathf.Abs(nameY - valueY), Is.LessThan(4), "Effect name/value vertical alignment: " + rune.name);
                Assert.That(view.rankLabel_Text.textInfo.lineCount, Is.EqualTo(1), locale + "/" + rune.name);
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [TestCase("en", "9,999,999", "Sen-Bold SDF")]
    [TestCase("ja", "999.9% 4.0秒 3回", "NotoSansJP-Bold SDF")]
    public void NumericClonesUseNativeFaceAndReturnToTheApprovedKoreanState(string locale, string value, string expected)
    {
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("ko");
        var text = new GameObject("Amount", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        text.transform.SetParent(root.transform, false); text.rectTransform.sizeDelta = new Vector2(850, 160);
        text.fontSize = 40; text.enableAutoSizing = false;
        var style = UiTextStyle.SetRole(text, UiTextRole.Numeric); style.Apply("ko");
        var beforeSize = text.fontSize; var beforeRect = text.rectTransform.sizeDelta;
        var clone = Object.Instantiate(text.gameObject, root.transform).GetComponent<TMP_Text>();
        var cloneStyle = clone.GetComponent<UiTextStyle>();
        for (int run = 0; run < 4; run++)
        {
            clone.text = value; cloneStyle.Apply(locale); clone.ForceMeshUpdate(true, true);
            Assert.That(clone.font.name, Is.EqualTo(expected));
            Assert.That(clone.isTextOverflowing, Is.False);
            foreach (var ch in clone.textInfo.characterInfo.Take(clone.textInfo.characterCount).Where(c => !char.IsWhiteSpace(c.character)))
                Assert.That(ch.fontAsset, Is.SameAs(clone.font));
            cloneStyle.Apply("ko");
            Assert.That(clone.font, Is.SameAs(UiTypographyTheme.Current.korean.label));
            Assert.That(clone.fontSize, Is.EqualTo(beforeSize));
            Assert.That(clone.rectTransform.sizeDelta, Is.EqualTo(beforeRect));
        }
    }

    [TestCase("en", "Critical Damage Increase")]
    [TestCase("en", "Penetration")]
    [TestCase("ja", "クリティカルダメージ増加")]
    public void RealStatRowKeepsItsNameCurrentAndDeltaInSeparateRegions(string locale, string name)
    {
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
        var row = Object.Instantiate(AssetDatabase.LoadAssetAtPath<SkillStat>("Assets/Scripts/Skill/SkillPage/SkillInfo/SkillStat.prefab"), root.transform);
        ((RectTransform)row.transform).sizeDelta = new Vector2(397, 120);
        foreach (string delta in new[] { "+999.9%", null, "+999.9%" })
        {
            row.Refresh(name, "999.9%", delta);
            foreach (var text in new[] { row.statName, row.statValue, row.statValue_Next })
            {
                if (!text.gameObject.activeSelf) continue;
                text.GetComponent<UiTextStyle>().Apply(locale); text.ForceMeshUpdate(true, true);
                Assert.That(text.isTextOverflowing, Is.False, text.name);
                Assert.That(text.isTextTruncated, Is.False, text.name);
            }
            Assert.That(row.statValue_Next.gameObject.activeSelf, Is.EqualTo(delta != null));
            if (name == "Penetration") Assert.That(row.statName.textInfo.lineCount, Is.EqualTo(1), "A short stat name must not break inside an English word.");
            Assert.That(row.statName.rectTransform.anchorMax.x, Is.LessThanOrEqualTo(row.statValue.rectTransform.anchorMin.x));
            if (delta != null) Assert.That(row.statValue_Next.rectTransform.anchorMax.y, Is.LessThanOrEqualTo(row.statValue.rectTransform.anchorMin.y));
        }
    }

    [Test] public void BootstrapCopyUsesRealTableKeys()
    {
        var text = new GameObject("Bootstrap status", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        text.transform.SetParent(root.transform, false); text.rectTransform.sizeDelta = new Vector2(900, 200);
        UiTextStyle.SetRole(text, UiTextRole.Body);
        SystemUiLocalizedLabel.Bind(text, "system.loading.server");
        foreach (string code in new[] { "ko", "en", "ja", "ko" })
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
            text.GetComponent<SystemUiLocalizedLabel>().Refresh();
            string tableValue = LocalizationSettings.StringDatabase.GetTable(SystemUiCopy.Table).GetEntry("system.loading.server").LocalizedValue;
            Assert.That(text.text, Is.EqualTo(tableValue));
            Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, code)));
        }
        SystemUiLocalizedLabel.SetRaw(text, "Server-supplied message");
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("ja");
        Assert.That(text.text, Is.EqualTo("Server-supplied message"));
    }

    [Test] public void BuilderKeepsGuidsProfilesAndFallbacksAndPrewarmsEveryTranslation()
    {
        var theme = UiTypographyTheme.Current;
        string before = JsonUtility.ToJson(theme);
        var fonts = new[] { theme.english.title, theme.english.body, theme.english.caption,
            theme.japanese.title, theme.japanese.body, theme.japanese.caption };
        var guids = fonts.Select(f => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(f))).ToArray();
        ProjectSTypographyFontBuilder.PrepareInternational(theme);
        ProjectSTypographyFontBuilder.PrepareInternational(theme);
        Assert.That(JsonUtility.ToJson(theme), Is.EqualTo(before));
        Assert.That(fonts.Select(f => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(f))), Is.EqualTo(guids));
        foreach (var font in fonts)
        {
            Assert.That(font.boldStyle, Is.Zero); Assert.That(font.boldSpacing, Is.Zero);
            Assert.That(font.fontWeightTable[7].regularTypeface, Is.Not.Null);
        }
        foreach (string code in new[] { "en", "ja" })
        {
            var characters = new HashSet<char>();
            foreach (string path in Directory.GetFiles("Assets/_Locale/Tables", "*_" + code + ".asset"))
            {
                string table = Regex.Replace(File.ReadAllText(path), @"\\u([0-9a-fA-F]{4})", m => ((char)System.Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
                foreach (Match entry in Regex.Matches(table, @"m_Localized: ([^\n]+)"))
                    foreach (char ch in entry.Groups[1].Value) if (!char.IsControl(ch) && !char.IsSurrogate(ch)) characters.Add(ch);
            }
            foreach (var font in fonts.Where(f => code == "en" ? f.name.StartsWith("Sen") : f.name.StartsWith("NotoSansJP")))
                foreach (char ch in characters) Assert.That(font.HasCharacter(ch, false, true), Is.True, font.name + " U+" + ((int)ch).ToString("X4"));
        }
        AllChosenFontFallbackChainsAreAcyclic();
    }

    [TestCase("en", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!@#$%&*()+=[]{}:;,.?/")]
    [TestCase("ja", "日本語攻撃力防御体回復上昇強化追加時間秒最大獲得経験値報酬数量購入合成費用一覧選択更新確認終了設定変更成功失敗能力装備英雄冒険電炎水風地空森")]
    public void AdditionalAtlasesKeepTheLocaleMaterialAndUseTheirOwnTexture(string code, string sample)
    {
        var source = UiTypographyTheme.Current.GetFont(UiTextRole.Body, code);
        var font = Object.Instantiate(source);
        var baseMaterial = new Material(source.material);
        var atlas = new Texture2D(256, 256, TextureFormat.Alpha8, false);
        var serialized = new SerializedObject(font);
        serialized.FindProperty("m_AtlasWidth").intValue = 256;
        serialized.FindProperty("m_AtlasHeight").intValue = 256;
        var textures = serialized.FindProperty("m_AtlasTextures"); textures.arraySize = 1;
        textures.GetArrayElementAtIndex(0).objectReferenceValue = atlas;
        serialized.FindProperty("m_Material").objectReferenceValue = baseMaterial;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Material preset = null;
        try
        {
            font.ClearFontAssetData();
            font.TryAddCharacters(sample, out _);
            Assert.That(font.atlasTextures.Count(t => t != null), Is.GreaterThan(1));
            var text = new GameObject("Multi atlas", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
            text.transform.SetParent(root.transform, false); text.rectTransform.sizeDelta = new Vector2(1100, 1000);
            text.font = font; text.fontSize = 36;
            preset = new Material(UiTypographyTheme.Current.GetMaterial(source, UiTextRole.Body, code));
            preset.mainTexture = font.atlasTexture; text.fontSharedMaterial = preset;
            text.text = sample; text.ForceMeshUpdate(true, true);
            foreach (var ch in text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(c => c.isVisible))
            {
                Assert.That(ch.fontAsset, Is.SameAs(font));
                var material = text.textInfo.meshInfo[ch.materialReferenceIndex].material;
                Assert.That(material.mainTexture, Is.SameAs(font.atlasTextures[ch.textElement.glyph.atlasIndex]));
                Assert.That(material.IsKeywordEnabled("OUTLINE_ON"), Is.True);
                Assert.That(material.GetFloat(ShaderUtilities.ID_OutlineWidth), Is.EqualTo(preset.GetFloat(ShaderUtilities.ID_OutlineWidth)));
            }
        }
        finally
        {
            // These are transient test clones; production assets/atlases are never cleared.
            foreach (var texture in font.atlasTextures.Where(t => t != null).Distinct()) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(preset); Object.DestroyImmediate(baseMaterial); Object.DestroyImmediate(font);
        }
    }

    [Test] public void UnityBuildPreflightProtectsPrewarmedGlyphsAndTmpAsianRulesAreConnected()
    {
        ProjectSTypographyFontBuilder.PrepareInternational(UiTypographyTheme.Current);
        Assert.That(ProjectSGlobalTypographyAudit.VerifyPreparedFonts(), Is.Empty);
        var font = UiTypographyTheme.Current.english.body;
        var serialized = new SerializedObject(font);
        try
        {
            serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = true; serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(ProjectSGlobalTypographyAudit.VerifyPreparedFonts().Any(e => e.Contains("discard prewarmed")), Is.True);
        }
        finally
        {
            serialized.Update(); serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssetIfDirty(font);
        }
        Assert.That(TMP_Settings.matchMaterialPreset, Is.True);
        Assert.That(TMP_Settings.warningsDisabled, Is.False);
        foreach (char opening in "（「『") Assert.That(TMP_Settings.leadingCharacters.text, Does.Contain(opening.ToString()));
        foreach (char closing in "、。）」』") Assert.That(TMP_Settings.followingCharacters.text, Does.Contain(closing.ToString()));
    }

    [Test] public void JapaneseTmpLineBreakingKeepsOpeningAndClosingPunctuationTogether()
    {
        var text = new GameObject("Japanese wrapping", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        text.transform.SetParent(root.transform, false); text.rectTransform.sizeDelta = new Vector2(270, 1000);
        text.text = "攻撃すると（周囲の敵にダメージを与えます）。「追加効果」を確認してください。";
        UiTextStyle.SetRole(text, UiTextRole.Body).Apply("ja"); text.ForceMeshUpdate(true, true);
        foreach (var line in text.textInfo.lineInfo.Take(text.textInfo.lineCount))
        {
            char first = text.textInfo.characterInfo[line.firstVisibleCharacterIndex].character;
            char last = text.textInfo.characterInfo[line.lastVisibleCharacterIndex].character;
            Assert.That("、。）」』", Does.Not.Contain(first.ToString()));
            Assert.That("（「『", Does.Not.Contain(last.ToString()));
        }
        Assert.That(text.isTextOverflowing, Is.False);
    }

    [Test] public void UnityPseudoLocaleExpandsCopyWhilePreservingItsRichTextSyntax()
    {
        var pseudo = UnityEngine.Localization.Pseudo.PseudoLocale.CreatePseudoLocale();
        try
        {
            // PreserveTags can protect format slots in an editor-only template preview.
            // Production Localization formats the actual values before applying its pseudo locale.
            pseudo.Methods.Insert(0, new UnityEngine.Localization.Pseudo.PreserveTags { Opening = '{', Closing = '}' });
            const string source = "Damage <nobr>{0:0.0}%</nobr>";
            string expanded = pseudo.GetPseudoString(source);
            Assert.That(expanded.Length, Is.GreaterThan(source.Length));
            Assert.That(expanded, Does.Contain("<nobr>")); Assert.That(expanded, Does.Contain("</nobr>"));
            Assert.That(expanded, Does.Contain("{0:0.0}"));
        }
        finally { Object.DestroyImmediate(pseudo); }
    }

    [Test] public void AllChosenFontFallbackChainsAreAcyclic()
    {
        var theme = UiTypographyTheme.Current;
        foreach (var set in new[] { theme.korean, theme.english, theme.japanese })
            foreach (var font in new[] { set.title, set.body, set.label, set.caption }.Where(f => f != null)) Visit(font, new HashSet<TMP_FontAsset>());
    }
    static void Visit(TMP_FontAsset font, HashSet<TMP_FontAsset> chain)
    {
        Assert.That(chain.Add(font), Is.True, "Fallback cycle at " + font.name);
        foreach (var child in font.fallbackFontAssetTable.Where(f => f != null)) Visit(child, chain);
        chain.Remove(font);
    }
}
#endif
