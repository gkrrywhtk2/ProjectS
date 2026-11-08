#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class ShopLocalizationTests
{
    Locale previousLocale;
    GameObject scratch;
    Scene scene;
    bool openedScene;
    Dailydeals lifecycleDeal;

    [SetUp]
    public void SetUp()
    {
        previousLocale = LocalizationSettings.SelectedLocale;
        scene = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        openedScene = !scene.isLoaded;
        if (openedScene) scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        scratch = new GameObject("Shop localization test", typeof(RectTransform), typeof(Canvas));
        ((RectTransform)scratch.transform).sizeDelta = new Vector2(1170, 2532);
    }

    [TearDown]
    public void TearDown()
    {
        if (lifecycleDeal != null) Lifecycle(lifecycleDeal, "OnDisable");
        Object.DestroyImmediate(scratch);
        LocalizationSettings.SelectedLocale = previousLocale;
        if (openedScene) EditorSceneManager.CloseScene(scene, true);
    }

    Transform CanvasRoot => scene.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas");

    static void Select(string code)
    {
        LocalizationSettings.SelectedLocale = AssetDatabase.LoadAssetAtPath<Locale>("Assets/_Locale/" +
            (code == "ko" ? "Korean (ko)" : code == "ja" ? "Japanese (ja)" : "English (en)") + ".asset");
        LocalizationSettings.InitializationOperation.WaitForCompletion();
        LocalizationSettings.StringDatabase.GetTableAsync("Shop").WaitForCompletion();
        LocalizationSettings.StringDatabase.GetTableAsync("Reward").WaitForCompletion();
    }

    [Test]
    public void DisplayedShopCopyAndBothBoxCoversHavePersistentBindings()
    {
        Transform shop = CanvasRoot.Find("Shop");
        foreach (TMP_Text text in shop.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!VisibleBelow(text.transform, shop) || text.transform.parent.name == "BorderFrame_Oval46_Timer") continue;
            var currencyCard = text.GetComponentInParent<ShopCurrencyProductView>(true);
            // Store currency strings and availability are owned by the product binding, not a translation table.
            if (currencyCard != null && (text == currencyCard.priceText || text == currencyCard.amountText)) continue;
            if (Regex.IsMatch(text.text, @"^[\dxX., $:]*$")) continue;
            AssertBinding(text);
        }
        var boxes = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<ShopBoxManager>(true)).Single();
        foreach (var cover in new[] { boxes.tapitnow, boxes.epicTapitnow })
            AssertBinding(cover.transform.Find("Text_Tap").GetComponent<TMP_Text>());
        foreach (string grade in new[] { "Normal", "Epic" })
            AssertBinding(CanvasRoot.Find("VideoParent/BoxAnim_" + grade + "/Button_Skip/Text (TMP)").GetComponent<TMP_Text>());
        var cancel = shop.Find("ConfirmUI/Popup04_TopBar/HorizatialLayout/Cancel/Text (TMP)").GetComponent<LocalizeStringEvent>();
        Assert.That(cancel.StringReference.TableEntryReference.Key, Is.EqualTo("shop.purchase.cancel"));
    }

    static bool VisibleBelow(Transform child, Transform root)
    {
        for (var node = child; node != null && node != root; node = node.parent)
            if (!node.gameObject.activeSelf) return false;
        return true;
    }

    static void AssertBinding(TMP_Text text)
    {
        var localizer = text.GetComponent<LocalizeStringEvent>();
        Assert.That(localizer, Is.Not.Null, text.transform.parent.name + "/" + text.name + ": " + text.text);
        Assert.That(localizer.StringReference.IsEmpty, Is.False);
        Assert.That(localizer.OnUpdateString.GetPersistentEventCount(), Is.EqualTo(1));
        Assert.That(localizer.OnUpdateString.GetPersistentTarget(0), Is.SameAs(text));
        Assert.That(text.GetComponent<UiTextStyle>().Role, Is.Not.EqualTo(UiTextRole.Numeric));
    }

    [Test]
    public void ShopTablesHaveAllThreeTranslationsAndValidArgumentContracts()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection("Shop");
        foreach (string code in new[] { "en", "ko", "ja" })
        {
            var table = collection.StringTables.Single(t => t.LocaleIdentifier.Code == code);
            foreach (var entry in collection.SharedData.Entries)
                Assert.That(table.GetEntry(entry.Id)?.Value, Is.Not.Null.And.Not.Empty, code + ": " + entry.Key);
        }
        var report = new ProjectSLocalizationValidationReport();
        ProjectSLocalizationFormatValidator.Validate(report, new[] { collection });
        Assert.That(report.ErrorCount, Is.Zero, string.Join("\n", report.issues.Select(x => x.message)));
    }

    [UnityTest]
    public IEnumerator DailyCardRefreshesFreePurchasedAndNumericStatesAcrossLanguagesAndReopening()
    {
        Select("en");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Shop/DailyDeals.prefab");
        var deal = Object.Instantiate(prefab, scratch.transform).GetComponent<Dailydeals>();
        // EditMode does not invoke lifecycle callbacks on non-ExecuteAlways behaviours.
        lifecycleDeal = deal;
        Lifecycle(deal, "OnDisable");
        Lifecycle(deal, "OnEnable");
        var definition = AssetDatabase.LoadAssetAtPath<DailydealsDefinition>("Assets/Scripts/Shop/DailydealsDefinition.asset");
        var free = definition.GuaranteedItems.Single(x => x.IsFree);
        var paid = definition.GuaranteedItems.First(x => !x.IsFree);
        var originalFont = deal.itemPrice.font;
        var originalMaterial = deal.itemPrice.fontSharedMaterial;
        foreach (var sample in new[] { ("en", "Free", "Purchased"), ("ko", "무료", "구매 완료"), ("ja", "無料", "購入済み"), ("en", "Free", "Purchased") })
        {
            deal.Bind(free, null, false, definition.ColorPalette, null);
            Select(sample.Item1);
            yield return null;
            Assert.That(deal.itemPrice.text, Is.EqualTo(sample.Item2));
            Assert.That(deal.itemName.text, Is.EqualTo(free.DisplayName));
            Assert.That(deal.priceIcon.gameObject.activeSelf, Is.False);
            deal.SetPurchased(true);
            Assert.That(deal.itemPrice.text, Is.EqualTo(sample.Item3));
            Assert.That(deal.soldoutDimmed.activeSelf, Is.True);
            Assert.That(deal.itemPrice.GetComponent<UiTextStyle>().Role, Is.EqualTo(UiTextRole.Action));
            CheckFits(deal.itemPrice);
            deal.Bind(paid, null, false, definition.ColorPalette, definition.GetPriceIcon(paid.PaymentType));
            Assert.That(deal.itemPrice.text, Is.EqualTo(paid.Price.ToString()));
            var numericFont = UiTypographyTheme.Current.GetFont(UiTextRole.Numeric, sample.Item1);
            Assert.That(deal.itemPrice.font, Is.SameAs(numericFont));
            Assert.That(deal.itemPrice.fontSharedMaterial,
                Is.SameAs(UiTypographyTheme.Current.GetMaterial(numericFont, UiTextRole.Numeric, sample.Item1)));
        }
        deal.SetPurchased(true);
        Select("ja");
        yield return null;
        Assert.That(deal.itemPrice.text, Is.EqualTo("購入済み"));
        deal.gameObject.SetActive(false);
        Lifecycle(deal, "OnDisable");
        Select("ko");
        yield return null;
        deal.gameObject.SetActive(true);
        Lifecycle(deal, "OnEnable");
        Assert.That(deal.itemPrice.text, Is.EqualTo("구매 완료"));
        Assert.That(deal.IsPurchased, Is.True);
    }

    [TestCase("en", "Resets in ")]
    [TestCase("ko", "갱신까지 ")]
    [TestCase("ja", "更新まで ")]
    public void CountdownUsesLocalizedCaptionAndClampsAtReset(string code, string prefix)
    {
        Select(code);
        Assert.That(ShopLocalization.ResetRemaining(TimeSpan.FromSeconds(-1)), Is.EqualTo(prefix + "00:00:00"));
        Assert.That(ShopLocalization.ResetRemaining(new TimeSpan(1, 2, 3)), Is.EqualTo(prefix + "01:02:03"));
        Assert.That(ShopLocalization.ResetRemaining(TimeSpan.FromDays(1)), Is.EqualTo(prefix + "24:00:00"));
        var source = CanvasRoot.Find("Shop/Scroll View/Viewport/Content/DailyDeals (1)/BorderFrame_Oval46_Timer/Text (TMP)").GetComponent<TMP_Text>();
        CheckCopy(source, ShopLocalization.ResetRemaining(TimeSpan.FromSeconds(86399)), code);
    }

    [TestCase("en")]
    [TestCase("ko")]
    [TestCase("ja")]
    public void AuthoredShopLabelsFitAndBoxDataMatchesCardReferences(string code)
    {
        Select(code);
        foreach (var localizer in CanvasRoot.Find("Shop").GetComponentsInChildren<LocalizeStringEvent>(true))
        {
            if (!VisibleBelow(localizer.transform, CanvasRoot.Find("Shop"))) continue;
            CheckCopy(localizer.GetComponent<TMP_Text>(), localizer.StringReference.GetLocalizedString(), code);
        }
        foreach (string grade in new[] { "Normal", "Epic" })
        {
            var data = AssetDatabase.LoadAssetAtPath<ShopBoxData>("Assets/Scripts/Shop/ShopBox/Data/" + grade + "ShopBox.asset");
            var label = CanvasRoot.Find("Shop/Scroll View/Viewport/Content/Box/Group_CardFrame03 (1)/" + grade + "Box/Text_Name").GetComponent<LocalizeStringEvent>();
            Assert.That(data.DisplayName, Is.EqualTo(label.StringReference.GetLocalizedString()));
            Assert.That(data.Description, Is.Not.Empty);
            Assert.That(data.LocalizedName.Key, Is.EqualTo(label.StringReference.TableEntryReference.Key));
        }
        var boxes = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<ShopBoxManager>(true)).Single();
        foreach (var cover in new[] { boxes.tapitnow, boxes.epicTapitnow })
        {
            var label = cover.transform.Find("Text_Tap").GetComponent<TMP_Text>();
            CheckCopy(label, label.GetComponent<LocalizeStringEvent>().StringReference.GetLocalizedString(), code);
        }
        foreach (string grade in new[] { "Normal", "Epic" })
        {
            var label = CanvasRoot.Find("VideoParent/BoxAnim_" + grade + "/Button_Skip/Text (TMP)").GetComponent<TMP_Text>();
            CheckCopy(label, label.GetComponent<LocalizeStringEvent>().StringReference.GetLocalizedString(), code);
        }
    }

    void CheckCopy(TMP_Text source, string value, string code)
    {
        var label = new GameObject(source.transform.parent.name + "/" + source.name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        label.transform.SetParent(scratch.transform, false);
        label.rectTransform.sizeDelta = source.rectTransform.rect.size;
        label.font = source.font;
        label.fontSharedMaterial = source.fontSharedMaterial;
        label.fontSize = source.fontSizeMax;
        label.enableAutoSizing = source.enableAutoSizing;
        label.fontSizeMax = source.fontSizeMax;
        label.fontSizeMin = source.fontSizeMin;
        label.textWrappingMode = source.textWrappingMode;
        label.margin = source.margin;
        label.text = value;
        UiTextStyle.SetRole(label, source.GetComponent<UiTextStyle>().Role).Apply(code);
        CheckFits(label);
    }

    static void CheckFits(TMP_Text label)
    {
        label.ForceMeshUpdate(true, true);
        Assert.That(label.textInfo.characterCount, Is.GreaterThan(0), label.name);
        Assert.That(label.isTextOverflowing, Is.False, label.name + ": " + label.text + " in " + label.rectTransform.rect.size
            + " at " + label.fontSize + " (preferred " + label.preferredWidth + ", " + label.preferredHeight + ")");
        foreach (var character in label.textInfo.characterInfo.Take(label.textInfo.characterCount))
            Assert.That(character.character, Is.Not.EqualTo('\u25a1'), label.text);
    }

    static void Lifecycle(Dailydeals deal, string method) => typeof(Dailydeals)
        .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(deal, null);
}
#endif
