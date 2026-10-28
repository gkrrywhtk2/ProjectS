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
            Assert.That(tip.fontSizeMin, Is.EqualTo(30));
            Assert.That(tip.fontSizeMax, Is.EqualTo(42));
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
