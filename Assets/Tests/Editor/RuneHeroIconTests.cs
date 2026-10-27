#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class RuneHeroIconTests
{
    sealed class Tables : ITableProvider
    {
        public AsyncOperationHandle<T> ProvideTableAsync<T>(string tableName, Locale locale) where T : LocalizationTable =>
            Addressables.ResourceManager.CreateCompletedOperation(AssetDatabase.LoadAssetAtPath<T>(
                "Assets/_Locale/Tables/" + tableName + "_" + locale.Identifier.Code + ".asset"), null);
    }

    static readonly FieldInfo ToastInstance = typeof(ToastMessage).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
    readonly List<Object> created = new();
    ITableProvider previousProvider;
    Locale previousLocale;
    ToastMessage previousToast;
    ToastMessage toast;
    TostMessages toastView;
    EventSystem eventSystem;

    [SetUp]
    public void SetUp()
    {
        previousProvider = LocalizationSettings.StringDatabase.TableProvider;
        previousLocale = LocalizationSettings.SelectedLocale;
        LocalizationSettings.StringDatabase.TableProvider = new Tables();
        SelectLocale("en");
        previousToast = (ToastMessage)ToastInstance.GetValue(null);
        GameObject toastRoot = CreateObject("Toast", false);
        toast = toastRoot.AddComponent<ToastMessage>();
        ToastInstance.SetValue(null, toast);
        GameObject viewObject = CreateObject("Message", false);
        viewObject.transform.SetParent(toastRoot.transform, false);
        toastView = viewObject.AddComponent<TostMessages>();
        toastView.parent = toast;
        toastView.message = viewObject.AddComponent<TextMeshProUGUI>();
        toast.toastMessage = toastView;
        eventSystem = CreateObject("Event System", false).AddComponent<EventSystem>();
    }

    [TearDown]
    public void TearDown()
    {
        typeof(TostMessages).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(toastView, null);
        for (int index = created.Count - 1; index >= 0; index--)
            if (created[index] != null) Object.DestroyImmediate(created[index]);
        created.Clear();
        ToastInstance.SetValue(null, previousToast);
        LocalizationSettings.StringDatabase.TableProvider = previousProvider;
        LocalizationSettings.SelectedLocale = previousLocale;
    }

    [TestCase(true)]
    [TestCase(false)]
    public void UnownedTapShowsToastAndPreservesFocusedHeroAndDim(bool withButton)
    {
        RunePage page = CreateObject("Rune Page", false).AddComponent<RunePage>();
        RuneHeroIcon owned = CreateIcon(true, true, page.FocusHero);
        RuneHeroIcon unowned = CreateIcon(false, withButton, page.FocusHero);
        page.runeHeroIcon = new[] { owned, unowned };
        page.FocusHero(owned.HeroId);

        Tap(unowned);

        Assert.That(toast.gameObject.activeSelf, Is.True);
        Assert.That(toastView.message.text, Is.EqualTo("Hero not obtained"));
        Assert.That(page.FocusedHeroId, Is.EqualTo(owned.HeroId));
        Assert.That(owned.isFocused, Is.True);
        Assert.That(unowned.isFocused, Is.False);
        Assert.That(unowned.Dim.gameObject.activeSelf, Is.True);
        if (withButton) Assert.That(unowned.GetComponent<Button>().interactable, Is.True);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void OwnedTapSelectsExactlyOnceWithoutShowingToast(bool withButton)
    {
        int calls = 0;
        RuneHeroIcon icon = CreateIcon(true, withButton, _ => calls++);

        Tap(icon);

        Assert.That(calls, Is.EqualTo(1));
        Assert.That(toast.gameObject.activeSelf, Is.False);
        Assert.That(icon.Dim.gameObject.activeSelf, Is.False);
    }

    [Test]
    public void ButtonSubmitShowsUnownedToastAndReinitializingAsOwnedAllowsSelectionOnce()
    {
        int calls = 0;
        RuneHeroIcon icon = CreateIcon(false, true, _ => calls++);
        ExecuteEvents.Execute(icon.gameObject, new BaseEventData(eventSystem), ExecuteEvents.submitHandler);
        Assert.That(toastView.message.text, Is.EqualTo("Hero not obtained"));
        Assert.That(calls, Is.Zero);

        toast.gameObject.SetActive(false);
        HeroData hero = CreateHero("acquired");
        for (int index = 0; index < 3; index++)
            icon.Init(hero, new HeroProgressData { isOwned = true }, 20, false, _ => calls++);
        Tap(icon);

        Assert.That(calls, Is.EqualTo(1));
        Assert.That(toast.gameObject.activeSelf, Is.False);
        Assert.That(icon.Dim.gameObject.activeSelf, Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void RightClickAndInactiveIconDoNotRespond(bool withButton)
    {
        int calls = 0;
        RuneHeroIcon icon = CreateIcon(false, withButton, _ => calls++);
        Tap(icon, PointerEventData.InputButton.Right);
        icon.gameObject.SetActive(false);
        icon.OnPointerClick(new PointerEventData(eventSystem));

        Assert.That(calls, Is.Zero);
        Assert.That(toast.gameObject.activeSelf, Is.False);
    }

    [TestCase("ko", "미획득 영웅")]
    [TestCase("en", "Hero not obtained")]
    [TestCase("ja", "未獲得のヒーロー")]
    public void ToastUsesReleasedLocaleTranslationAndRefreshesWhileVisible(string code, string expected)
    {
        toast.ShowHeroNotOwned();
        typeof(TostMessages).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(toastView, null);

        SelectLocale(code);
        Assert.That(toastView.message.text, Is.EqualTo(expected));
        toast.Refresh();
        Assert.That(toastView.message.text, Is.EqualTo(expected));

        toast.gameObject.SetActive(false);
        toast.ShowHeroNotOwned();
        Assert.That(toastView.message.text, Is.EqualTo(expected));
        Assert.That(toastView.gameObject.activeSelf, Is.True);
    }

    RuneHeroIcon CreateIcon(bool owned, bool withButton, Action<string> onClicked)
    {
        GameObject iconObject = CreateObject("Hero Icon");
        if (withButton) iconObject.AddComponent<Button>();
        RuneHeroIcon icon = iconObject.AddComponent<RuneHeroIcon>();
        GameObject dim = CreateObject("Dim");
        dim.transform.SetParent(icon.transform, false);
        icon.Dim = dim.AddComponent<Image>();
        icon.Init(CreateHero(owned ? "owned" : "unowned"),
            new HeroProgressData { isOwned = owned }, 20, false, onClicked);
        return icon;
    }

    HeroData CreateHero(string id)
    {
        HeroData hero = ScriptableObject.CreateInstance<HeroData>();
        created.Add(hero);
        typeof(HeroData).GetField("heroId", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hero, id);
        return hero;
    }

    GameObject CreateObject(string name, bool active = true)
    {
        GameObject result = new(name, typeof(RectTransform));
        result.SetActive(active);
        created.Add(result);
        return result;
    }

    void Tap(RuneHeroIcon icon, PointerEventData.InputButton button = PointerEventData.InputButton.Left) =>
        ExecuteEvents.Execute(icon.gameObject, new PointerEventData(eventSystem) { button = button }, ExecuteEvents.pointerClickHandler);

    static void SelectLocale(string code)
    {
        string name = code == "ko" ? "Korean (ko)" : code == "ja" ? "Japanese (ja)" : "English (en)";
        LocalizationSettings.SelectedLocale = AssetDatabase.LoadAssetAtPath<Locale>("Assets/_Locale/" + name + ".asset");
        LocalizationSettings.InitializationOperation.WaitForCompletion();
    }
}
#endif
