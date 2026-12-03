using Screen = UnityEngine.Device.Screen;
using System;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Covers Main's full initialization, then reveals the ready lobby on a start tap.</summary>
[DisallowMultipleComponent]
public sealed class BackendStartupLoadingView : MonoBehaviour
{
    [SerializeField] RectTransform loadingIcon;
    [SerializeField] Slider progressSlider;
    [SerializeField] TMP_Text percentageText;
    [SerializeField] TMP_Text versionText;
    [SerializeField] TMP_FontAsset messageFont;
    [SerializeField] TMP_FontAsset startPromptFont;
    [SerializeField] TMP_FontAsset japanesePromptFont;
    [SerializeField] Sprite settingsIcon;
    [SerializeField, Min(56f)] float settingsTouchSize = 144f;
    [SerializeField, Min(32f)] float settingsIconSize = 88f;
    [SerializeField, Min(0f)] float settingsInset = 24f;
    [SerializeField, Range(1f, 1.15f)] float promptPulseScale = 1.06f;
    [SerializeField, Min(0.1f)] float promptPulseSeconds = 1.6f;
    [SerializeField, Min(0f)] float rotationDegreesPerSecond = 240f;
    [SerializeField, Min(1f)] float progressPerSecond = 100f;
    [SerializeField, Min(0f)] float minimumDisplaySeconds = 1f;
    [SerializeField, Min(0f)] float completionHoldSeconds = 0.2f;
    [SerializeField, Min(0f)] float postStartInputBlockSeconds = 0.5f;
    [SerializeField] HeroLoadingTransition heroLoading;
    public ImageTitle imageTitle;

    public static BackendStartupLoadingView Current { get; private set; }
    public static event Action AudioPresentationChanged;
    public float DisplayedProgress { get; private set; }
    public float TargetProgress { get; private set; }
    public bool IsFailed { get; private set; }
    public bool IsWaitingForStart { get; private set; }
    public bool IsVisible => !closed && this != null && gameObject.activeInHierarchy;
    public bool IsPreparingMainEntry => IsVisible && mainObserved && !prepared && !IsFailed;
    public bool IsTitleAudioReady { get; private set; }
    public const string TapToStartTable = "ButtomUI";
    public const string TapToStartKey = "startup.tapToStart";

    Canvas rootCanvas;
    CanvasGroup canvasGroup;
    RectTransform safeArea;
    TMP_Text statusText;
    TMP_Text errorTitle;
    TMP_Text errorBody;
    TMP_Text actionText;
    TMP_Text tapPrompt;
    Button tapButton;
    RectTransform settingsButtonRect;
    TaskCompletionSource<bool> startCompletion;
    int readyFrame;
    float promptPulseElapsed;
    GameObject errorPanel;
    BackendStartupGate gate;
    string gameplaySceneName;
    string gameplayLanguageCode;
    readonly CancellationTokenSource lifetimeCancellation = new();
    int promptRevision;
    int audioPresentationRevision;
    float shownAt;
    int attempt;
    bool mainObserved;
    bool prepared;
    bool closed;
    bool startingGame;
    bool titleConcealed;
    HeroLoadingTransition.Session startupCover;
    Exception visibleFailure;
    Rect lastSafeArea;
    Vector2Int lastScreenSize;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Current = null; AudioPresentationChanged = null; }

    void SetTitleAudioReady(bool ready)
    {
        if (IsTitleAudioReady == ready) return;
        IsTitleAudioReady = ready;
        AudioPresentationChanged?.Invoke();
    }

    void Awake()
    {
        if (Current != null && Current != this) Current.Close();
        Current = this;
        AudioPresentationChanged?.Invoke();
        rootCanvas = GetComponentInParent<Canvas>().rootCanvas;
        canvasGroup = rootCanvas.GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = rootCanvas.gameObject.AddComponent<CanvasGroup>();
        rootCanvas.sortingOrder = 32765;
        if (Application.isPlaying) DontDestroyOnLoad(rootCanvas.gameObject);
        BuildAdditionalUI();
        RefreshTitleFromSession();
        RefreshVersion();
        RenderProgress();
        SceneManager.sceneLoaded += HandleSceneLoaded;
        BackendSession.StateChanged += HandleSessionStateChanged;
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        if (heroLoading != null)
        {
            titleConcealed = true;
            canvasGroup.alpha = 0f; // Fade up from the boot background, never flash the title first.
        }
        BeginHeroCover();
    }

    void BeginHeroCover()
    {
        startupCover?.Dispose();
        startupCover = heroLoading != null
            ? heroLoading.Begin(lifetimeCancellation.Token, heroLoading.View.RememberedHero()) : null;
    }

    async Task FinishHeroCoverAsync(CancellationToken token = default)
    {
        var cover = startupCover;
        if (cover == null) return;
        try
        {
            await cover.WaitForCoverAsync();
            titleConcealed = false;
            canvasGroup.alpha = 1f;
            await cover.CompleteAsync(token);
        }
        finally { if (startupCover == cover) startupCover = null; }
    }

    public void BeginAttempt(BackendStartupGate startupGate, string sceneName)
    {
        audioPresentationRevision++;
        SetTitleAudioReady(false);
        startCompletion?.TrySetCanceled();
        startCompletion = null;
        startingGame = false;
        BeginHeroCover();
        HideTapPrompt();
        SetLoadingVisible(true);
        attempt++;
        gate = startupGate;
        gameplaySceneName = sceneName;
        gameplayLanguageCode = null;
        mainObserved = false;
        prepared = false;
        IsFailed = false;
        DisplayedProgress = TargetProgress = 0f;
        shownAt = Time.realtimeSinceStartup;
        canvasGroup.alpha = titleConcealed ? 0f : 1f;
        errorPanel.SetActive(false);
        // Each connection attempt starts without a confirmed login country.
        RefreshTitle(null);
        RefreshVersion();
        SetProgressKey(0f, "system.loading.prepare");
        RenderProgress();
    }

    public void ShowLoginSelection()
    {
        int revision = ++audioPresentationRevision;
        SetTitleAudioReady(false);
        HideTapPrompt();
        SetLoadingVisible(false);
        errorPanel.SetActive(false);
        _ = RevealLoginSelectionAsync(revision);
    }

    async Task RevealLoginSelectionAsync(int revision)
    {
        try
        {
            await FinishHeroCoverAsync(lifetimeCancellation.Token);
            if (!closed && Current == this && revision == audioPresentationRevision)
                SetTitleAudioReady(true);
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Present the start tap after Main and its lobby have finished preparing.</summary>
    public async Task WaitForStartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int observedAttempt = attempt;
        if (!CanContinue(observedAttempt)) throw new OperationCanceledException();
        if (startCompletion != null) throw new InvalidOperationException("Startup is already waiting for a tap.");
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        startCompletion = completion;
        using CancellationTokenRegistration registration = cancellationToken.Register(() => completion.TrySetCanceled());
        try
        {
            prepared = true;
            SetProgressKey(100f, "system.loading.ready");
            while (heroLoading == null && (DisplayedProgress < 100f || Time.realtimeSinceStartup - shownAt < minimumDisplaySeconds))
            {
                ThrowIfStartWaitCanceled(observedAttempt, cancellationToken, completion.Task);
                await Task.Yield();
            }
            float completedAt = Time.realtimeSinceStartup;
            while (heroLoading == null && Time.realtimeSinceStartup - completedAt < completionHoldSeconds)
            {
                ThrowIfStartWaitCanceled(observedAttempt, cancellationToken, completion.Task);
                await Task.Yield();
            }
            ThrowIfStartWaitCanceled(observedAttempt, cancellationToken, completion.Task);
            if (!BackendSession.CanEnterGameplay)
                throw new InvalidOperationException("The backend session no longer permits game entry.");
            SetLoadingVisible(false);
            RefreshTapPrompt();
            tapPrompt.gameObject.SetActive(true);
            await FinishHeroCoverAsync(cancellationToken);
            ThrowIfStartWaitCanceled(observedAttempt, cancellationToken, completion.Task);
            IsWaitingForStart = true;
            SetTitleAudioReady(true);
            RefreshTapPrompt(); // A locale table may have finished loading during the reveal fade.
            readyFrame = Time.frameCount;
            tapButton.gameObject.SetActive(true);
            await completion.Task;
        }
        finally
        {
            if (startCompletion == completion)
            {
                startCompletion = null;
                HideTapPrompt();
            }
        }
    }

    public bool TryStartGame()
    {
        if (!IsWaitingForStart || startingGame || IsFailed || closed || Time.frameCount <= readyFrame
            || !BackendSession.CanEnterGameplay || startCompletion == null || startCompletion.Task.IsCompleted) return false;
        audioPresentationRevision++;
        SetTitleAudioReady(false);
        TaskCompletionSource<bool> completion = startCompletion;
        if (heroLoading != null)
        {
            startingGame = true;
            HideTapPrompt();
            _ = RevealAfterLoadingAsync(completion, attempt);
            return true;
        }
        // Install the transparent blocker before removing the title so another
        // touch in this frame cannot reach the hero button underneath it.
        StartupInputGuard.BlockFor(postStartInputBlockSeconds);
        completion.TrySetResult(true);
        // All initialization finished before the prompt appeared. Release the
        // overlay immediately; there is no second loading state after this tap.
        Close();
        MainEntryRouter.Current?.RevealPreparedEntry();
        return true;
    }

    async Task RevealAfterLoadingAsync(TaskCompletionSource<bool> completion, int observedAttempt)
    {
        try
        {
            using var backendOverlay = PlayLoading.SuppressBackendRequestOverlay();
            using var cover = heroLoading.Begin(lifetimeCancellation.Token);
            await cover.WaitForCoverAsync();
            titleConcealed = true;
            canvasGroup.alpha = 0f; // Fade the cover out over the prepared lobby, not over the old title.
            await PlayLoading.WaitUntilHiddenAsync(lifetimeCancellation.Token);
            await cover.CompleteAsync(lifetimeCancellation.Token);
            if (!CanContinue(observedAttempt) || !BackendSession.CanEnterGameplay) return;
            StartupInputGuard.BlockFor(postStartInputBlockSeconds);
            completion.TrySetResult(true);
            Close();
            MainEntryRouter.Current?.RevealPreparedEntry();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { if (CanContinue(observedAttempt)) ShowFailure(error); }
        finally { startingGame = false; }
    }

    void ThrowIfStartWaitCanceled(int observedAttempt, CancellationToken token, Task completion)
    {
        token.ThrowIfCancellationRequested();
        if (!CanContinue(observedAttempt) || completion.IsCanceled) throw new OperationCanceledException();
    }

    void HideTapPrompt()
    {
        IsWaitingForStart = false;
        SetTitleAudioReady(false);
        promptPulseElapsed = 0f;
        if (tapButton != null) tapButton.gameObject.SetActive(false);
        if (tapPrompt != null)
        {
            tapPrompt.rectTransform.localScale = Vector3.one;
            tapPrompt.gameObject.SetActive(false);
        }
    }

    void SetLoadingVisible(bool visible)
    {
        if (loadingIcon != null) loadingIcon.parent.gameObject.SetActive(visible);
        if (progressSlider != null) progressSlider.gameObject.SetActive(visible);
        if (statusText != null) statusText.gameObject.SetActive(visible);
    }

    void HandleLocaleChanged(Locale locale)
    {
        if (IsFailed) ShowFailure(visibleFailure);
        if (IsWaitingForStart)
        {
            SetGameplayLanguage(locale?.Identifier.Code);
            RefreshTapPrompt();
        }
    }

    void RefreshTapPrompt()
    {
        string code = gameplayLanguageCode ?? ProjectSLocalization.SelectedCode;
        string text = code.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? "画面をタップしてゲーム開始"
            : code.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? "아무곳이나 탭하여 게임시작"
            : "Tap anywhere to start";
        try
        {
            // Keep locale changes asynchronous if an older bundle lacks this table.
            int revision = ++promptRevision;
            Locale locale = LocalizationSettings.AvailableLocales.GetLocale(code) ?? LocalizationSettings.SelectedLocale;
            var table = LocalizationSettings.StringDatabase.GetTableAsync(TapToStartTable, locale);
            if (table.IsDone && table.Status == AsyncOperationStatus.Succeeded)
            {
                string value = table.Result?.GetEntry(TapToStartKey)?.LocalizedValue;
                if (!string.IsNullOrWhiteSpace(value)) text = value;
            }
            else if (!table.IsDone)
            {
                table.Completed += _ =>
                {
                    if (this != null && !closed && IsWaitingForStart && revision == promptRevision)
                        RefreshTapPrompt();
                };
            }
        }
        catch (Exception)
        {
            // The entry fallback remains usable if an older table bundle is installed.
        }
        UiTextStyle.SetRole(tapPrompt, UiTextRole.Action).Apply(code);
        tapPrompt.text = text;
    }

    public void SetGameplayLanguage(string languageCode) => gameplayLanguageCode =
        ProjectSLanguageCatalog.Load()?.ResolveDisplayLanguage(string.IsNullOrWhiteSpace(languageCode)
            ? LocalizationSettings.SelectedLocale?.Identifier.Code : languageCode)?.Code;

    public void SetProgress(float percent, string message)
    {
        if (closed || IsFailed) return;
        TargetProgress = Mathf.Max(TargetProgress, Mathf.Clamp(percent, 0f, prepared ? 100f : 99f));
        if (!string.IsNullOrWhiteSpace(message)) SystemUiLocalizedLabel.SetRaw(statusText, message);
    }

    public void SetProgressKey(float percent, string key)
    {
        if (closed || IsFailed) return;
        SetProgress(percent, null);
        SystemUiLocalizedLabel.Bind(statusText, key);
    }

    public void ReportSceneProgress(float sceneProgress)
    {
        if (!mainObserved)
            SetProgressKey(75f + 20f * Mathf.Clamp01(sceneProgress / 0.9f), "system.loading.scene");
    }

    public void ShowFailure(Exception failure)
    {
        if (closed) return;
        audioPresentationRevision++;
        SetTitleAudioReady(false);
        visibleFailure = failure;
        IsFailed = true;
        titleConcealed = false;
        startupCover?.Dispose();
        startupCover = null;
        // Includes a failure during the post-tap cover; expose the existing retry/update actions.
        if (heroLoading != null) heroLoading.Cancel();
        startCompletion?.TrySetCanceled();
        HideTapPrompt();
        SetLoadingVisible(true);
        prepared = false;
        DisplayedProgress = TargetProgress = Mathf.Min(DisplayedProgress, 99f);
        RenderProgress();
        // A failure during the completion hold must preserve an opaque blocker.
        canvasGroup.alpha = 1f;
        bool blocked = BackendStartupGate.IsServiceBlockedState(BackendSession.State);
        bool recoveryFailure = BackendStartupGate.IsSnapshotRecoveryFailure(failure);
        string titleKey = blocked ? BackendStartupGate.ServiceBlockedTitleKey()
            : recoveryFailure ? "system.title.recovery" : "system.title.failed";
        SystemUiLocalizedLabel.Bind(errorTitle, titleKey);
        if (blocked) SystemUiLocalizedLabel.SetRaw(errorBody, BackendStartupGate.ServiceBlockedMessage());
        else SystemUiLocalizedLabel.Bind(errorBody, recoveryFailure ? "system.error.recovery"
            : ServerNoticePolicy.BodyKey(failure, false) ?? "system.error.retry");
        SystemUiLocalizedLabel.Bind(actionText, CanOpenStore() ? "system.action.update" : "system.action.retry");
        SystemUiLocalizedLabel.Bind(statusText, titleKey);
        errorPanel.SetActive(true);
    }

    void Update()
    {
        if (closed) return;
        ApplySafeArea();
        if (IsFailed) return;
        if (IsWaitingForStart && tapPrompt != null)
        {
            float period = Mathf.Max(0.1f, promptPulseSeconds);
            promptPulseElapsed = Mathf.Repeat(promptPulseElapsed + Time.unscaledDeltaTime, period);
            float pulse = 0.5f - 0.5f * Mathf.Cos(promptPulseElapsed / period * Mathf.PI * 2f);
            float scale = Mathf.Lerp(1f, promptPulseScale, pulse);
            tapPrompt.rectTransform.localScale = Vector3.one * scale;
        }
        if (loadingIcon != null && !IsWaitingForStart)
            loadingIcon.Rotate(0f, 0f, -rotationDegreesPerSecond * Time.unscaledDeltaTime);
        DisplayedProgress = Mathf.MoveTowards(DisplayedProgress, TargetProgress,
            Mathf.Max(1f, progressPerSecond) * Time.unscaledDeltaTime);
        RenderProgress();
    }

    void RenderProgress()
    {
        if (progressSlider != null) progressSlider.SetValueWithoutNotify(DisplayedProgress);
        if (percentageText != null)
            percentageText.text = (prepared && DisplayedProgress >= 100f ? 100 : Mathf.Min(99, Mathf.FloorToInt(DisplayedProgress))) + "%";
    }

    void RefreshVersion()
    {
        if (versionText == null) return;
        ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
        string version = settings?.ClientVersion ?? Application.version;
        versionText.text = "Ver. " + version;
        if (settings != null && string.Equals(settings.Environment, "dev", StringComparison.Ordinal))
            versionText.text += "\n<size=24>DEV · B" + settings.ClientBuild + "</size>";
    }

    void RefreshTitleFromSession()
    {
        RemoteGuestBootstrapResult result = BackendSession.State == BackendSessionState.Ready
            ? BackendSession.HandshakeResult : null;
        string countryCode = result?.Bootstrap?.state?.profile?.countryCode;
        if (string.IsNullOrWhiteSpace(countryCode))
            countryCode = result?.EconomySnapshot?.profileState?.profile?.countryCode;
        RefreshTitle(countryCode);
    }

    void RefreshTitle(string countryCode)
    {
        if (imageTitle == null) imageTitle = GetComponentInChildren<ImageTitle>(true);
        if (imageTitle != null) imageTitle.ApplyCountry(countryCode);
    }

    void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (closed) return;
        if (scene.name == BackendStartupGate.StartupSceneName) return;
        if (scene.name != gameplaySceneName)
        {
            Close();
            return;
        }
        if (mainObserved) return;
        mainObserved = true;
        _ = CompleteAfterMainAsync(scene, attempt);
    }

    async Task CompleteAfterMainAsync(Scene scene, int observedAttempt)
    {
        try
        {
            SetProgressKey(95f, "system.loading.player");
            if (!string.IsNullOrWhiteSpace(gameplayLanguageCode) && !LocalizationWarmup.IsReadyFor(gameplayLanguageCode))
                await LocalizationWarmup.PrepareAsync(gameplayLanguageCode, lifetimeCancellation.Token);
            if (!CanContinue(observedAttempt)) return;
            GameDataSaveManager manager = null;
            foreach (GameDataSaveManager candidate in FindObjectsByType<GameDataSaveManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (candidate.gameObject.scene == scene) { manager = candidate; break; }
            if (manager == null) throw new InvalidOperationException("Main requires a GameDataSaveManager for startup readiness.");
            Task<PlayerDataOperationResult> initialization = manager.InitializationTask;
            while (!initialization.IsCompleted)
            {
                if (!CanContinue(observedAttempt)) return;
                await Task.Yield();
            }
            PlayerDataOperationResult result = await initialization;
            if (!CanContinue(observedAttempt)) return;
            if (result == null || !result.IsSuccess)
                throw result?.Exception ?? new InvalidOperationException("The initial player data load failed.");
            // Profile projection can change the selected locale during the data
            // load. Wait for Main's own language preparation before adopting its
            // final locale, so an initial device locale cannot override the profile.
            await PlayLoading.WaitUntilHiddenAsync(lifetimeCancellation.Token);
            // Allow the refreshed lobby labels and their layout to reach the next frame.
            await Task.Yield();
            if (!CanContinue(observedAttempt)) return;
            if (!string.IsNullOrWhiteSpace(gameplayLanguageCode))
            {
                SetGameplayLanguage(LocalizationSettings.SelectedLocale?.Identifier.Code ?? gameplayLanguageCode);
                if (!LocalizationWarmup.IsReadyFor(gameplayLanguageCode))
                {
                    await LocalizationWarmup.PrepareAsync(gameplayLanguageCode, lifetimeCancellation.Token);
                    await Task.Yield();
                }
            }
            if (!CanContinue(observedAttempt)) return;
            if (MainEntryRouter.Current != null)
                await MainEntryRouter.Current.PrepareEntryAsync(lifetimeCancellation.Token);
            if (!CanContinue(observedAttempt)) return;
            Canvas.ForceUpdateCanvases();
            await WaitForStartAsync(lifetimeCancellation.Token);
        }
        catch (OperationCanceledException) when (closed || this == null) { }
        catch (Exception exception)
        {
            if (!CanContinue(observedAttempt)) return;
            ShowFailure(exception);
            Debug.LogWarning("[BackendStartup] Main initialization failed: " + exception.Message, this);
        }
    }

    bool CanContinue(int observedAttempt) => this != null && !closed && !IsFailed && observedAttempt == attempt;

    void HandleSessionStateChanged(BackendSessionState state)
    {
        if (state == BackendSessionState.Ready || state == BackendSessionState.Connecting
            || state == BackendSessionState.Bypassed)
            RefreshTitleFromSession();
        if (BackendStartupGate.IsServiceBlockedState(state)) ShowFailure(null);
    }

    static bool CanOpenStore() => BackendSession.State == BackendSessionState.UpdateRequired
        && !string.IsNullOrWhiteSpace(BackendSession.ServiceControl?.storeUrl);

    void HandleAction()
    {
        if (CanOpenStore())
        {
            Application.OpenURL(BackendSession.ServiceControl.storeUrl);
            return;
        }
        if (gate != null && SceneManager.GetActiveScene().name == BackendStartupGate.StartupSceneName)
        {
            gate.RetryHandshake();
            return;
        }
        Close();
        SceneManager.LoadScene(BackendStartupGate.StartupSceneName, LoadSceneMode.Single);
    }

    public void Close()
    {
        if (closed) return;
        audioPresentationRevision++;
        SetTitleAudioReady(false);
        closed = true;
        lifetimeCancellation.Cancel();
        startupCover?.Dispose();
        startupCover = null;
        if (heroLoading != null) heroLoading.Cancel();
        startCompletion?.TrySetCanceled();
        HideTapPrompt();
        if (Current == this) Current = null;
        AudioPresentationChanged?.Invoke();
        if (canvasGroup != null) canvasGroup.blocksRaycasts = false;
        if (rootCanvas != null)
        {
            rootCanvas.gameObject.SetActive(false);
            Destroy(rootCanvas.gameObject);
        }
    }

    void OnDestroy()
    {
        audioPresentationRevision++;
        closed = true;
        lifetimeCancellation.Cancel();
        lifetimeCancellation.Dispose();
        startCompletion?.TrySetCanceled();
        if (Current == this) { Current = null; AudioPresentationChanged?.Invoke(); }
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        BackendSession.StateChanged -= HandleSessionStateChanged;
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    void BuildAdditionalUI()
    {
        safeArea = new GameObject("SafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
        safeArea.SetParent(transform, false);
        if (loadingIcon != null) loadingIcon.parent.SetParent(safeArea, false);
        if (progressSlider != null) progressSlider.transform.SetParent(safeArea, false);
        if (versionText != null)
        {
            versionText.transform.SetParent(safeArea, false);
            versionText.rectTransform.sizeDelta = new Vector2(950f, 90f);
            versionText.rectTransform.anchoredPosition = new Vector2(0f, 65f);
        }
        statusText = CreateText("Text_Status", safeArea, 34f);
        UiTextStyle.SetKoreanRole(statusText, UiTextRole.Label);
        Place(statusText.rectTransform, new Vector2(0.5f, 0f), new Vector2(1000f, 76f), new Vector2(0f, 295f));
        errorPanel = ServerNoticePopup.Create(safeArea, "StartupError", HandleAction,
            out errorTitle, out errorBody, out actionText);
        errorPanel.SetActive(false);
        tapPrompt = CreateText("Text_TapToStart", safeArea, 42f, UiTextRole.Action);
        tapPrompt.gameObject.AddComponent<LocalizedFontIgnore>();
        Place(tapPrompt.rectTransform, new Vector2(0.5f, 0f), new Vector2(1050f, 110f), new Vector2(0f, 210f));
        var tapSurface = new GameObject("TapAnywhereToStart", typeof(RectTransform), typeof(Image), typeof(Button));
        tapSurface.transform.SetParent(transform, false);
        var tapRect = (RectTransform)tapSurface.transform;
        tapRect.anchorMin = Vector2.zero;
        tapRect.anchorMax = Vector2.one;
        tapRect.offsetMin = tapRect.offsetMax = Vector2.zero;
        Image tapImage = tapSurface.GetComponent<Image>();
        tapImage.color = Color.clear;
        tapImage.canvasRenderer.cullTransparentMesh = false;
        tapButton = tapSurface.GetComponent<Button>();
        UiSoundEmitter.Bind(tapButton);
        tapButton.targetGraphic = tapImage;
        tapButton.transition = Selectable.Transition.None;
        tapButton.navigation = new Navigation { mode = Navigation.Mode.None };
        tapButton.onClick.AddListener(() => TryStartGame());
        HideTapPrompt();
        ApplySafeArea();
        BuildTitleSettingsButton(tapRect);
    }

    void BuildTitleSettingsButton(RectTransform tapSurface)
    {
        var buttonObject = new GameObject("TitleSettingsButton", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(tapSurface, false);
        settingsButtonRect = (RectTransform)buttonObject.transform;
        settingsButtonRect.anchorMin = settingsButtonRect.anchorMax = safeArea.anchorMax;
        settingsButtonRect.pivot = Vector2.one;
        settingsButtonRect.sizeDelta = Vector2.one * settingsTouchSize;
        settingsButtonRect.anchoredPosition = new Vector2(-settingsInset, -settingsInset);

        Image hitTarget = buttonObject.GetComponent<Image>();
        hitTarget.color = Color.clear;
        hitTarget.canvasRenderer.cullTransparentMesh = false;
        hitTarget.raycastTarget = true;

        var shadowObject = new GameObject("IconShadow", typeof(RectTransform), typeof(Image));
        shadowObject.transform.SetParent(buttonObject.transform, false);
        RectTransform shadowRect = (RectTransform)shadowObject.transform;
        shadowRect.anchorMin = shadowRect.anchorMax = Vector2.one * 0.5f;
        shadowRect.pivot = Vector2.one * 0.5f;
        shadowRect.sizeDelta = Vector2.one * (settingsIconSize + 5f);
        shadowRect.anchoredPosition = new Vector2(1f, -2f);
        Image shadow = shadowObject.GetComponent<Image>();
        shadow.sprite = settingsIcon;
        shadow.preserveAspect = true;
        shadow.raycastTarget = false;
        shadow.color = new Color(0.03f, 0.08f, 0.20f, 0.85f);

        var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        iconObject.transform.SetParent(buttonObject.transform, false);
        RectTransform iconRect = (RectTransform)iconObject.transform;
        iconRect.anchorMin = iconRect.anchorMax = Vector2.one * 0.5f;
        iconRect.pivot = Vector2.one * 0.5f;
        iconRect.sizeDelta = Vector2.one * settingsIconSize;
        Image icon = iconObject.GetComponent<Image>();
        icon.sprite = settingsIcon;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        // The supplied gear artwork is pale, so tint it for contrast against the title sky.
        icon.color = new Color(0.38f, 0.52f, 0.70f, 1f);

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = hitTarget;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(OpenTitleSettings);
        UiSoundEmitter.Bind(button);
    }

    async void OpenTitleSettings()
    {
        if (!IsWaitingForStart) return;
        GameManager manager = FindFirstObjectByType<GameManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            Debug.LogWarning("[Title] Settings are unavailable until the main scene is ready.", this);
            return;
        }
        try
        {
            await manager.OpenSettingsAboveAsync(rootCanvas, lifetimeCancellation.Token);
        }
        catch (OperationCanceledException) { }
    }

    TMP_Text CreateText(string name, Transform parent, float size, UiTextRole role = UiTextRole.Body)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        if (messageFont != null) text.font = messageFont;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        text.enableAutoSizing = true;
        text.fontSizeMin = size * 0.7f;
        text.fontSizeMax = size;
        UiTextStyle.SetRole(text, role).SetAlignment(TextAlignmentOptions.Center);
        return text;
    }

    static void Place(RectTransform target, Vector2 anchor, Vector2 size, Vector2 position)
    {
        target.anchorMin = target.anchorMax = anchor;
        target.pivot = Vector2.one * 0.5f;
        target.sizeDelta = size;
        target.anchoredPosition = position;
    }

    void ApplySafeArea()
    {
        if (Screen.width <= 0 || Screen.height <= 0) return;
        Rect safe = Screen.safeArea;
        Vector2Int screen = new(Screen.width, Screen.height);
        if (safe == lastSafeArea && screen == lastScreenSize) return;
        lastSafeArea = safe;
        lastScreenSize = screen;
        safeArea.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
        safeArea.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
        if (settingsButtonRect != null)
            settingsButtonRect.anchorMin = settingsButtonRect.anchorMax = safeArea.anchorMax;
    }
}
