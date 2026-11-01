#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;

public sealed class DamageTextRefactorTests
{
    public const string WorldPrefab = "Assets/Prefabs/UI/DamageFont_Root.prefab";
    public const string HpPrefab = "Assets/Scripts/UI/BoxDamage/BoxDamageText.prefab";
    readonly List<UnityEngine.Object> created = new();
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    [TearDown] public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
        created.Clear();
    }

    TMP_Text Text()
    {
        var go = new GameObject("Damage formatter", typeof(RectTransform));
        go.SetActive(false); created.Add(go);
        return go.AddComponent<TextMeshPro>();
    }

    [TestCase(0, false, "0")]
    [TestCase(1, false, "1")]
    [TestCase(123456789, false, "123456789")]
    [TestCase(int.MaxValue, false, "2147483647")]
    [TestCase(int.MinValue, false, "-2147483648")]
    [TestCase(0, true, "-0")]
    [TestCase(123456789, true, "-123456789")]
    public void IntegerFormattingKeepsExactDigitsAndHpLossPrefix(int value, bool prefix, string expected)
    {
        TMP_Text text = Text();
        DamageNumberFormatter.SetValue(text, value, new char[DamageNumberFormatter.BufferSize], prefix);
        Assert.That(text.text, Is.EqualTo(expected));
    }

    [TestCase("ko-KR")]
    [TestCase("en-US")]
    [TestCase("ja-JP")]
    [TestCase("ar-SA")]
    public void DamageDigitsDoNotDependOnCurrentCulture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            TMP_Text text = Text();
            DamageNumberFormatter.SetValue(text, 987654321, new char[DamageNumberFormatter.BufferSize], true);
            Assert.That(text.text, Is.EqualTo("-987654321"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Test]
    public void ReusedDigitBufferHasNoManagedAllocationsWithAWorkingAllocationRecorder()
    {
        var buffer = new char[DamageNumberFormatter.BufferSize];
        for (int i = 0; i < 1000; i++) DamageNumberFormatter.WriteValue(123456789 + i, buffer);
        Assert.That((TestDelegate)(() => GC.KeepAlive(new byte[128])),
            new UnityEngine.TestTools.Constraints.AllocatingGCMemoryConstraint(), "Verify that this recorder detects a known allocation.");
        Assert.That((TestDelegate)(() => {
            for (int i = 0; i < 1000; i++) DamageNumberFormatter.WriteValue(123456789 + i, buffer);
        }), new NUnit.Framework.Constraints.NotConstraint(new UnityEngine.TestTools.Constraints.AllocatingGCMemoryConstraint()));
    }

    [TestCase(WorldPrefab)]
    [TestCase(HpPrefab)]
    public void RealDamagePrefabsDeclareTheFixedPresentationWithoutLocaleListeners(string path)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        TMP_Text text = prefab.GetComponentInChildren<TMP_Text>(true);
        Assert.That(text.font, Is.Not.Null);
        Assert.That(text.fontSharedMaterial, Is.Not.Null);
        Assert.That(text.GetComponent<UiTextStyle>(), Is.Null);
        Assert.That(text.GetComponent<LocalizedFontIgnore>(), Is.Not.Null);
        Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentDamage(text), Is.True);
        Assert.That(prefab.GetComponentsInChildren<UnityEngine.Localization.Components.LocalizeStringEvent>(true), Is.Empty);
        foreach (char digit in "0123456789-") Assert.That(text.font.HasCharacter(digit, false, false), Is.True, digit.ToString());
    }

    [TestCase(WorldPrefab, "ko")]
    [TestCase(WorldPrefab, "en")]
    [TestCase(WorldPrefab, "ja")]
    [TestCase(HpPrefab, "ko")]
    [TestCase(HpPrefab, "en")]
    [TestCase(HpPrefab, "ja")]
    public void LegacyFontMappingCannotChangeDamagePresentation(string path, string locale)
    {
        var previous = LocalizationSettings.SelectedLocale;
        var root = new GameObject("Damage font owner"); root.SetActive(false); created.Add(root);
        var manager = root.AddComponent<LocalizedFontManager>();
        var copy = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), root.transform);
        TMP_Text text = copy.GetComponentInChildren<TMP_Text>(true);
        var font = text.font; var material = text.fontSharedMaterial; float size = text.fontSize;
        // A real mapping would replace this face if the explicit marker were ignored.
        var mappingType = typeof(LocalizedFontManager).GetNestedType("LocalizedFontMapping", BindingFlags.NonPublic);
        object mapping = Activator.CreateInstance(mappingType, true);
        mappingType.GetField("sourceFont", Private).SetValue(mapping, font);
        mappingType.GetField("defaultFont", Private).SetValue(mapping, UiTypographyTheme.Current.english.body);
        var mappings = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(mappingType));
        mappings.Add(mapping);
        typeof(LocalizedFontManager).GetField("fontMappings", Private).SetValue(manager, mappings);
        try
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            manager.ApplyFonts(copy.transform);
            Assert.That(text.font, Is.SameAs(font));
            Assert.That(text.fontSharedMaterial, Is.SameAs(material));
            Assert.That(text.fontSize, Is.EqualTo(size));
        }
        finally { LocalizationSettings.SelectedLocale = previous; }
    }

    [TestCase(.49f, "0")]
    [TestCase(.5f, "0")]
    [TestCase(1.5f, "2")]
    [TestCase(2.5f, "2")]
    [TestCase(9999999f, "9999999")]
    public void MonsterDamageRetainsItsExistingRounding(float damage, string expected)
    {
        TMP_Text text = Text();
        var owner = text.gameObject.AddComponent<DamageText>();
        typeof(DamageText).GetField("value_Text", Private).SetValue(owner, text);
        owner.InitText(damage);
        Assert.That(text.text, Is.EqualTo(expected));
    }
}
#endif
