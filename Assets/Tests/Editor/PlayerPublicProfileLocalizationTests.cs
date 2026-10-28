#if UNITY_INCLUDE_TESTS
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

public sealed class PlayerPublicProfileLocalizationTests
{
    sealed class Tables : ITableProvider
    {
        public AsyncOperationHandle<T> ProvideTableAsync<T>(string tableName, Locale locale) where T : LocalizationTable =>
            Addressables.ResourceManager.CreateCompletedOperation(AssetDatabase.LoadAssetAtPath<T>(
                "Assets/_Locale/Tables/" + tableName + "_" + locale.Identifier.Code + ".asset"), null);
    }

    GameObject root;
    PlayerPublicProfilePopup view;
    ITableProvider previousProvider;
    Locale previousLocale;
    const string EnglishFont = "1b5c9a7370e424d53a1b8a999cf54a02";
    const string RuneInfoEnglishFont = "88290309780b647ca84c763887eee705";
    const string KoreanFont = "a9a5a512793ea484d842dcee76933555";
    const string JapaneseFont = "3fd3eb8cdbf7645bfac0484d16783a39";
    static TMP_FontAsset Font(string guid) => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
    static Locale LocaleAsset(string code) => AssetDatabase.LoadAssetAtPath<Locale>("Assets/_Locale/" +
        (code == "ko" ? "Korean (ko)" : code == "ja" ? "Japanese (ja)" : "English (en)") + ".asset");

    [SetUp]
    public void SetUp()
    {
        previousProvider = LocalizationSettings.StringDatabase.TableProvider;
        previousLocale = LocalizationSettings.SelectedLocale;
        LocalizationSettings.StringDatabase.TableProvider = new Tables();
        Select("en");
        root = new GameObject("Profile UI Root", typeof(RectTransform));
        var manager = root.AddComponent<LocalizedFontManager>();
        // Existing profile and rune-info font mappings on Main's UIRoot.
        var serialized = new SerializedObject(manager);
        var mappings = serialized.FindProperty("fontMappings"); mappings.arraySize = 2;
        for (int sourceIndex = 0; sourceIndex < 2; sourceIndex++)
        {
            string source = sourceIndex == 0 ? EnglishFont : RuneInfoEnglishFont;
            var mapping = mappings.GetArrayElementAtIndex(sourceIndex);
            mapping.FindPropertyRelative("sourceFont").objectReferenceValue = Font(source);
            mapping.FindPropertyRelative("defaultFont").objectReferenceValue = Font(source);
            var locales = mapping.FindPropertyRelative("localeFonts"); locales.arraySize = 3;
            string[] codes = { "en", "ko", "ja" }, fonts = { source, KoreanFont, JapaneseFont };
            for (int i = 0; i < codes.Length; i++)
            {
                locales.GetArrayElementAtIndex(i).FindPropertyRelative("localeCode").stringValue = codes[i];
                locales.GetArrayElementAtIndex(i).FindPropertyRelative("font").objectReferenceValue = Font(fonts[i]);
            }
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        view = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PlayerPublicProfilePopup>(
            "Assets/Resources/UI/PlayerPublicProfilePopup.prefab"), root.transform);
        InvokeLifecycle("OnEnable");
    }

    [TearDown]
    public void TearDown()
    {
        if (view != null) InvokeLifecycle("OnDisable");
        if (root != null) Object.DestroyImmediate(root);
        LocalizationSettings.StringDatabase.TableProvider = previousProvider;
        LocalizationSettings.SelectedLocale = previousLocale;
    }

    void InvokeLifecycle(string method) => typeof(PlayerPublicProfilePopup)
        .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, null);

    static void Select(string code)
    {
        LocalizationSettings.SelectedLocale = LocaleAsset(code);
        LocalizationSettings.InitializationOperation.WaitForCompletion();
    }

    static PlayerPublicProfileResponse Data() => new()
    {
        profile = new PublicPlayerIdentity { displayName = "Visitor", countryCode = "KR", playerLevel = 25, profileIconId = "3" },
        loadout = new PublicPlayerLoadout { status = "READY", selectedHero = new PublicSelectedHero { heroId = "hero_shuri", heroLevel = 10 },
            slots = Enumerable.Range(0, 6).Select(index => new PublicRuneSlot { slotIndex = index,
                status = index == 0 ? "EQUIPPED" : "EMPTY", runeDefinitionId = "100101", grade = 1,
                effects = new[] { new PublicRuneEffect { effectType = "AttackFlat", value = 15 } } }).ToArray() }
    };

    [Test]
    public void OpenProfileUsesStringTablesAndSemanticFontsAcrossLanguageChanges()
    {
        view.Render(Data());
        typeof(PlayerPublicProfilePopup).GetMethod("ShowRune", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(view, new object[] { Data().loadout.slots[0] });
        TMP_FontAsset numericFont = view.runeInfo.runeEffectValue_Text.font;
        foreach (string code in new[] { "en", "ko", "ja", "en" })
        {
            Select(code);
            Assert.That(view.title.text, Is.EqualTo(code == "ko" ? "플레이어 정보" : code == "ja" ? "プレイヤー情報" : "PLAYER PROFILE"));
            Assert.That(view.countryLabel.text, Is.EqualTo(code == "ko" ? "대한민국" : code == "ja" ? "韓国" : "South Korea"));
            Assert.That(view.runeSlots[1].label.text, Is.EqualTo(code == "ko" ? "비어 있음" : code == "ja" ? "空き" : "EMPTY"));
            Assert.That(view.effectsText.text, Does.Contain(code == "ko" ? "공격력" : code == "ja" ? "攻撃力" : "Attack"));
            Assert.That(view.heroRarity.text, Is.EqualTo(LocalizationSettings.StringDatabase.GetLocalizedString("Stage", "select.normal")));
            foreach (var label in new[] { view.title, view.nameLabel, view.countryLabel, view.heroName, view.effectsText, view.runeSlots[1].label })
                Assert.That(label.font, Is.SameAs(UiTypographyTheme.Current.GetFont(label.GetComponent<UiTextStyle>().Role, code)), label.name + ": " + code);
            Assert.That(view.runeInfo.runeName_Text.text, Is.EqualTo(view.runes.First(rune => rune.RuneId == "100101").RuneName));
            Assert.That(view.runeInfo.runeEffect_Text.text, Is.EqualTo(code == "ko" ? "공격력" : code == "ja" ? "攻撃力" : "Attack"));
            Assert.That(view.runeInfo.runeEffectValue_Text.text, Is.EqualTo("+15"));
            foreach (var label in new[] { view.runeInfo.runeName_Text, view.runeInfo.runeEffect_Text })
                Assert.That(label.font, Is.SameAs(UiTypographyTheme.Current.GetFont(label.GetComponent<UiTextStyle>().Role, code)), "Rune info: " + code);
            Assert.That(view.runeInfo.runeEffectValue_Text.font, Is.SameAs(numericFont), "Numeric rune value: " + code);
        }
    }

    [Test]
    public void ChangingLocaleKeepsErrorAndPendingSaveStateAndTranslatesThem()
    {
        view.Render(Data());
        typeof(PlayerPublicProfilePopup).GetMethod("SetStatus", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(view, new object[] { "profile.failed", "Could not load. Please retry." });
        typeof(PlayerPublicProfilePopup).GetMethod("SetSaved", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(view, new object[] { "profile.pending", "Changes pending save" });
        view.retryButton.gameObject.SetActive(true);
        Select("ko");
        Assert.That(view.statusLabel.gameObject.activeSelf, Is.True);
        Assert.That(view.statusLabel.text, Is.EqualTo("불러오지 못했습니다. 다시 시도해 주세요."));
        Assert.That(view.saveLabel.text, Is.EqualTo("변경 사항 저장 대기 중"));
        Assert.That(view.retryButton.gameObject.activeSelf, Is.True);
    }

    [TestCase("en")]
    [TestCase("ko")]
    [TestCase("ja")]
    public void EveryProfileTranslationExistsInEachRegisteredTable(string code)
    {
        var table = AssetDatabase.LoadAssetAtPath<StringTable>("Assets/_Locale/Tables/PublicProfile_" + code + ".asset");
        Assert.That(table, Is.Not.Null);
        Assert.That(table.SharedData.Entries.Count, Is.GreaterThanOrEqualTo(48));
        foreach (var entry in table.SharedData.Entries)
            Assert.That(table.GetEntry(entry.Id)?.LocalizedValue, Is.Not.Null.And.Not.Empty, entry.Key);
    }
}
#endif
