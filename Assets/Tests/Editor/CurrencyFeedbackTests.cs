#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class CurrencyFeedbackTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> created = new();
    readonly List<CurrencyKind> missing = new();
    CurrencyManager currency;
    object previousState, previousHandshake;
    float previousTimeScale;

    [SetUp]
    public void SetUp()
    {
        previousState = BackendField("state").GetValue(null);
        previousHandshake = BackendField("handshakeResult").GetValue(null);
        BackendField("state").SetValue(null, BackendSessionState.Bypassed);
        BackendField("handshakeResult").SetValue(null, null);
        previousTimeScale = Time.timeScale;
        currency = Create<CurrencyManager>(false);
        currency.gold = currency.gem = currency.normalKey = currency.epicKey = 5;
        currency.InsufficientCurrency += missing.Add;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (Object item in created)
            if (item is GameObject go && go != null)
                foreach (var feedback in go.GetComponentsInChildren<CurrencyAmountFeedback>(true))
                    Invoke(feedback, "OnDisable");
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
        missing.Clear();
        Time.timeScale = previousTimeScale;
        BackendField("state").SetValue(null, previousState);
        BackendField("handshakeResult").SetValue(null, previousHandshake);
    }

    [TestCase(CurrencyKind.Gold)]
    [TestCase(CurrencyKind.Gem)]
    [TestCase(CurrencyKind.NormalKey)]
    [TestCase(CurrencyKind.EpicKey)]
    public void FailedSpendNotifiesOnlyMissingCurrencyAndDoesNotCharge(CurrencyKind kind)
    {
        Assert.That(Spend(kind, 6), Is.False);
        Assert.That(missing, Is.EqualTo(new[] { kind }));
        Assert.That(new[] { currency.Gold, currency.Gem, currency.NormalKey, currency.EpicKey },
            Is.EqualTo(new[] { 5, 5, 5, 5 }));
    }

    [Test]
    public void SuccessfulAndFreeSpendingDoesNotFlash()
    {
        Assert.That(currency.TrySpendGem(5), Is.True);
        Assert.That(currency.TrySpendGold(0), Is.True);
        Assert.That(missing, Is.Empty);
        Assert.That(currency.Gem, Is.Zero);
    }

    [Test]
    public void EnergyPurchaseFlashesGemsOnlyForInsufficientBalance()
    {
        Assert.That(currency.TryPurchaseEnergy(100, 20, 5, "2026-10-29"),
            Is.EqualTo(EnergyPurchaseResult.InsufficientGems));
        Assert.That(missing, Is.EqualTo(new[] { CurrencyKind.Gem }));
        missing.Clear();
        Assert.That(currency.TryPurchaseEnergy(100, 20, 0, "2026-10-29"),
            Is.EqualTo(EnergyPurchaseResult.Unavailable));
        Assert.That(missing, Is.Empty);
        Assert.That(currency.Gem, Is.EqualTo(5));
    }

    [Test]
    public void CorrectTopbarAndPopupPulseThreeTimesWhilePausedThenRestore()
    {
        currency.topbar_Gold = Text("5");
        currency.topbar_Gem = Text("5");
        TMP_Text popup = Text("5");
        CurrencyAmountFeedback.Bind(popup, currency, CurrencyKind.Gem);
        Time.timeScale = 0f;
        currency.TrySpendGem(6);
        var effect = popup.GetComponent<CurrencyAmountFeedback>();
        Assert.That(IsPlaying(effect), Is.True);
        Assert.That(IsPlaying(currency.topbar_Gold.GetComponent<CurrencyAmountFeedback>()), Is.False);
        Assert.That(IsPlaying(currency.topbar_Gem.GetComponent<CurrencyAmountFeedback>()), Is.True);
        for (int i = 0; i < 3; i++)
        {
            Invoke(effect, "Advance", 0.15f);
            popup.ForceMeshUpdate();
            Assert.That(VertexColor(popup, 0).g, Is.LessThan(2));
            Invoke(effect, "Advance", 0.15f);
            popup.ForceMeshUpdate();
            Assert.That(VertexColor(popup, 0).g, Is.GreaterThan(253));
        }
        Assert.That(IsPlaying(effect), Is.False);
        Assert.That(popup.color, Is.EqualTo(Color.white));
        Assert.That(popup.text, Is.EqualTo("5"));
    }

    [Test]
    public void RichTextPulsesOnlyOwnedNumberAndUsesLatestTextOnRestore()
    {
        TMP_Text label = Text("<color=red>5</color> / 100");
        CurrencyAmountFeedback.Bind(label, currency, CurrencyKind.Gold, true);
        currency.NotifyInsufficientCurrency(CurrencyKind.Gold);
        var effect = label.GetComponent<CurrencyAmountFeedback>();
        Invoke(effect, "Advance", 0.15f);
        label.ForceMeshUpdate();
        Assert.That(VertexColor(label, 0).a, Is.LessThan(100));
        Assert.That(VertexColor(label, 4), Is.EqualTo(new Color32(255, 255, 255, 255)));
        label.text = "<color=green>150</color> / 100";
        Invoke(effect, "Advance", 0.76f);
        label.ForceMeshUpdate();
        Assert.That(label.text, Is.EqualTo("<color=green>150</color> / 100"));
        Assert.That(VertexColor(label, 0).g, Is.GreaterThan(100));
        Assert.That(VertexColor(label, 0).r, Is.Zero);
        Assert.That(VertexColor(label, 0).a, Is.EqualTo(255));
    }

    [Test]
    public void RepeatedClicksRestartAndClosingRestoresWithoutReplayingOnReopen()
    {
        TMP_Text label = Text("5");
        CurrencyAmountFeedback.Bind(label, currency, CurrencyKind.Gem);
        var effect = label.GetComponent<CurrencyAmountFeedback>();
        currency.NotifyInsufficientCurrency(CurrencyKind.Gem);
        Invoke(effect, "Advance", 0.15f);
        CurrencyAmountFeedback.Bind(label, currency, CurrencyKind.Gem);
        currency.NotifyInsufficientCurrency(CurrencyKind.Gem);
        Assert.That(IsPlaying(effect), Is.True);
        Assert.That(Strength(effect), Is.Zero);
        Assert.That(label.GetComponents<CurrencyAmountFeedback>(), Has.Length.EqualTo(1));
        Invoke(effect, "Advance", 0.15f);
        // EditMode has no MonoBehaviour player loop: invoke the lifecycle callbacks explicitly.
        Invoke(effect, "OnDisable");
        label.ForceMeshUpdate();
        Assert.That(IsPlaying(effect), Is.False);
        Assert.That(VertexColor(label, 0), Is.EqualTo(new Color32(255, 255, 255, 255)));
        currency.NotifyInsufficientCurrency(CurrencyKind.Gem);
        Assert.That(IsPlaying(effect), Is.False);
        Invoke(effect, "OnEnable");
        Assert.That(IsPlaying(effect), Is.False);
        currency.NotifyInsufficientCurrency(CurrencyKind.Gem);
        Assert.That(IsPlaying(effect), Is.True);
    }

    [Test]
    public void HiddenAmountsDoNotStartAPulse()
    {
        TMP_Text label = Text("5");
        CurrencyAmountFeedback.Bind(label, currency, CurrencyKind.Gem);
        label.gameObject.SetActive(false);
        currency.NotifyInsufficientCurrency(CurrencyKind.Gem);
        Assert.That(IsPlaying(label.GetComponent<CurrencyAmountFeedback>()), Is.False);
    }

    [Test]
    public void DisabledButtonAndOverlayReceiveFeedbackWithoutRunningPurchase()
    {
        Button button = Create<Button>();
        GameObject overlay = Create<RectTransform>().gameObject;
        int feedbackCount = 0, purchaseCount = 0;
        button.onClick.AddListener(() => purchaseCount++);
        button.interactable = false;
        DisabledButtonFeedback.Bind(button.gameObject, button, () => feedbackCount++);
        DisabledButtonFeedback.Bind(overlay, button, () => feedbackCount++);
        Click(button.gameObject);
        Click(overlay);
        Assert.That(feedbackCount, Is.EqualTo(2));
        Assert.That(purchaseCount, Is.Zero);
        button.interactable = true;
        button.onClick.AddListener(() => button.interactable = false);
        Click(button.gameObject);
        Assert.That(purchaseCount, Is.EqualTo(1));
        Assert.That(feedbackCount, Is.EqualTo(2), "A successful purchase becoming disabled must not flash.");
    }

    [TestCase(false, CurrencyKind.Gem)]
    [TestCase(true, CurrencyKind.Gold)]
    public void HeroLockReportsItsMissingCurrencyWithoutInvokingTheAction(bool owned, CurrencyKind expected)
    {
        HeroDetail detail = Create<HeroDetail>(false);
        detail.upgradeButton = Create<Button>();
        detail.purchaseButton = Create<Button>();
        detail.Button_Lock = Create<Image>().gameObject;
        detail.purchaseButton_Lock = Create<Image>();
        var data = new HeroDetailViewData { heroId = "test", isOwned = owned, isUpgradeReady = true };
        typeof(HeroDetail).GetField("currentViewData", Private).SetValue(detail, data);
        typeof(HeroDetail).GetField("currencyManager", Private).SetValue(detail, currency);
        Invoke(detail, "ApplySelectionButtons", data);
        Click(owned ? detail.Button_Lock : detail.purchaseButton_Lock.gameObject);
        Assert.That(missing, Is.EqualTo(new[] { expected }));
        Assert.That(currency.Gold, Is.EqualTo(5));
        Assert.That(currency.Gem, Is.EqualTo(5));
    }

    bool Spend(CurrencyKind kind, int amount) => kind switch
    {
        CurrencyKind.Gold => currency.TrySpendGold(amount),
        CurrencyKind.Gem => currency.TrySpendGem(amount),
        CurrencyKind.NormalKey => currency.TrySpendNormalKey(amount),
        _ => currency.TrySpendEpicKey(amount)
    };

    T Create<T>(bool active = true) where T : Component
    {
        var go = new GameObject(typeof(T).Name, typeof(RectTransform));
        created.Add(go);
        go.SetActive(active);
        T component = go.GetComponent<T>();
        return component != null ? component : go.AddComponent<T>();
    }

    TMP_Text Text(string value)
    {
        var label = Create<TextMeshProUGUI>();
        Canvas canvas = Create<Canvas>();
        label.transform.SetParent(canvas.transform, false);
        label.font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        label.rectTransform.sizeDelta = new Vector2(500f, 100f);
        label.color = Color.white;
        label.text = value;
        return label;
    }

    void Click(GameObject target)
    {
        EventSystem system = Create<EventSystem>();
        var pointer = new PointerEventData(system) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        Object.DestroyImmediate(system.gameObject);
    }

    static Color32 VertexColor(TMP_Text label, int character)
    {
        TMP_CharacterInfo info = label.textInfo.characterInfo[character];
        return label.textInfo.meshInfo[info.materialReferenceIndex].colors32[info.vertexIndex];
    }

    static bool IsPlaying(CurrencyAmountFeedback effect) => (bool)typeof(CurrencyAmountFeedback)
        .GetField("playing", Private).GetValue(effect);
    static float Strength(CurrencyAmountFeedback effect) => (float)typeof(CurrencyAmountFeedback)
        .GetField("strength", Private).GetValue(effect);
    static FieldInfo BackendField(string name) => typeof(BackendSession).GetField(name,
        BindingFlags.Static | BindingFlags.NonPublic);
    static void Invoke(object target, string method, params object[] args) => target.GetType()
        .GetMethod(method, Private).Invoke(target, args);
}
#endif
