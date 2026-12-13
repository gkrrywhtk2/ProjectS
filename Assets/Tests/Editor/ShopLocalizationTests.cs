#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.IO;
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
        LocalizationSettings.SelectedLocale = ProjectSLanguageCatalog.Load().Find(code).Locale;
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
    public void HeroGemPurchaseUsesLocalizedCopyThatFitsInEveryReleasedLanguage()
    {
        const string output = "Logs/HeroPurchaseLocalization";
        Directory.CreateDirectory(output);
        var popup = CanvasRoot.GetComponentInChildren<HeroDetail>(true).finalCheckUI;
        var fields = new[] {
            ("Top/Text_Title", "Hero", "hero.purchase.title", UiTextRole.Title),
            ("Text_Info", "Hero", "hero.purchase.message", UiTextRole.Body),
            ("Button_TermsOfService/Text (TMP)", "Shop", "shop.close", UiTextRole.Action),
            ("Button_Confirm/Text (TMP)", "Shop", "shop.check", UiTextRole.Action)
        };
        foreach (var (path, table, key, role) in fields)
        {
            var text = popup.transform.Find("Popup04_TopBar/" + path).GetComponent<TMP_Text>();
            AssertBinding(text);
            var binding = text.GetComponent<LocalizeStringEvent>();
            Assert.That(binding.StringReference.TableReference.TableCollectionName, Is.EqualTo(table));
            Assert.That(binding.StringReference.TableEntryReference.Key, Is.EqualTo(key));
            Assert.That(binding.OnUpdateString.GetPersistentMethodName(0), Is.EqualTo("SetText"));
            Assert.That(text.GetComponent<UiTextStyle>().Role, Is.EqualTo(role));
        }
        foreach (var language in ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released))
        foreach (int height in new[] { 2532, 2080 })
        {
            string code = language.Code;
            var frame = ProjectSKoreanTypographyValidation.Render(popup, "FinalCheck-" + height, code,
                "hero-purchase-compact", 1170, height, imageDirectory: output);
            File.WriteAllText(Path.ChangeExtension(frame.image, ".json"), JsonUtility.ToJson(frame, true));
            foreach (var (path, table, key, role) in fields)
            {
                var value = LocalizationEditorSettings.GetStringTableCollection(table).StringTables
                    .Single(t => t.LocaleIdentifier.Code == code).GetEntry(key)?.Value;
                string context = code + "/" + height + "/" + key;
                Assert.That(value, Is.Not.Null.And.Not.Empty, context);
                var actual = frame.texts.Single(t => t.path.EndsWith("/" + path, StringComparison.Ordinal));
                Assert.That(actual.text, Is.EqualTo(value), context);
                var font = UiTypographyTheme.Current.GetFont(role, code);
                Assert.That(actual.font, Is.EqualTo(font.name), context);
                Assert.That(font.HasCharacters(value, out uint[] _, false, false), Is.True, context);
                Assert.That(actual.rendered && !actual.overflow && !actual.truncated
                    && !actual.boundsOverflow && !actual.controlBoundsOverflow, Is.True, context);
            }
        }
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
    [TestCase("pt-PT", "Reinicia em ")]
    [TestCase("pt-BR", "Reinicia em ")]
    [TestCase("fr", "Réinitialisation dans ")]
    [TestCase("de", "Zurücksetzen in ")]
    [TestCase("ru", "Сброс через ")]
    [TestCase("es-419", "Restablece en ")]
    [TestCase("th", "รีเซ็ตใน ")]
    [TestCase("vi", "Khởi tạo lại trong ")]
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
    [TestCase("pt-PT")]
    [TestCase("pt-BR")]
    [TestCase("fr")]
    [TestCase("de")]
    [TestCase("ru")]
    [TestCase("es-419")]
    [TestCase("th")]
    [TestCase("vi")]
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
        var sourceStyle = source.GetComponent<UiTextStyle>();
        var style = label.gameObject.AddComponent<UiTextStyle>();
        EditorUtility.CopySerialized(sourceStyle, style);
        style.Apply(code);
        CheckFits(label);
    }

    [TestCase("ko")]
    [TestCase("en")]
    [TestCase("ja")]
    [TestCase("pt-PT")]
    [TestCase("pt-BR")]
    [TestCase("fr")]
    [TestCase("de")]
    [TestCase("ru")]
    [TestCase("es-419")]
    [TestCase("th")]
    [TestCase("vi")]
    public void DailyProductNamesFitTheirAuthoredBoxAcrossBindingResizingAndCloning(string code)
    {
        Select(code);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Shop/DailyDeals.prefab");
        var deal = Object.Instantiate(prefab, scratch.transform).GetComponent<Dailydeals>();
        var definition = AssetDatabase.LoadAssetAtPath<DailydealsDefinition>("Assets/Scripts/Shop/DailydealsDefinition.asset");
        var items = definition.GuaranteedItems.Concat(definition.RandomItems).Where(x => x.IsValid).ToArray();
        var name = deal.itemName;
        var rect = name.rectTransform;
        var anchors = (rect.anchorMin, rect.anchorMax, rect.anchoredPosition, rect.sizeDelta);
        var style = name.GetComponent<UiTextStyle>();
        float largestSize = 0, smallestSize = float.MaxValue;
        // Runtime binds before ApplyLocalizedFonts; parent layout can resolve after both.
        foreach (float width in new[] { 322f, 300f })
        {
            ((RectTransform)deal.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            foreach (var item in items)
            {
                deal.Bind(item, null, false, definition.ColorPalette, definition.GetPriceIcon(item.PaymentType));
                style.Apply(code);
                Assert.That(name.text, Is.EqualTo(item.DisplayName));
                Assert.That((rect.anchorMin, rect.anchorMax, rect.anchoredPosition, rect.sizeDelta), Is.EqualTo(anchors));
                CheckFits(name);
                Assert.That(ProjectSKoreanTypographyValidation.TryDrawingBounds(name, out var ink), Is.True);
                Assert.That(ProjectSKoreanTypographyValidation.Outside(ink, rect.rect), Is.False, name.text);
                largestSize = Mathf.Max(largestSize, name.fontSize);
                smallestSize = Mathf.Min(smallestSize, name.fontSize);
            }
        }
        Assert.That(largestSize, Is.GreaterThan(smallestSize), "Long names must shrink independently of short names.");
        // The currently shrunken mesh must not become the clone's authored maximum.
        var clone = Object.Instantiate(deal.gameObject, scratch.transform).GetComponent<Dailydeals>();
        foreach (string language in new[] { "pt-PT", "ja", "en", "pt-BR", "ko", code })
        {
            Select(language);
            clone.gameObject.SetActive(false);
            Lifecycle(clone, "OnDisable");
            clone.gameObject.SetActive(true);
            Lifecycle(clone, "OnEnable");
            foreach (var item in items.OrderByDescending(x => x.DisplayName.Length).Take(1).Concat(items.OrderBy(x => x.DisplayName.Length).Take(1)))
            {
                clone.Bind(item, null, false, definition.ColorPalette, definition.GetPriceIcon(item.PaymentType));
                clone.itemName.GetComponent<UiTextStyle>().Apply(language);
                CheckFits(clone.itemName);
            }
        }
        deal.Bind(items.OrderBy(x => x.DisplayName.Length).First(), null, false, definition.ColorPalette, null);
        style.Apply(code);
        CheckFits(name);
        Assert.That(clone.itemName.fontSize, Is.EqualTo(name.fontSize).Within(.1f), "A short name returns to its normal fitted size.");
        Lifecycle(clone, "OnDisable");
        CaptureBoundShopCards(code, definition);
    }

    [Test]
    public void HeroIconsUseNativeAspectAndAuthoredScaleAcrossRebindingAndCloning()
    {
        Select("ko");
        const string output = "Logs/DailyHeroIconSizing";
        Directory.CreateDirectory(output);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Shop/DailyDeals.prefab");
        var card = Object.Instantiate(prefab, scratch.transform).GetComponent<Dailydeals>();
        var definition = AssetDatabase.LoadAssetAtPath<DailydealsDefinition>("Assets/Scripts/Shop/DailydealsDefinition.asset");
        var offers = definition.RandomItems.Where(i => i.IsValid && i.RewardItem.ItemType == RewardItemType.HeroExp).ToArray();
        var skill = definition.RandomItems.First(i => i.IsValid && i.RewardItem.ItemType == RewardItemType.SkillPiece);
        var currency = definition.GuaranteedItems.First(i => i.IsValid);
        Vector2 authoredSize = prefab.GetComponent<Dailydeals>().itemIcon.rectTransform.sizeDelta;
        Assert.That(offers.Length, Is.EqualTo(8));
        void Bind(Dailydeals target, DailyDealItemDefinition offer) =>
            target.Bind(offer, null, false, definition.ColorPalette, definition.GetPriceIcon(offer.PaymentType));
        void CheckHero(Dailydeals target, DailyDealItemDefinition offer)
        {
            Bind(target, offer);
            Vector2 native = offer.DisplayIcon.rect.size / target.itemIcon.pixelsPerUnit;
            Assert.That(target.itemIcon.rectTransform.sizeDelta.x, Is.EqualTo(native.x).Within(.01f), offer.ItemId);
            Assert.That(target.itemIcon.rectTransform.sizeDelta.y, Is.EqualTo(native.y).Within(.01f), offer.ItemId);
            Vector3 scale = target.itemIcon.transform.parent.localScale;
            Assert.That(scale.x, Is.EqualTo(offer.ItemIconScale.x).Within(.0001f), offer.ItemId);
            Assert.That(scale.y, Is.EqualTo(offer.ItemIconScale.y).Within(.0001f), offer.ItemId);
            Assert.That(scale.x, Is.EqualTo(scale.y).Within(.0001f), offer.ItemId);
            float longest = Mathf.Max(native.x * scale.x, native.y * scale.y);
            Assert.That(longest, Is.InRange(150f, 158f), offer.ItemId);
        }
        foreach (var offer in offers)
        {
            CheckHero(card, offer);
            card.gameObject.SetActive(false); card.gameObject.SetActive(true);
            CheckHero(card, offer);
            var clone = Object.Instantiate(card.gameObject, scratch.transform).GetComponent<Dailydeals>();
            CheckHero(clone, offer);
            Bind(clone, skill);
            Assert.That(clone.itemIcon.rectTransform.sizeDelta, Is.EqualTo(authoredSize), "skill after " + offer.ItemId);
            Assert.That(clone.itemIcon.transform.parent.GetComponent<UnityEngine.UI.Mask>().enabled, Is.True);
            Bind(clone, currency);
            Assert.That(clone.itemIcon.rectTransform.sizeDelta, Is.EqualTo(authoredSize), "currency after " + offer.ItemId);
            Object.DestroyImmediate(clone.gameObject);
            ProjectSKoreanTypographyValidation.Render(prefab, offer.ItemId, "ko", "hero-icon-sizing", 420, 520,
                bind: copy => Bind(copy.GetComponent<Dailydeals>(), offer), imageDirectory: output);
        }
    }

    [TestCase("ko")]
    [TestCase("en")]
    [TestCase("ja")]
    public void DailyHeroFragmentCardsShowTheirIconQuantityAndPrice(string code)
    {
        Select(code);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Shop/DailyDeals.prefab");
        var card = Object.Instantiate(prefab, scratch.transform).GetComponent<Dailydeals>();
        var definition = AssetDatabase.LoadAssetAtPath<DailydealsDefinition>("Assets/Scripts/Shop/DailydealsDefinition.asset");
        var offers = definition.RandomItems.Where(i => i.IsValid && i.RewardItem.ItemType == RewardItemType.HeroExp).ToArray();
        Assert.That(offers.Length, Is.EqualTo(8));
        foreach (var offer in offers)
        {
            card.Bind(offer, null, false, definition.ColorPalette, definition.GetPriceIcon(offer.PaymentType));
            card.itemName.GetComponent<UiTextStyle>().Apply(code);
            Assert.That(card.itemName.text, Is.EqualTo(offer.DisplayName));
            Assert.That(card.itemIcon.sprite, Is.SameAs(offer.DisplayIcon));
            Assert.That(card.itemIcon.gameObject.activeSelf, Is.True);
            Assert.That(card.itemCount.text, Is.EqualTo("x10"));
            Assert.That(card.itemPrice.text, Is.EqualTo("40"));
            CheckFits(card.itemName);
        }
        CaptureBoundShopCards(code, definition, true);
    }

    void CaptureBoundShopCards(string code, DailydealsDefinition definition, bool heroesOnly = false)
    {
        const string output = "Logs/ShopTextFit";
        Directory.CreateDirectory(output);
        var shop = CanvasRoot.Find("Shop");
        var manager = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<ShopManager>(true)).Single();
        var serialized = new SerializedObject(manager);
        var slots = new[] { "guaranteedItemParents", "randomItemParents" }.SelectMany(field =>
        {
            var array = serialized.FindProperty(field);
            return Enumerable.Range(0, array.arraySize).Select(i => AnimationUtility.CalculateTransformPath(
                ((Transform)array.GetArrayElementAtIndex(i).objectReferenceValue), shop)).ToArray();
        }).ToArray();
        var selected = definition.GuaranteedItems.Concat(definition.RandomItems.Where(x => x.IsValid
            && (!heroesOnly || x.RewardItem.ItemType == RewardItemType.HeroExp))
            .OrderByDescending(x => x.DisplayName.Length).Take(3)).ToArray();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Shop/DailyDeals.prefab");
        foreach (int height in new[] { 2532, 2080 })
        foreach (bool currencies in new[] { false, true })
        {
            Directory.CreateDirectory(output + "/" + height);
            string screen = heroesOnly ? (currencies ? "HeroFragments-currencies" : "HeroFragments") : (currencies ? "Shop-currencies" : "Shop");
            var frame = ProjectSKoreanTypographyValidation.Render(shop.gameObject, screen, code, "shop-text-fit-compact",
                1170, height, imageDirectory: output + "/" + height, bind: copy =>
                {
                    for (int i = 0; i < slots.Length; i++)
                    {
                        var card = Object.Instantiate(prefab, copy.transform.Find(slots[i]), false).GetComponent<Dailydeals>();
                        card.Bind(selected[i], null, i % 2 == 0, definition.ColorPalette, definition.GetPriceIcon(selected[i].PaymentType));
                    }
                    copy.GetComponent<ShopCurrencyCatalogView>()?.Refresh();
                    copy.transform.Find(AnimationUtility.CalculateTransformPath(manager.time.transform, shop))
                        .GetComponent<TMP_Text>().text = ShopLocalization.ResetRemaining(new TimeSpan(6, 35, 40));
                    if (currencies)
                    {
                        Canvas.ForceUpdateCanvases();
                        copy.transform.Find("Scroll View").GetComponent<UnityEngine.UI.ScrollRect>().verticalNormalizedPosition = 0;
                    }
                });
            File.WriteAllText(output + "/" + screen + "-" + code + "-" + height + ".json", JsonUtility.ToJson(frame, true));
            foreach (var text in frame.texts.Where(t => t.rendered && t.path.EndsWith("/Text_Name", StringComparison.Ordinal)))
                Assert.That(text.overflow || text.truncated || text.boundsOverflow, Is.False, text.path + ": " + text.text);
        }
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
