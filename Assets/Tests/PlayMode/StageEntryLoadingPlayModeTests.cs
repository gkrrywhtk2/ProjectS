#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class StageEntryLoadingPlayModeTests
{
    readonly List<GameObject> owned = new();
    SynchronizationContext previousContext;
    FramePumpContext context;
    float previousTimeScale;

    [SetUp]
    public void SetUp()
    {
        if (!Application.isPlaying) Assert.Ignore("Run stage entry loading lifecycle checks in Play Mode.");
        previousTimeScale = Time.timeScale;
        previousContext = SynchronizationContext.Current;
        context = new FramePumpContext();
        SynchronizationContext.SetSynchronizationContext(context);
#if UNITY_EDITOR
        var view = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/StageEntryLoading.prefab"));
        owned.Add(view);
#endif
    }

    [TearDown]
    public void TearDown()
    {
        foreach (StageEntryLoading loading in Object.FindObjectsByType<StageEntryLoading>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (loading != null) loading.Cancel();
        context?.DrainFrame();
        foreach (GameObject target in owned)
            if (target != null) Object.DestroyImmediate(target);
        owned.Clear();
        Time.timeScale = previousTimeScale;
        SynchronizationContext.SetSynchronizationContext(previousContext);
    }

    [Test]
    public void EnergySpendFloatsFromTheAmountAndFinishesBeforeCoverWhilePaused()
    {
        Time.timeScale = 0f;
        TMPro.TMP_Text source = CreateEnergyAmount();
        StageEntryLoading loading = StageEntryLoading.Create();
        Image blackout = GetPrivate<Image>(loading, "blackout");
        Image silhouette = GetPrivate<Image>(loading, "silhouette");
        Assert.That(blackout.color.a, Is.Zero, "Admission must keep the menu visible.");
        Assert.That(blackout.raycastTarget, Is.True, "Admission must block repeat entry and menu navigation.");
        var sourceColor = source.color;
        var sourceMaterial = source.fontSharedMaterial;

        Task cover = loading.CoverAsync(source, 5);
        var spend = loading.transform.Find("EnergySpend").GetComponent<TMPro.TMP_Text>();
        Assert.That(spend.text, Is.EqualTo("-5"));
        Assert.That(spend.color.b, Is.GreaterThan(spend.color.r));
        Assert.That(spend.raycastTarget, Is.False);
        Vector2 sourcePosition = RectTransformUtility.WorldToScreenPoint(null,
            source.rectTransform.TransformPoint(source.textBounds.center));
        Vector2 effectPosition = RectTransformUtility.WorldToScreenPoint(null, spend.rectTransform.position);
        Assert.That(Vector2.Distance(sourcePosition, effectPosition), Is.LessThan(1f),
            "Different canvas scales must still place the cost over the owned amount.");
        float originY = spend.rectTransform.anchoredPosition.y;
        PumpUntil(() => spend.alpha < 0.6f);
        Assert.That(spend.alpha, Is.GreaterThan(0f));
        Assert.That(spend.rectTransform.anchoredPosition.y, Is.GreaterThan(originY));
        Assert.That(silhouette.rectTransform.localScale, Is.EqualTo(Vector3.zero));
        Assert.That(blackout.color.a, Is.Zero, "The cover must wait for the complete evaporation.");
        PumpUntil(() => !spend.gameObject.activeSelf);
        Assert.That(spend.alpha, Is.Zero);
        Assert.That(cover.IsCompleted, Is.False, "The existing cover follows the cost animation.");
        PumpUntil(() => cover.IsCompleted);
        cover.GetAwaiter().GetResult();
        Assert.That(blackout.color, Is.EqualTo(Color.black));
        Assert.That(source.text, Is.EqualTo("0/30"));
        Assert.That(source.color, Is.EqualTo(sourceColor));
        Assert.That(source.fontSharedMaterial, Is.SameAs(sourceMaterial));
        Assert.That(Time.timeScale, Is.Zero);
        loading.Cancel();
    }

    [Test]
    public void CancelingDuringEnergySpendReleasesInputAndRemovesTheFloatingText()
    {
        TMPro.TMP_Text source = CreateEnergyAmount();
        using var cancellation = new CancellationTokenSource();
        StageEntryLoading loading = StageEntryLoading.Create(cancellation.Token);
        Task cover = loading.CoverAsync(source, 5);
        GameObject spend = loading.transform.Find("EnergySpend").gameObject;

        cancellation.Cancel();
        PumpUntil(() => cover.IsCompleted);

        Assert.Catch<OperationCanceledException>(() => cover.GetAwaiter().GetResult());
        Assert.That(spend == null || !spend.activeInHierarchy, Is.True);
        AssertNoActiveOverlay();
        Assert.That(source.text, Is.EqualTo("0/30"));
        StageEntryLoading retry = StageEntryLoading.Create();
        Assert.That(retry.gameObject.activeInHierarchy, Is.True);
        Assert.That(retry.transform.Find("EnergySpend").gameObject.activeSelf, Is.False);
        retry.Cancel();
    }

    [Test]
    public void TipKeepsItsBodyFontAndAutosizingAcrossLanguageRefreshes()
    {
        Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync();
        PumpUntil(() => begin.IsCompleted);
        StageEntryLoading loading = begin.GetAwaiter().GetResult();
        var tip = GetPrivate<TMPro.TMP_Text>(loading, "tipText");
        foreach (string code in new[] { "ko", "en", "ja" })
        {
            typeof(StageEntryLoading).GetMethod("RefreshText", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(loading, new object[] { code });
            Assert.That(tip.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, code)));
            Assert.That(tip.enableAutoSizing, Is.True);
            Assert.That(tip.fontSizeMin, Is.EqualTo(code == "ko" ? 36f : code == "en" ? 34.2f : 34f).Within(.01f));
            Assert.That(tip.fontSizeMax, Is.EqualTo(code == "ko" ? 40 : code == "en" ? 38 : 36));
            Assert.That(tip.text, Is.Not.Empty);
        }
        loading.Cancel();
    }

    [Test]
    public void CoverAndRevealFinishWhileGameplayTimeIsPausedAndReleaseInput()
    {
        Time.timeScale = 0f;
        Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync();
        PumpUntil(() => begin.IsCompleted);
        StageEntryLoading loading = begin.GetAwaiter().GetResult();
        Assert.That(loading, Is.Not.Null);
        Assert.That(loading.gameObject.activeInHierarchy, Is.True);
        Canvas canvas = loading.GetComponent<Canvas>();
        Assert.That(canvas, Is.Not.Null);
        Assert.That(canvas.sortingOrder, Is.EqualTo(32760));
        Assert.That(loading.GetComponent<GraphicRaycaster>(), Is.Not.Null);
        Assert.That(Array.Exists(loading.GetComponentsInChildren<Graphic>(), graphic => graphic.raycastTarget), Is.True,
            "The entrance must prevent clicks reaching the hidden menu or battle.");

        Task complete = loading.CompleteAsync();
        PumpUntil(() => complete.IsCompleted);
        complete.GetAwaiter().GetResult();

        Assert.That(loading == null || !loading.gameObject.activeInHierarchy, Is.True,
            "The overlay must stop intercepting input as soon as reveal completes.");
        Assert.That(Time.timeScale, Is.Zero, "The transition must not change the combat pause state.");
    }

    [Test]
    public void FastPreparationKeepsTheFullyVisibleTipForOneSecondBeforeRevealing()
    {
        Time.timeScale = 0f;
        Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync();
        PumpUntil(() => begin.IsCompleted);
        StageEntryLoading loading = begin.GetAwaiter().GetResult();
        StageEntryLoadingStyle style = GetPrivate<StageEntryLoadingStyle>(loading, "style");
        CanvasGroup tip = GetPrivate<CanvasGroup>(loading, "loadingGroup");
        Assert.That(style.minimumDisplaySeconds, Is.GreaterThanOrEqualTo(1f));
        var visibleTime = System.Diagnostics.Stopwatch.StartNew();

        Task complete = loading.CompleteAsync();
        PumpUntil(() => visibleTime.Elapsed.TotalSeconds >= style.minimumDisplaySeconds * 0.5f);
        Assert.That(tip.alpha, Is.EqualTo(1f), "The tip must stay fully visible during its minimum reading time.");
        Assert.That(complete.IsCompleted, Is.False);
        PumpUntil(() => tip.alpha < 1f);

        Assert.That(visibleTime.Elapsed.TotalSeconds, Is.GreaterThanOrEqualTo(style.minimumDisplaySeconds - 0.025f),
            "The cover and reveal animations must not count toward the one-second reading time.");
        PumpUntil(() => complete.IsCompleted);
        complete.GetAwaiter().GetResult();
        Assert.That(Time.timeScale, Is.Zero);
        AssertNoActiveOverlay();
    }

    [Test]
    public void SlowPreparationStartsRevealingImmediatelyAfterItsReadingTimeAlreadyElapsed()
    {
        Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync();
        PumpUntil(() => begin.IsCompleted);
        StageEntryLoading loading = begin.GetAwaiter().GetResult();
        StageEntryLoadingStyle style = GetPrivate<StageEntryLoadingStyle>(loading, "style");
        CanvasGroup tip = GetPrivate<CanvasGroup>(loading, "loadingGroup");
        SetPrivate(loading, "loadingShownAt", Time.realtimeSinceStartup - style.minimumDisplaySeconds - 2f);
        var completionTime = System.Diagnostics.Stopwatch.StartNew();

        Task complete = loading.CompleteAsync();
        PumpUntil(() => tip.alpha < 1f);

        Assert.That(completionTime.Elapsed.TotalSeconds, Is.LessThan(style.minimumDisplaySeconds * 0.5f),
            "A long preparation must not add a fresh one-second wait before the reveal.");
        PumpUntil(() => complete.IsCompleted);
        complete.GetAwaiter().GetResult();
        AssertNoActiveOverlay();
    }

    [Test]
    public void CancelingDuringTheMinimumReadingTimeImmediatelyReleasesInput()
    {
        Time.timeScale = 0f;
        Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync();
        PumpUntil(() => begin.IsCompleted);
        StageEntryLoading loading = begin.GetAwaiter().GetResult();
        CanvasGroup tip = GetPrivate<CanvasGroup>(loading, "loadingGroup");
        using var cancellation = new CancellationTokenSource();
        Task complete = loading.CompleteAsync(cancellation.Token);
        var readingTime = System.Diagnostics.Stopwatch.StartNew();
        PumpUntil(() => readingTime.Elapsed.TotalSeconds >= 0.1f);
        Assert.That(tip.alpha, Is.EqualTo(1f));
        Assert.That(complete.IsCompleted, Is.False);

        cancellation.Cancel();
        var cancellationTime = System.Diagnostics.Stopwatch.StartNew();
        PumpUntil(() => complete.IsCompleted);

        Assert.Catch<OperationCanceledException>(() => complete.GetAwaiter().GetResult());
        Assert.That(cancellationTime.Elapsed.TotalSeconds, Is.LessThan(0.5f),
            "Cancellation must not wait for the remaining minimum display time.");
        AssertNoActiveOverlay();
        Assert.That(Time.timeScale, Is.Zero);
    }

    [Test]
    public void CancelingDuringCoverRemovesTheBlockingOverlay()
    {
        using var cancellation = new CancellationTokenSource();
        Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync(cancellation.Token);
        cancellation.Cancel();
        PumpUntil(() => begin.IsCompleted);

        Assert.That(begin.IsCanceled || begin.IsFaulted, Is.True);
        Assert.Catch<OperationCanceledException>(() => begin.GetAwaiter().GetResult());
        AssertNoActiveOverlay();
    }

    [Test]
    public void CompleteKeepsTheCoverUntilBackendLoadingFinishes()
    {
        GameObject backendRoot = new GameObject("Stage entry backend loading", typeof(RectTransform));
        owned.Add(backendRoot);
        backendRoot.SetActive(false);
        backendRoot.AddComponent<PlayLoading>();
        IDisposable backendRequest = null;
        try
        {
            Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync();
            PumpUntil(() => begin.IsCompleted);
            StageEntryLoading loading = begin.GetAwaiter().GetResult();
            backendRequest = PlayLoading.BeginBackendRequest();
            Assert.That(backendRoot.activeInHierarchy, Is.True);

            Task complete = loading.CompleteAsync();
            for (int i = 0; i < 20; i++) Tick();
            Assert.That(complete.IsCompleted, Is.False);
            Assert.That(loading.gameObject.activeInHierarchy, Is.True);

            backendRequest.Dispose();
            backendRequest = null;
            PumpUntil(() => complete.IsCompleted);
            complete.GetAwaiter().GetResult();
            AssertNoActiveOverlay();
        }
        finally { backendRequest?.Dispose(); }
    }

    [Test]
    public void CancelingWhileWaitingForBackendLoadingAllowsANewEntrance()
    {
        GameObject backendRoot = new GameObject("Stage entry pending backend", typeof(RectTransform));
        owned.Add(backendRoot);
        backendRoot.SetActive(false);
        backendRoot.AddComponent<PlayLoading>();
        IDisposable backendRequest = null;
        try
        {
            Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync();
            PumpUntil(() => begin.IsCompleted);
            StageEntryLoading loading = begin.GetAwaiter().GetResult();
            backendRequest = PlayLoading.BeginBackendRequest();
            using var cancellation = new CancellationTokenSource();
            Task complete = loading.CompleteAsync(cancellation.Token);
            Tick();
            cancellation.Cancel();
            PumpUntil(() => complete.IsCompleted);
            Assert.Catch<OperationCanceledException>(() => complete.GetAwaiter().GetResult());
            AssertNoActiveOverlay();

            backendRequest.Dispose();
            backendRequest = null;
            Task<StageEntryLoading> retry = StageEntryLoading.BeginAsync();
            PumpUntil(() => retry.IsCompleted);
            StageEntryLoading replacement = retry.GetAwaiter().GetResult();
            Assert.That(replacement, Is.Not.Null);
            replacement.Cancel();
            AssertNoActiveOverlay();
        }
        finally { backendRequest?.Dispose(); }
    }

    [Test]
    public void AnotherEntranceCancelsTheOldCoverAndLeavesOneInputBlocker()
    {
        Task<StageEntryLoading> first = StageEntryLoading.BeginAsync();
        Task<StageEntryLoading> second = StageEntryLoading.BeginAsync();
        PumpUntil(() => first.IsCompleted && second.IsCompleted);
        Assert.Catch<OperationCanceledException>(() => first.GetAwaiter().GetResult());
        StageEntryLoading replacement = second.GetAwaiter().GetResult();
        Assert.That(replacement, Is.Not.Null);
        int active = 0;
        foreach (StageEntryLoading overlay in Object.FindObjectsByType<StageEntryLoading>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (overlay.gameObject.activeInHierarchy) active++;
        Assert.That(active, Is.EqualTo(1));
        replacement.Cancel();
        AssertNoActiveOverlay();
    }

    [Test]
    public void RepeatedEntrancesReuseTheSceneHierarchyAndEnergyLabel()
    {
        StageEntryLoading first = StageEntryLoading.Create();
        int rootId = first.GetInstanceID();
        var ids = Array.ConvertAll(first.GetComponentsInChildren<Transform>(true), t => t.GetInstanceID());
        for (int i = 0; i < 20; i++)
        {
            first.Cancel();
            StageEntryLoading next = StageEntryLoading.Create();
            Assert.That(next.GetInstanceID(), Is.EqualTo(rootId));
            Assert.That(Array.ConvertAll(next.GetComponentsInChildren<Transform>(true), t => t.GetInstanceID()), Is.EqualTo(ids));
            Assert.That(next.transform.Find("EnergySpend").gameObject.activeSelf, Is.False);
        }
        first.Cancel();
    }

    [Test]
    public void CanceledTokenDoesNotCreateAnEntrance()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Task<StageEntryLoading> begin = StageEntryLoading.BeginAsync(cancellation.Token);
        PumpUntil(() => begin.IsCompleted);
        Assert.Catch<OperationCanceledException>(() => begin.GetAwaiter().GetResult());
        AssertNoActiveOverlay();
    }

#if UNITY_EDITOR
    [Test]
    public void StyleUsesExistingDownloadedArtworkAndHasTipsForAllThreeLanguages()
    {
        StageEntryLoadingStyle style = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath);
        Assert.That(style, Is.Not.Null);
        foreach (Sprite sprite in new[] { style.fallbackHero, style.background, style.loadingIndicator })
        {
            Assert.That(sprite, Is.Not.Null);
            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(sprite), Does.StartWith("Assets/AssetDownloads/"));
        }
        Assert.That(style.font, Is.Not.Null);
        Assert.That(UnityEditor.AssetDatabase.GetAssetPath(style.font), Does.StartWith("Assets/"));
        Assert.That(style.tips, Is.Not.Null.And.Not.Empty);
        foreach (StageEntryTip tip in style.tips)
        {
            Assert.That(tip, Is.Not.Null);
            Assert.That(tip.korean, Is.Not.Null.And.Not.Empty);
            Assert.That(tip.english, Is.Not.Null.And.Not.Empty);
            Assert.That(tip.japanese, Is.Not.Null.And.Not.Empty);
        }
    }
#endif

    TMPro.TMP_Text CreateEnergyAmount()
    {
        var canvasRoot = new GameObject("Energy amount canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        owned.Add(canvasRoot);
        canvasRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(600f, 1300f);
        var root = new GameObject("Owned energy", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
        root.transform.SetParent(canvasRoot.transform, false);
        var source = root.GetComponent<TMPro.TMP_Text>();
        source.font = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath).font;
        source.fontSize = 25f;
        source.text = "0/30";
        source.alignment = TMPro.TextAlignmentOptions.Center;
        source.rectTransform.anchoredPosition = new Vector2(125f, 200f);
        source.rectTransform.sizeDelta = new Vector2(100f, 40f);
        return source;
    }

    static T GetPrivate<T>(object target, string field) =>
        (T)target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

    static void SetPrivate(object target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    static void AssertNoActiveOverlay()
    {
        foreach (StageEntryLoading overlay in Object.FindObjectsByType<StageEntryLoading>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Assert.That(overlay.gameObject.activeInHierarchy, Is.False,
                "Finished or canceled entrance overlays must release input immediately.");
    }

    void PumpUntil(Func<bool> completed)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (!completed())
        {
            Tick();
            if (timer.ElapsedMilliseconds > 3000)
                Assert.Fail("The stage entrance did not finish while Unity continuations were pumped with gameplay time paused.");
            Thread.Sleep(1);
        }
        context.DrainFrame();
    }

    void Tick() => context.DrainFrame();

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
            for (int i = 0; i < count; i++)
            {
                Action action;
                lock (pending) action = pending.Dequeue();
                action();
            }
        }
    }
}
#endif
