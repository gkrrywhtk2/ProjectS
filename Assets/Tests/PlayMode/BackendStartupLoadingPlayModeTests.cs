#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BackendStartupLoadingPlayModeTests
{
    readonly List<GameObject> owned = new();
    readonly List<Scene> scenes = new();
    readonly List<Task> completions = new();
    readonly List<TaskCompletionSource<PlayerDataOperationResult>> initializations = new();
    readonly List<Sprite> logos = new();
    SynchronizationContext previousContext;
    FramePumpContext context;
    float previousTimeScale;
    BackendStartupLoadingView view;
    RectTransform icon;
    Slider slider;
    TMP_Text percentage;
    CanvasGroup canvasGroup;

    [SetUp]
    public void SetUp()
    {
        if (!Application.isPlaying) Assert.Ignore("Run startup presentation checks in Play Mode.");
        previousTimeScale = Time.timeScale;
        previousContext = SynchronizationContext.Current;
        context = new FramePumpContext();
        SynchronizationContext.SetSynchronizationContext(context);
        ResetBackendSession();
    }

    [TearDown]
    public void TearDown()
    {
        if (context == null) return;
        try
        {
            if (view != null) view.Close();
            foreach (TaskCompletionSource<PlayerDataOperationResult> completion in initializations)
                completion.TrySetCanceled();
            context.DrainFrame();
            foreach (GameObject target in owned)
                if (target != null) Object.DestroyImmediate(target);
            foreach (Sprite logo in logos)
                if (logo != null) Object.DestroyImmediate(logo);
            context.DrainFrame();
            foreach (Scene scene in scenes)
                if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            ResetBackendSession();
        }
        finally
        {
            owned.Clear();
            scenes.Clear();
            completions.Clear();
            initializations.Clear();
            logos.Clear();
            Time.timeScale = previousTimeScale;
            SynchronizationContext.SetSynchronizationContext(previousContext);
            context = null;
        }
    }

    [Test]
    public void TitleFollowsTheServerLoginCountryAndResetsBeforeTheNextHandshake()
    {
        CreateView("Startup title main");
        var logoObject = new GameObject("ImageTitle", typeof(RectTransform), typeof(Image), typeof(ImageTitle));
        logoObject.transform.SetParent(view.transform, false);
        ImageTitle title = logoObject.GetComponent<ImageTitle>();
        title.title = logoObject.GetComponent<Image>();
        Sprite english = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), Vector2.one * 0.5f);
        Sprite korean = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), Vector2.one * 0.5f);
        logos.Add(english);
        logos.Add(korean);
        title.titlesprites = new[] { english, korean };
        view.imageTitle = title;
        view.BeginAttempt(null, "Startup title main");
        Assert.That(title.title.sprite, Is.SameAs(english), "Unconfirmed login country uses English.");

        MarkReadyWithCountry("KR", "US", "en");
        Assert.That(title.title.sprite, Is.SameAs(korean), "Bootstrap login country wins over language and snapshot country.");
        view.BeginAttempt(null, "Startup title main");
        Assert.That(title.title.sprite, Is.SameAs(english), "Retry must not reuse the previous login's Korean logo.");
        MarkReadyWithCountry("JP", "KR", "ko");
        Assert.That(title.title.sprite, Is.SameAs(english), "Korean UI language must not select the Korean logo outside KR.");
        MarkReadyWithCountry(null, "kr", "en");
        Assert.That(title.title.sprite, Is.SameAs(korean), "The same handshake's snapshot supplies a missing bootstrap country.");
        MarkReadyWithCountry(null, null, "ko");
        Assert.That(title.title.sprite, Is.SameAs(english), "Unknown country defaults to English even with Korean UI language.");
        Assert.That(title.title.preserveAspect, Is.True);
        Assert.That(title.title.raycastTarget, Is.False);
    }

    static void MarkReadyWithCountry(string bootstrapCountry, string snapshotCountry, string language)
    {
        var result = new RemoteGuestBootstrapResult(
            new RemotePlayerBootstrapResponse
            {
                state = new RemotePlayerState { profile = new RemotePlayerProfile { countryCode = bootstrapCountry, languageCode = language } },
                serviceControl = new RemoteServiceControl { access = RemoteServiceControl.AccessAllowed }
            },
            new RemoteEconomySnapshotResponse
            {
                profileState = new RemotePlayerState { profile = new RemotePlayerProfile { countryCode = snapshotCountry, languageCode = language } }
            },
            new RemoteBootstrapServerStateValidation(RemoteBootstrapServerStateStatus.ServerStateReady, true, true));
        typeof(BackendSession).GetMethod("MarkReady", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { result });
    }

    [Test]
    public void UpdateRotatesTheIconAndInterpolatesTheSliderWithItsUnscaledDelta()
    {
        RequirePositiveFrameDelta();
        Time.timeScale = 0f;
        CreateView("Startup motion main");
        // Set an observable step even when the test runner's current frame was unusually short or long.
        SetPrivate(view, "rotationDegreesPerSecond", 45f / Time.unscaledDeltaTime);
        SetPrivate(view, "progressPerSecond", 10f / Time.unscaledDeltaTime);
        Quaternion before = icon.localRotation;
        view.SetProgress(80f, "Preparing");

        InvokeUpdate();

        Assert.That(Quaternion.Angle(before, icon.localRotation), Is.EqualTo(45f).Within(0.05f));
        Assert.That(view.DisplayedProgress, Is.EqualTo(10f).Within(0.01f));
        Assert.That(view.DisplayedProgress, Is.LessThan(view.TargetProgress),
            "A new progress milestone must interpolate instead of jumping to its target.");
        Assert.That(slider.value, Is.EqualTo(view.DisplayedProgress));
        Assert.That(percentage.text, Is.EqualTo(Mathf.FloorToInt(view.DisplayedProgress) + "%"));
        Assert.That(Time.timeScale, Is.Zero);
        // A real next-frame check is also needed to distinguish scaled/unscaled delta after changing timeScale.
    }

    [Test]
    public void IncompletePreparationCapsProgressAt99AndNeverMovesItsTargetBackwards()
    {
        CreateView("Startup capped main");

        view.SetProgress(120f, "Preparing");
        Assert.That(view.TargetProgress, Is.EqualTo(99f));
        view.SetProgress(20f, "A later stage");
        Assert.That(view.TargetProgress, Is.EqualTo(99f));
        for (int index = 0; index < 12; index++) InvokeUpdate();

        Assert.That(view.DisplayedProgress, Is.LessThanOrEqualTo(99f));
        Assert.That(slider.value, Is.LessThanOrEqualTo(99f));
        Assert.That(percentage.text, Is.Not.EqualTo("100%"));
        Assert.That(view.IsVisible, Is.True);
        Assert.That(view.IsFailed, Is.False);
    }

    [Test]
    public void FailureFreezesExistingMotionAndProgressUntilANewAttemptResetsTheView()
    {
        RequirePositiveFrameDelta();
        CreateView("Startup failed main");
        SetPrivate(view, "progressPerSecond", 10f / Time.unscaledDeltaTime);
        view.SetProgress(80f, "Preparing");
        InvokeUpdate();
        Assert.That(view.DisplayedProgress, Is.GreaterThan(0f));

        view.ShowFailure(new InvalidOperationException("Isolated startup test failure"));
        float frozenProgress = view.DisplayedProgress;
        Quaternion frozenRotation = icon.localRotation;
        view.SetProgress(100f, "Must be ignored");
        for (int index = 0; index < 10; index++) InvokeUpdate();

        Assert.That(view.IsFailed, Is.True);
        Assert.That(view.DisplayedProgress, Is.EqualTo(frozenProgress));
        Assert.That(view.TargetProgress, Is.EqualTo(frozenProgress));
        Assert.That(Quaternion.Angle(icon.localRotation, frozenRotation), Is.LessThan(0.001f));
        Assert.That(GetPrivate<GameObject>(view, "errorPanel").activeSelf, Is.True);
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f));

        view.BeginAttempt(null, "Startup retry main");

        Assert.That(view.IsFailed, Is.False);
        Assert.That(view.DisplayedProgress, Is.Zero);
        Assert.That(view.TargetProgress, Is.Zero);
        Assert.That(percentage.text, Is.EqualTo("0%"));
        Assert.That(slider.value, Is.Zero);
        Assert.That(GetPrivate<GameObject>(view, "errorPanel").activeSelf, Is.False);
        Assert.That(view.IsVisible, Is.True);
        view.SetProgress(30f, "Retrying");
        InvokeUpdate();
        Assert.That(view.DisplayedProgress, Is.GreaterThan(0f), "A retry must resume interpolation.");
    }

    [Test]
    public void MainWaitsForInitializationThenShows100ForTheHoldBeforeFadingAndClosing()
    {
        Time.timeScale = 0f;
        Scene scene = SceneManager.CreateScene("Startup readiness " + Guid.NewGuid().ToString("N"));
        scenes.Add(scene);
        GameObject managerRoot = Own(new GameObject("Inactive startup data manager"));
        managerRoot.SetActive(false);
        SceneManager.MoveGameObjectToScene(managerRoot, scene);
        GameDataSaveManager manager = managerRoot.AddComponent<GameDataSaveManager>();
        SetPrivate(manager, "loadAllOnStart", false);
        var initialization = GetPrivate<TaskCompletionSource<PlayerDataOperationResult>>(manager, "initializationCompletion");
        initializations.Add(initialization);
        Assert.That(manager.InitializationTask.IsCompleted, Is.False);
        Assert.That(manager.gameObject.activeInHierarchy, Is.False,
            "The fake manager must stay inactive so Awake/Start cannot create a coordinator or load real data.");
        CreateView(scene.name);
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        Assert.That(GetPrivate<float>(view, "completionHoldSeconds"), Is.EqualTo(0.2f));
        Task complete = (Task)typeof(BackendStartupLoadingView)
            .GetMethod("CompleteAfterMainAsync", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(view, new object[] { scene, GetPrivate<int>(view, "attempt") });
        completions.Add(complete);

        PumpFor(0.06f);

        Assert.That(manager.InitializationTask.IsCompleted, Is.False);
        Assert.That(complete.IsCompleted, Is.False);
        Assert.That(view.TargetProgress, Is.EqualTo(95f));
        Assert.That(view.DisplayedProgress, Is.LessThanOrEqualTo(95f));
        Assert.That(percentage.text, Is.Not.EqualTo("100%"));
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
        Assert.That(view.IsVisible, Is.True);

        initialization.SetResult(new PlayerDataOperationResult(PlayerDataOperation.Load, PlayerDataDomain.All, true, 1));
        PumpUntil(() => view.TargetProgress == 100f);
        // Isolate readiness and real-time hold/fade from the current test frame's cached delta.
        // The interpolation test above covers the Update-driven display; the fake manager never runs a load.
        SetPrivate(view, "<DisplayedProgress>k__BackingField", 100f);
        typeof(BackendStartupLoadingView).GetMethod("RenderProgress", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(view, null);
        Tick();
        var visibleAt100 = Stopwatch.StartNew();

        Assert.That(percentage.text, Is.EqualTo("100%"));
        Assert.That(slider.value, Is.EqualTo(100f));
        PumpFor(0.1f);
        Assert.That(view.IsVisible, Is.True);
        Assert.That(complete.IsCompleted, Is.False);
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f), "The full 100% state must hold before fading.");

        PumpUntil(() => canvasGroup.alpha < 1f);

        Assert.That(visibleAt100.Elapsed.TotalSeconds, Is.GreaterThanOrEqualTo(0.17d),
            "The completion hold must last 0.2 seconds; allow only a small scheduling tolerance.");
        Assert.That(canvasGroup.alpha, Is.GreaterThan(0f));
        Assert.That(view.IsVisible, Is.True, "The input blocker must remain active during the fade.");
        PumpUntil(() => complete.IsCompleted);
        complete.GetAwaiter().GetResult();

        Assert.That(view.IsVisible, Is.False);
        Assert.That(canvasGroup.gameObject.activeSelf, Is.False);
        Assert.That(canvasGroup.blocksRaycasts, Is.False);
        Assert.That(BackendStartupLoadingView.Current, Is.Null);
        Assert.That(manager.gameObject.activeInHierarchy, Is.False);
        Assert.That(Time.timeScale, Is.Zero);
    }

    void CreateView(string sceneName)
    {
        GameObject canvasRoot = Own(new GameObject("Startup test canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup)));
        canvasRoot.SetActive(false);
        canvasGroup = canvasRoot.GetComponent<CanvasGroup>();
        canvasRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        RectTransform title = CreateRect("Title_Loading", canvasRoot.transform);
        RectTransform iconParent = CreateRect("Loading", title);
        icon = CreateRect("Loading icon", iconParent);
        RectTransform sliderRoot = CreateRect("Slider_Basic04_Orange", title);
        slider = sliderRoot.gameObject.AddComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.interactable = false;
        percentage = CreateText("Percentage", sliderRoot);
        TMP_Text version = CreateText("Text_Ver", title);
        view = title.gameObject.AddComponent<BackendStartupLoadingView>();
        SetPrivate(view, "loadingIcon", icon);
        SetPrivate(view, "progressSlider", slider);
        SetPrivate(view, "percentageText", percentage);
        SetPrivate(view, "versionText", version);
        SetPrivate(view, "messageFont", TMP_Settings.defaultFontAsset);
        canvasRoot.SetActive(true);
        view.BeginAttempt(null, sceneName);
        Assert.That(BackendStartupLoadingView.Current, Is.SameAs(view));
        Assert.That(view.IsVisible, Is.True);
    }

    static RectTransform CreateRect(string name, Transform parent)
    {
        var result = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        result.SetParent(parent, false);
        return result;
    }

    static TMP_Text CreateText(string name, Transform parent)
    {
        RectTransform root = CreateRect(name, parent);
        TMP_Text text = root.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        return text;
    }

    GameObject Own(GameObject target) { owned.Add(target); return target; }

    static void RequirePositiveFrameDelta()
    {
        if (Time.unscaledDeltaTime <= 0f)
            Assert.Ignore("Run the motion check after a real Play Mode frame supplies a positive unscaled delta.");
    }

    static void ResetBackendSession() => typeof(BackendSession)
        .GetMethod("ResetForApplicationLaunch", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);

    static T GetPrivate<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

    static void SetPrivate(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    void InvokeUpdate() => typeof(BackendStartupLoadingView)
        .GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, null);

    void Tick()
    {
        if (view != null && view.IsVisible) InvokeUpdate();
        context.DrainFrame();
    }

    void PumpUntil(Func<bool> completed)
    {
        var timer = Stopwatch.StartNew();
        while (!completed())
        {
            Tick();
            if (timer.ElapsedMilliseconds > 3000)
                Assert.Fail("Startup readiness/presentation did not complete while Unity continuations were pumped.");
            Thread.Sleep(1);
        }
    }

    void PumpFor(float seconds)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds < seconds) { Tick(); Thread.Sleep(1); }
    }

    sealed class FramePumpContext : SynchronizationContext
    {
        readonly Queue<Action> pending = new();
        public override void Post(SendOrPostCallback callback, object value)
        {
            lock (pending) pending.Enqueue(() => callback(value));
        }
        public void DrainFrame()
        {
            int count;
            lock (pending) count = pending.Count;
            for (int index = 0; index < count; index++)
            {
                Action action;
                lock (pending) action = pending.Dequeue();
                action();
            }
        }
    }
}
#endif
