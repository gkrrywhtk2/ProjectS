#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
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
    Locale previousLocale;
    bool localeChanged;

    [SetUp]
    public void SetUp()
    {
        if (!Application.isPlaying) Assert.Ignore("Run startup presentation checks in Play Mode.");
        previousTimeScale = Time.timeScale;
        previousContext = SynchronizationContext.Current;
        context = new FramePumpContext();
        SynchronizationContext.SetSynchronizationContext(context);
        ResetBackendSession();
        typeof(BackendSession).GetMethod("MarkBypassed", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, null);
    }

    [TearDown]
    public void TearDown()
    {
        if (context == null) return;
        try
        {
            if (view != null) view.Close();
            StartupInputGuard.Current?.Release();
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
            if (localeChanged)
            {
                LocalizationSettings.SelectedLocale = previousLocale;
                LocalizationSettings.InitializationOperation.WaitForCompletion();
            }
            ResetBackendSession();
        }
        finally
        {
            owned.Clear();
            scenes.Clear();
            completions.Clear();
            initializations.Clear();
            logos.Clear();
            localeChanged = false;
            Time.timeScale = previousTimeScale;
            SynchronizationContext.SetSynchronizationContext(previousContext);
            context = null;
        }
    }

    [Test]
    public void StartupPresentationControlsTheActualAudioContext()
    {
        var audio = ProjectS.Audio.GameAudioService.Instance;
        Assert.That(audio, Is.Not.Null);
        var bridge = audio.GetComponent<AudioStateBridge>();
        Assert.That(bridge, Is.Not.Null);
        bridge.BindScene(SceneManager.GetActiveScene());
        CreateView("Startup audio main");
        Assert.That(audio.Context, Is.EqualTo(ProjectS.Audio.AudioContext.None));

        view.ShowTitleForInput();
        Assert.That(audio.Context, Is.EqualTo(ProjectS.Audio.AudioContext.Title));
        view.BeginAttempt(null, "Startup audio main");
        Assert.That(audio.Context, Is.EqualTo(ProjectS.Audio.AudioContext.None));
        Assert.That(audio.ActiveVoiceCount, Is.Zero);

        view.ShowTitleForInput();
        Assert.That(audio.Context, Is.EqualTo(ProjectS.Audio.AudioContext.Title));
        view.ShowFailure(new InvalidOperationException("Startup audio failure"));
        Assert.That(audio.Context, Is.EqualTo(ProjectS.Audio.AudioContext.None));
        Assert.That(audio.ActiveVoiceCount, Is.Zero);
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

    public System.Collections.IEnumerator KnownProgressAndFailureFollowLocaleWithoutRestartingTheAttempt()
    {
        SelectLocale("ko"); CreateView("Startup localization main");
        view.BeginAttempt(null, "Startup localization main");
        view.SetProgressKey(40, "system.loading.server");
        int attempt = GetPrivate<int>(view, "attempt");
        foreach (string code in new[] { "en", "ja", "ko" })
        {
            SelectLocale(code);
            for (int frame = 0; frame < 30 && GetPrivate<TMP_Text>(view, "statusText").text != SystemUiCopy.Get("system.loading.server"); frame++)
            { context.DrainFrame(); yield return null; }
            Assert.That(GetPrivate<TMP_Text>(view, "statusText").text, Is.EqualTo(SystemUiCopy.Get("system.loading.server")));
            Assert.That(GetPrivate<TMP_Text>(view, "statusText").alignment, Is.EqualTo(TextAlignmentOptions.Center));
            yield return CaptureTitle("progress-" + code);
        }
        view.ShowFailure(new InvalidOperationException("Isolated localization failure"));
        float frozen = view.DisplayedProgress;
        foreach (string code in new[] { "en", "ja", "ko" })
        {
            SelectLocale(code);
            context.DrainFrame(); yield return null; context.DrainFrame(); yield return null;
            foreach (string field in new[] { "errorTitle", "errorBody", "actionText" })
            {
                var text = GetPrivate<TMP_Text>(view, field); text.ForceMeshUpdate(true, true);
                Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(text.GetComponent<UiTextStyle>().Role, code)));
                Assert.That(text.isTextOverflowing, Is.False, code + ": " + text.text);
                Assert.That(text.alignment, Is.EqualTo(TextAlignmentOptions.Center));
            }
            Assert.That(GetPrivate<int>(view, "attempt"), Is.EqualTo(attempt));
            Assert.That(view.DisplayedProgress, Is.EqualTo(frozen));
            Assert.That(view.IsFailed, Is.True);
            yield return CaptureTitle("failure-" + code);
        }

        view.BeginAttempt(null, "Startup localization main");
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        SetPrivate(view, "completionHoldSeconds", 0f);
        StartWaiting();
        ShowDisplayedProgress(100f);
        PumpUntil(() => view.IsWaitingForStart);
        var prompt = GetPrivate<TMP_Text>(view, "tapPrompt");
        foreach (string code in new[] { "en", "ja", "ko" })
        {
            SelectLocale(code);
            context.DrainFrame(); yield return null; context.DrainFrame(); yield return null;
            var table = LocalizationSettings.StringDatabase.GetTable(BackendStartupLoadingView.TapToStartTable);
            Assert.That(prompt.text, Is.EqualTo(table.GetEntry(BackendStartupLoadingView.TapToStartKey).LocalizedValue), code);
            Assert.That(prompt.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Action, code)));
            Assert.That(prompt.isTextOverflowing, Is.False, code);
            yield return CaptureTitle("ready-" + code);
        }
    }

    static System.Collections.IEnumerator CaptureTitle(string name)
    {
        yield return new WaitForEndOfFrame();
        var frame = ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            System.IO.Directory.CreateDirectory("Logs/TitleLoading");
            System.IO.File.WriteAllBytes("Logs/TitleLoading/" + name + ".png", frame.EncodeToPNG());
        }
        finally { Object.DestroyImmediate(frame); }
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
    public void StartIgnoresEarlyTapsAndClosesImmediatelyAfterOneLaterFrameApproval()
    {
        Time.timeScale = 0f;
        CreateView("Startup start approval main");
        SetPrivate(view, "minimumDisplaySeconds", 0.16f);
        Button tapButton = GetPrivate<Button>(view, "tapButton");
        TMP_Text tapPrompt = GetPrivate<TMP_Text>(view, "tapPrompt");
        Assert.That(view.TryStartGame(), Is.False);
        Assert.That(StartupInputGuard.Current, Is.Null, "An early tap must not install the post-start input guard.");
        Assert.That(tapButton.gameObject.activeSelf, Is.False);
        Assert.That(tapPrompt.gameObject.activeSelf, Is.False);
        view.SetProgress(99f, "Still preparing");
        Assert.That(view.TryStartGame(), Is.False, "Progress milestones alone cannot authorize entry.");
        Scene activeScene = SceneManager.GetActiveScene();
        SetPrivate(view, "shownAt", Time.realtimeSinceStartup);
        var readinessTime = Stopwatch.StartNew();

        Task approval = StartWaiting();

        Assert.That(view.IsWaitingForStart, Is.False);
        Assert.That(view.IsTitleAudioReady, Is.False, "Startup loading must remain silent.");
        Assert.That(view.TryStartGame(), Is.False, "The target reaching 100 must not make an undisplayed 100 ready.");
        ShowDisplayedProgress(100f);
        PumpFor(0.06f);
        Assert.That(view.IsWaitingForStart, Is.False, "The minimum display and completion hold must finish first.");
        Assert.That(approval.IsCompleted, Is.False);
        Assert.That(view.TryStartGame(), Is.False);
        PumpUntil(() => view.IsWaitingForStart);
        Assert.That(view.IsTitleAudioReady, Is.True, "The revealed title permits its BGM.");

        Assert.That(readinessTime.Elapsed.TotalSeconds, Is.GreaterThanOrEqualTo(0.31d),
            "The configured 0.16-second minimum display and 0.2-second completion hold both apply.");
        Assert.That(slider.value, Is.EqualTo(100f));
        Assert.That(percentage.text, Is.EqualTo("100%"));
        Assert.That(tapButton.gameObject.activeInHierarchy, Is.True);
        Assert.That(tapPrompt.gameObject.activeInHierarchy, Is.True);
        Assert.That(tapPrompt.text, Is.Not.Empty);
        RectTransform tapSurface = (RectTransform)tapButton.transform;
        Assert.That(tapSurface.anchorMin, Is.EqualTo(Vector2.zero));
        Assert.That(tapSurface.anchorMax, Is.EqualTo(Vector2.one));
        Assert.That(tapSurface.offsetMin, Is.EqualTo(Vector2.zero));
        Assert.That(tapSurface.offsetMax, Is.EqualTo(Vector2.zero));
        Assert.That(tapButton.targetGraphic.raycastTarget, Is.True);
        Assert.That(icon.parent.gameObject.activeSelf, Is.False);
        Assert.That(slider.gameObject.activeSelf, Is.False);
        Assert.That(GetPrivate<TMP_Text>(view, "statusText").gameObject.activeSelf, Is.False);
        Assert.That(view.TryStartGame(), Is.False, "Input from the frame that revealed the prompt must be ignored.");
        Assert.That(StartupInputGuard.Current, Is.Null);
        PumpFor(0.06f);
        Assert.That(approval.IsCompleted, Is.False, "A prepared title must wait for approval instead of entering automatically.");
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(activeScene));
        Assert.That(view.IsVisible, Is.True);
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
        Assert.That(canvasGroup.blocksRaycasts, Is.True);

        // NUnit's synchronous frame pump does not advance Unity's frame counter.
        SetPrivate(view, "readyFrame", Time.frameCount - 1);
        Assert.That(GetPrivate<float>(view, "postStartInputBlockSeconds"), Is.EqualTo(0.5f));
        double tapAt = Time.realtimeSinceStartupAsDouble;
        Assert.That(view.TryStartGame(), Is.True);
        Assert.That(view.IsTitleAudioReady, Is.False, "Leaving the title stops title audio before the next screen.");
        StartupInputGuard guard = StartupInputGuard.Current;
        Assert.That(guard, Is.SameAs(GetPrivate<StartupInputGuard>(view, "inputGuard")));
        Assert.That(guard.gameObject.activeInHierarchy, Is.True);
        Assert.That(GetPrivate<double>(guard, "releaseAfter"), Is.GreaterThanOrEqualTo(tapAt + 0.49d),
            "The accepted start tap must block Main input for at least the default half-second interval.");
        Assert.That(view.IsVisible, Is.False, "The tap must reveal the prepared Main synchronously.");
        Assert.That(canvasGroup.gameObject.activeSelf, Is.False);
        Assert.That(guard.gameObject.activeInHierarchy, Is.True,
            "The transparent input guard must survive closing the visual startup canvas.");
        Assert.That(canvasGroup.blocksRaycasts, Is.False);
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f), "Entering Main must not start a second fade/loading phase.");
        Assert.That(BackendStartupLoadingView.Current, Is.Null);
        Assert.That(view.TryStartGame(), Is.False, "One prompt must authorize only one transition.");
        PumpUntil(() => approval.IsCompleted);
        approval.GetAwaiter().GetResult();

        Assert.That(view.IsWaitingForStart, Is.False);
        Assert.That(tapButton.gameObject.activeSelf, Is.False);
        Assert.That(tapPrompt.gameObject.activeSelf, Is.False);
        Assert.That(icon.parent.gameObject.activeSelf, Is.False, "The spinner must stay hidden after the tap.");
        Assert.That(slider.gameObject.activeSelf, Is.False);
        Assert.That(GetPrivate<TMP_Text>(view, "statusText").gameObject.activeSelf, Is.False);
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(activeScene), "The tap must not initiate another scene transition.");
    }

    [TestCase("ko", "아무곳이나 탭하여 게임시작")]
    [TestCase("en", "Tap anywhere to start")]
    [TestCase("ja", "画面をタップしてゲーム開始")]
    public void ReadyPromptUsesTheSelectedLocaleAndRemainsVisibleWithGameplayPaused(string language, string expectedPrompt)
    {
        Time.timeScale = 0f;
        SelectLocale(language);
        CreateView("Startup localized start main");
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        SetPrivate(view, "completionHoldSeconds", 0f);
        Task approval = StartWaiting();
        ShowDisplayedProgress(100f);
        PumpUntil(() => view.IsWaitingForStart);

        TMP_Text prompt = GetPrivate<TMP_Text>(view, "tapPrompt");
        Assert.That(prompt.text, Is.EqualTo(expectedPrompt));
        PumpFor(0.04f);
        Assert.That(prompt.gameObject.activeInHierarchy, Is.True);
        Assert.That(view.IsWaitingForStart, Is.True);
        Assert.That(approval.IsCompleted, Is.False);
        Assert.That(view.IsVisible, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
    }

    [Test]
    public void ReadyPromptPulsesUpAndDownWithUnscaledTimeWhileGameplayIsPaused()
    {
        RequirePositiveFrameDelta();
        Time.timeScale = 0f;
        CreateView("Startup pulsing prompt main");
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        SetPrivate(view, "completionHoldSeconds", 0f);
        Assert.That(GetPrivate<float>(view, "promptPulseScale"), Is.EqualTo(1.06f));
        Assert.That(GetPrivate<float>(view, "promptPulseSeconds"), Is.EqualTo(1.6f));
        float pulsePeriod = Mathf.Max(0.1f, Time.unscaledDeltaTime * 8f);
        SetPrivate(view, "promptPulseSeconds", pulsePeriod);
        Task approval = StartWaiting();
        ShowDisplayedProgress(100f);
        PumpUntil(() => view.IsWaitingForStart);
        TMP_Text prompt = GetPrivate<TMP_Text>(view, "tapPrompt");
        SetPrivate(view, "promptPulseElapsed", 0f);
        prompt.transform.localScale = Vector3.one;
        float previousScale = 1f;
        float smallestScale = float.MaxValue;
        float largestScale = float.MinValue;
        bool grew = false;
        bool shrank = false;

        int sampleCount = Mathf.CeilToInt(pulsePeriod / Time.unscaledDeltaTime) * 2;
        for (int frame = 0; frame < sampleCount; frame++)
        {
            InvokeUpdate();
            Vector3 scale = prompt.transform.localScale;
            grew |= scale.x > previousScale + 0.001f;
            shrank |= scale.x < previousScale - 0.001f;
            smallestScale = Mathf.Min(smallestScale, scale.x);
            largestScale = Mathf.Max(largestScale, scale.x);
            Assert.That(scale.y, Is.EqualTo(scale.x).Within(0.0001f));
            Assert.That(scale.z, Is.EqualTo(scale.x).Within(0.0001f));
            Assert.That(scale.x, Is.InRange(1f - 0.0001f, 1.0601f));
            previousScale = scale.x;
        }

        Assert.That(grew, Is.True);
        Assert.That(shrank, Is.True);
        Assert.That(largestScale - smallestScale, Is.GreaterThan(0.04f));
        Assert.That(approval.IsCompleted, Is.False);
        Assert.That(Time.timeScale, Is.Zero);
    }

    [TestCase("failure", true)]
    [TestCase("retry", true)]
    [TestCase("close", true)]
    [TestCase("close", false)]
    [TestCase("token", true)]
    [TestCase("token", false)]
    [TestCase("pre-canceled-token", false)]
    public void EndingAnAttemptCancelsTheApprovalTaskAndClearsItsInput(string ending, bool becomeReady)
    {
        Time.timeScale = 0f;
        CreateView("Startup canceled approval main");
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        SetPrivate(view, "completionHoldSeconds", 0f);
        using var cancellation = new CancellationTokenSource();
        if (ending == "pre-canceled-token") cancellation.Cancel();
        Task approval = StartWaiting(cancellation.Token);
        if (becomeReady)
        {
            ShowDisplayedProgress(100f);
            PumpUntil(() => view.IsWaitingForStart);
            SetPrivate(view, "readyFrame", Time.frameCount - 1);
            GetPrivate<TMP_Text>(view, "tapPrompt").transform.localScale = Vector3.one * 1.05f;
            SetPrivate(view, "promptPulseElapsed", 0.4f);
        }

        switch (ending)
        {
            case "failure": view.ShowFailure(new InvalidOperationException("Canceled approval test")); break;
            case "retry": view.BeginAttempt(null, "Startup replacement attempt main"); break;
            case "close": view.Close(); break;
            case "token": cancellation.Cancel(); break;
        }
        PumpUntil(() => approval.IsCompleted);
        Assert.Catch<OperationCanceledException>(() => approval.GetAwaiter().GetResult());
        PumpFor(0.03f);

        Assert.That(view.IsWaitingForStart, Is.False);
        Assert.That(view.TryStartGame(), Is.False);
        Assert.That(StartupInputGuard.Current, Is.Null, "A canceled or failed start attempt must not block Main input.");
        Assert.That(GetPrivate<Button>(view, "tapButton").gameObject.activeSelf, Is.False);
        Assert.That(GetPrivate<TMP_Text>(view, "tapPrompt").gameObject.activeSelf, Is.False);
        Assert.That(GetPrivate<TMP_Text>(view, "tapPrompt").transform.localScale, Is.EqualTo(Vector3.one));
        Assert.That(GetPrivate<float>(view, "promptPulseElapsed"), Is.Zero);
        if (ending == "failure")
        {
            Assert.That(view.IsFailed, Is.True);
            Assert.That(GetPrivate<GameObject>(view, "errorPanel").activeSelf, Is.True);
            Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
        }
        if (ending == "retry")
        {
            Assert.That(view.IsFailed, Is.False);
            Assert.That(view.DisplayedProgress, Is.Zero);
            Assert.That(view.TargetProgress, Is.Zero);
            Assert.That(view.IsVisible, Is.True);
            Assert.That(GetPrivate<GameObject>(view, "errorPanel").activeSelf, Is.False);
        }
    }

    [Test]
    public void APreviousCanceledWaiterCannotHideTheRetryPrompt()
    {
        CreateView("Startup replacement prompt main");
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        SetPrivate(view, "completionHoldSeconds", 0f);
        Task previousApproval = StartWaiting();
        ShowDisplayedProgress(100f);
        PumpUntil(() => view.IsWaitingForStart);

        view.BeginAttempt(null, "Startup replacement prompt main");
        Task replacementApproval = StartWaiting();
        ShowDisplayedProgress(100f);
        PumpUntil(() => previousApproval.IsCompleted && view.IsWaitingForStart);

        Assert.Catch<OperationCanceledException>(() => previousApproval.GetAwaiter().GetResult());
        Assert.That(replacementApproval.IsCompleted, Is.False);
        Assert.That(GetPrivate<Button>(view, "tapButton").gameObject.activeInHierarchy, Is.True);
        Assert.That(GetPrivate<TMP_Text>(view, "tapPrompt").gameObject.activeInHierarchy, Is.True);
        SetPrivate(view, "readyFrame", Time.frameCount - 1);
        GetPrivate<Button>(view, "tapButton").onClick.Invoke();
        GetPrivate<Button>(view, "tapButton").onClick.Invoke();
        PumpUntil(() => replacementApproval.IsCompleted);
        replacementApproval.GetAwaiter().GetResult();
        Assert.That(view.IsWaitingForStart, Is.False);
        Assert.That(view.TryStartGame(), Is.False);
    }

    [Test]
    public void SignedOutLaunchShowsTheChoiceWithoutStartingABackendHandshake()
    {
        ResetBackendSession();
        CreateView("Startup guest choice");
        var settings = ScriptableObject.CreateInstance<ProjectSBackendSettings>();
        try
        {
            SetPrivate(settings, "enableForInternalTesters", true);
            SetPrivate(settings, "developmentIdentityPoolId", "guest-test-" + Guid.NewGuid());
            Assert.That(settings.RequiresSuccessfulHandshakeForCurrentBuild, Is.True);
            var owner = Own(new GameObject("Startup guest gate"));
            owner.SetActive(false);
            var gate = owner.AddComponent<BackendStartupGate>();
            var selection = Own(new GameObject("Login choice"));
            selection.SetActive(false);
            SetPrivate(gate, "settings", settings);
            SetPrivate(gate, "startupAllowed", true);
            SetPrivate(gate, "loadingView", view);
            SetPrivate(gate, "loginSelection", selection);
            var begin = typeof(BackendStartupGate).GetMethod("BeginStartupAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            ((Task)begin.Invoke(gate, null)).GetAwaiter().GetResult();
            Assert.That(selection.activeSelf, Is.True);
            Assert.That(BackendSession.State, Is.EqualTo(BackendSessionState.NotStarted));
            Assert.That(slider.gameObject.activeSelf, Is.False);
            Assert.That(view.IsWaitingForStart, Is.False);
        }
        finally { Object.DestroyImmediate(settings); }
    }

    [Test]
    public void AuthenticatedGuestWaitsForTheTitleTapAfterReadiness()
    {
        CreateView("Startup authenticated guest");
        MarkReadyWithCountry("KR", "KR", "ko");
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        SetPrivate(view, "completionHoldSeconds", 0f);
        var enter = StartWaiting();
        ShowDisplayedProgress(100);
        PumpUntil(() => view.IsWaitingForStart || enter.IsCompleted);
        Assert.That(view.IsWaitingForStart, Is.True);
        Assert.That(view.IsVisible, Is.True);
        Assert.That(enter.IsCompleted, Is.False);
        Assert.That(StartupInputGuard.Current, Is.Null);

        SetPrivate(view, "readyFrame", Time.frameCount - 1);
        GetPrivate<Button>(view, "tapButton").onClick.Invoke();
        PumpUntil(() => enter.IsCompleted);
        enter.GetAwaiter().GetResult();
        Assert.That(view.IsWaitingForStart, Is.False);
        Assert.That(view.IsVisible, Is.False);
        Assert.That(StartupInputGuard.Current, Is.Not.Null);
    }

    [Test]
    public void MainFinishesInitializationAndThe100PercentHoldBeforeShowingThePrompt()
    {
        Time.timeScale = 0f;
        GameDataSaveManager manager = CreateInactiveMainManager(out Scene scene,
            out TaskCompletionSource<PlayerDataOperationResult> initialization);
        Assert.That(manager.InitializationTask.IsCompleted, Is.False);
        Assert.That(manager.gameObject.activeInHierarchy, Is.False,
            "The fake manager must stay inactive so Awake/Start cannot create a coordinator or load real data.");
        CreateView(scene.name);
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        Assert.That(GetPrivate<float>(view, "completionHoldSeconds"), Is.EqualTo(0.2f));
        Task complete = CompleteMain(scene);

        PumpFor(0.06f);

        Assert.That(manager.InitializationTask.IsCompleted, Is.False);
        Assert.That(complete.IsCompleted, Is.False);
        Assert.That(view.TargetProgress, Is.EqualTo(95f));
        Assert.That(view.DisplayedProgress, Is.LessThanOrEqualTo(95f));
        Assert.That(percentage.text, Is.Not.EqualTo("100%"));
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
        Assert.That(view.IsVisible, Is.True);
        Assert.That(view.IsWaitingForStart, Is.False);
        Assert.That(GetPrivate<TMP_Text>(view, "tapPrompt").gameObject.activeSelf, Is.False);
        Assert.That(view.TryStartGame(), Is.False, "Main's data load must complete before any tap can enter it.");

        initialization.SetResult(new PlayerDataOperationResult(PlayerDataOperation.Load, PlayerDataDomain.All, true, 1));
        Tick();
        Assert.That(view.IsWaitingForStart, Is.False, "The lobby needs a later layout frame before its prompt.");
        PumpUntil(() => view.TargetProgress == 100f);
        // Isolate readiness and the real-time completion hold from the current test frame's cached delta.
        // The interpolation test above covers the Update-driven display; the fake manager never runs a load.
        ShowDisplayedProgress(100f);
        Tick();
        var visibleAt100 = Stopwatch.StartNew();

        Assert.That(percentage.text, Is.EqualTo("100%"));
        Assert.That(slider.value, Is.EqualTo(100f));
        PumpFor(0.1f);
        Assert.That(view.IsVisible, Is.True);
        Assert.That(complete.IsCompleted, Is.False);
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
        Assert.That(view.IsWaitingForStart, Is.False, "The full 100% state must hold before showing the prompt.");

        PumpUntil(() => view.IsWaitingForStart);

        Assert.That(visibleAt100.Elapsed.TotalSeconds, Is.GreaterThanOrEqualTo(0.17d),
            "The completion hold must last 0.2 seconds; allow only a small scheduling tolerance.");
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
        Assert.That(view.IsVisible, Is.True, "The prepared title stays visible until the player taps.");
        Assert.That(complete.IsCompleted, Is.False);
        Assert.That(GetPrivate<TMP_Text>(view, "tapPrompt").gameObject.activeInHierarchy, Is.True);
        Assert.That(icon.parent.gameObject.activeSelf, Is.False);
        PumpFor(0.06f);
        Assert.That(complete.IsCompleted, Is.False, "All preparation finishing must not enter automatically.");
        SetPrivate(view, "readyFrame", Time.frameCount - 1);
        Assert.That(view.TryStartGame(), Is.True);
        Assert.That(view.IsVisible, Is.False, "A ready Main must appear on the accepted tap without another frame.");
        Assert.That(canvasGroup.blocksRaycasts, Is.False);
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f), "There is no post-tap fade or second loading screen.");
        PumpUntil(() => complete.IsCompleted);
        complete.GetAwaiter().GetResult();

        Assert.That(view.IsVisible, Is.False);
        Assert.That(canvasGroup.gameObject.activeSelf, Is.False);
        Assert.That(canvasGroup.blocksRaycasts, Is.False);
        Assert.That(BackendStartupLoadingView.Current, Is.Null);
        Assert.That(manager.gameObject.activeInHierarchy, Is.False);
        Assert.That(Time.timeScale, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MainInitializationFailureKeepsTheErrorOverlayAndNeverOffersStart(bool faultTask)
    {
        CreateInactiveMainManager(out Scene scene, out TaskCompletionSource<PlayerDataOperationResult> initialization);
        CreateView(scene.name);
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        SetPrivate(view, "completionHoldSeconds", 0f);
        Task complete = CompleteMain(scene);
        var failure = new InvalidOperationException("Isolated initial player-data failure");
        if (faultTask) initialization.SetException(failure);
        else initialization.SetResult(new PlayerDataOperationResult(PlayerDataOperation.Load, PlayerDataDomain.All, false, 1, failure));

        PumpUntil(() => complete.IsCompleted);
        complete.GetAwaiter().GetResult();
        PumpFor(0.03f);

        Assert.That(view.IsFailed, Is.True);
        Assert.That(view.IsVisible, Is.True);
        Assert.That(view.IsWaitingForStart, Is.False);
        Assert.That(view.TargetProgress, Is.LessThanOrEqualTo(99f));
        Assert.That(percentage.text, Is.Not.EqualTo("100%"));
        Assert.That(GetPrivate<GameObject>(view, "errorPanel").activeInHierarchy, Is.True);
        Assert.That(GetPrivate<TMP_Text>(view, "tapPrompt").gameObject.activeSelf, Is.False);
        Assert.That(GetPrivate<Button>(view, "tapButton").gameObject.activeSelf, Is.False);
        Assert.That(view.TryStartGame(), Is.False);
        Assert.That(StartupInputGuard.Current, Is.Null, "Initialization failure must not install a post-start input guard.");
        Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
        Assert.That(canvasGroup.blocksRaycasts, Is.True);
    }

    [Test]
    public void MainKeepsPreparingUntilItsIndependentLoadingOverlayIsHidden()
    {
        CreateInactiveMainManager(out Scene scene, out TaskCompletionSource<PlayerDataOperationResult> initialization);
        GameObject loadingRoot = Own(new GameObject("Isolated Main loading overlay"));
        loadingRoot.SetActive(false);
        SceneManager.MoveGameObjectToScene(loadingRoot, scene);
        PlayLoading loading = loadingRoot.AddComponent<PlayLoading>();
        loading.enabled = false;
        SetPrivate(loading, "requiredFlags", Array.Empty<string>());
        // Disable OnEnable so this overlay never invokes BeginLoading or resets real gameplay.
        loadingRoot.SetActive(true);
        CreateView(scene.name);
        SetPrivate(view, "minimumDisplaySeconds", 0f);
        SetPrivate(view, "completionHoldSeconds", 0f);
        Task complete = CompleteMain(scene);
        initialization.SetResult(new PlayerDataOperationResult(PlayerDataOperation.Load, PlayerDataDomain.All, true, 1));

        PumpFor(0.06f);

        Assert.That(loadingRoot.activeInHierarchy, Is.True);
        Assert.That(complete.IsCompleted, Is.False);
        Assert.That(view.TargetProgress, Is.EqualTo(95f));
        Assert.That(view.IsWaitingForStart, Is.False);
        Assert.That(GetPrivate<TMP_Text>(view, "tapPrompt").gameObject.activeSelf, Is.False);
        Assert.That(view.TryStartGame(), Is.False);
        Assert.That(view.IsVisible, Is.True);

        loadingRoot.SetActive(false);
        PumpUntil(() => view.TargetProgress == 100f);
        ShowDisplayedProgress(100f);
        PumpUntil(() => view.IsWaitingForStart);

        Assert.That(GetPrivate<TMP_Text>(view, "tapPrompt").gameObject.activeInHierarchy, Is.True);
        Assert.That(complete.IsCompleted, Is.False, "Finishing the final loading overlay still waits for a start tap.");
        Assert.That(view.IsVisible, Is.True);
    }

    GameDataSaveManager CreateInactiveMainManager(out Scene scene,
        out TaskCompletionSource<PlayerDataOperationResult> initialization)
    {
        scene = SceneManager.CreateScene("Startup readiness " + Guid.NewGuid().ToString("N"));
        scenes.Add(scene);
        GameObject managerRoot = Own(new GameObject("Inactive startup data manager"));
        managerRoot.SetActive(false);
        SceneManager.MoveGameObjectToScene(managerRoot, scene);
        GameDataSaveManager manager = managerRoot.AddComponent<GameDataSaveManager>();
        SetPrivate(manager, "loadAllOnStart", false);
        initialization = GetPrivate<TaskCompletionSource<PlayerDataOperationResult>>(manager, "initializationCompletion");
        initializations.Add(initialization);
        return manager;
    }

    Task CompleteMain(Scene scene)
    {
        Task complete = (Task)typeof(BackendStartupLoadingView)
            .GetMethod("CompleteAfterMainAsync", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(view, new object[] { scene, GetPrivate<int>(view, "attempt") });
        completions.Add(complete);
        return complete;
    }

    void CreateView(string sceneName)
    {
        GameObject canvasRoot = Own(new GameObject("Startup test canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup)));
        canvasRoot.SetActive(false);
        canvasGroup = canvasRoot.GetComponent<CanvasGroup>();
        canvasRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1170, 2532);
        scaler.matchWidthOrHeight = 0.5f;
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/Title_Loading.prefab");
        view = Object.Instantiate(prefab, canvasRoot.transform, false).GetComponent<BackendStartupLoadingView>();
        icon = GetPrivate<RectTransform>(view, "loadingIcon");
        slider = GetPrivate<Slider>(view, "progressSlider");
        percentage = GetPrivate<TMP_Text>(view, "percentageText");
        canvasRoot.SetActive(true);
        view.BeginAttempt(null, sceneName);
        Assert.That(BackendStartupLoadingView.Current, Is.SameAs(view));
        Assert.That(view.IsVisible, Is.True);
    }

    Task StartWaiting(CancellationToken token = default)
    {
        Task approval = view.WaitForStartAsync(token);
        completions.Add(approval);
        return approval;
    }

    void ShowDisplayedProgress(float progress)
    {
        SetPrivate(view, "<DisplayedProgress>k__BackingField", progress);
        typeof(BackendStartupLoadingView).GetMethod("RenderProgress", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(view, null);
    }

    void SelectLocale(string language)
    {
        if (!localeChanged)
        {
            previousLocale = LocalizationSettings.SelectedLocale;
            localeChanged = true;
        }
        string name = language == "ko" ? "Korean (ko)" : language == "ja" ? "Japanese (ja)" : "English (en)";
        Locale locale = UnityEditor.AssetDatabase.LoadAssetAtPath<Locale>("Assets/_Locale/" + name + ".asset");
        Assert.That(locale, Is.Not.Null, "The prompt regression requires the project's actual locale asset.");
        LocalizationSettings.SelectedLocale = locale;
        LocalizationSettings.InitializationOperation.WaitForCompletion();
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
