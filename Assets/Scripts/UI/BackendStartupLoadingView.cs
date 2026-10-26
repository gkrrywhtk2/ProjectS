using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Startup presentation survives Single scene loading until Main has applied its first full data load.</summary>
[DisallowMultipleComponent]
public sealed class BackendStartupLoadingView : MonoBehaviour
{
    [SerializeField] RectTransform loadingIcon;
    [SerializeField] Slider progressSlider;
    [SerializeField] TMP_Text percentageText;
    [SerializeField] TMP_Text versionText;
    [SerializeField] TMP_FontAsset messageFont;
    [SerializeField, Min(0f)] float rotationDegreesPerSecond = 240f;
    [SerializeField, Min(1f)] float progressPerSecond = 100f;
    [SerializeField, Min(0f)] float minimumDisplaySeconds = 1f;
    [SerializeField, Min(0f)] float completionHoldSeconds = 0.2f;
    [SerializeField, Min(0f)] float fadeSeconds = 0.25f;
    public ImageTitle imageTitle;

    public static BackendStartupLoadingView Current { get; private set; }
    public float DisplayedProgress { get; private set; }
    public float TargetProgress { get; private set; }
    public bool IsFailed { get; private set; }
    public bool IsVisible => !closed && this != null && gameObject.activeInHierarchy;

    Canvas rootCanvas;
    CanvasGroup canvasGroup;
    RectTransform safeArea;
    TMP_Text statusText;
    TMP_Text errorTitle;
    TMP_Text errorBody;
    TMP_Text actionText;
    GameObject errorPanel;
    BackendStartupGate gate;
    string gameplaySceneName;
    float shownAt;
    int attempt;
    bool mainObserved;
    bool prepared;
    bool closed;
    Rect lastSafeArea;
    Vector2Int lastScreenSize;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Current = null;

    void Awake()
    {
        if (Current != null && Current != this) Current.Close();
        Current = this;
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
    }

    public void BeginAttempt(BackendStartupGate startupGate, string sceneName)
    {
        attempt++;
        gate = startupGate;
        gameplaySceneName = sceneName;
        mainObserved = false;
        prepared = false;
        IsFailed = false;
        DisplayedProgress = TargetProgress = 0f;
        shownAt = Time.realtimeSinceStartup;
        canvasGroup.alpha = 1f;
        errorPanel.SetActive(false);
        // Each connection attempt starts without a confirmed login country.
        RefreshTitle(null);
        RefreshVersion();
        SetProgress(0f, "게임을 준비하고 있습니다");
        RenderProgress();
    }

    public void SetProgress(float percent, string message)
    {
        if (closed || IsFailed) return;
        TargetProgress = Mathf.Max(TargetProgress, Mathf.Clamp(percent, 0f, prepared ? 100f : 99f));
        if (!string.IsNullOrWhiteSpace(message)) statusText.text = message;
    }

    public void ReportSceneProgress(float sceneProgress)
    {
        if (!mainObserved)
            SetProgress(75f + 20f * Mathf.Clamp01(sceneProgress / 0.9f), "게임을 불러오고 있습니다");
    }

    public void ShowFailure(Exception failure)
    {
        if (closed) return;
        IsFailed = true;
        prepared = false;
        DisplayedProgress = TargetProgress = Mathf.Min(DisplayedProgress, 99f);
        RenderProgress();
        // A failure during the completion hold/fade must restore a fully opaque blocker.
        canvasGroup.alpha = 1f;
        bool blocked = BackendStartupGate.IsServiceBlockedState(BackendSession.State);
        bool recoveryFailure = BackendStartupGate.IsSnapshotRecoveryFailure(failure);
        errorTitle.text = blocked ? BackendStartupGate.ServiceBlockedTitle()
            : recoveryFailure ? "저장 데이터 확인이 필요합니다" : "게임을 준비할 수 없습니다";
        errorBody.text = blocked ? BackendStartupGate.ServiceBlockedMessage()
            : recoveryFailure ? "저장 데이터 동기화에 실패했습니다.\n앱을 삭제하지 말고 고객 지원에 문의해주세요."
            : "인터넷 연결을 확인한 뒤 다시 시도해주세요.";
        actionText.text = CanOpenStore() ? "업데이트 페이지 열기" : "다시 시도";
        statusText.text = errorTitle.text;
        errorPanel.SetActive(true);
    }

    void Update()
    {
        if (closed) return;
        ApplySafeArea();
        if (IsFailed) return;
        if (loadingIcon != null)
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
            SetProgress(95f, "플레이어 정보를 준비하고 있습니다");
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
            // Allow the refreshed lobby labels and their layout to reach the next frame.
            await Task.Yield();
            if (!CanContinue(observedAttempt)) return;
            Canvas.ForceUpdateCanvases();
            prepared = true;
            SetProgress(100f, "준비가 완료되었습니다");
            while (DisplayedProgress < 100f || Time.realtimeSinceStartup - shownAt < minimumDisplaySeconds)
            {
                if (!CanContinue(observedAttempt)) return;
                await Task.Yield();
            }
            float completedAt = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - completedAt < completionHoldSeconds)
            {
                if (!CanContinue(observedAttempt)) return;
                await Task.Yield();
            }
            float fadeStartedAt = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - fadeStartedAt < fadeSeconds)
            {
                if (!CanContinue(observedAttempt)) return;
                canvasGroup.alpha = 1f - Mathf.Clamp01((Time.realtimeSinceStartup - fadeStartedAt) / fadeSeconds);
                await Task.Yield();
            }
            if (CanContinue(observedAttempt)) Close();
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
        closed = true;
        if (Current == this) Current = null;
        if (canvasGroup != null) canvasGroup.blocksRaycasts = false;
        if (rootCanvas != null)
        {
            rootCanvas.gameObject.SetActive(false);
            Destroy(rootCanvas.gameObject);
        }
    }

    void OnDestroy()
    {
        closed = true;
        if (Current == this) Current = null;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        BackendSession.StateChanged -= HandleSessionStateChanged;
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
        Place(statusText.rectTransform, new Vector2(0.5f, 0f), new Vector2(1000f, 76f), new Vector2(0f, 295f));
        errorPanel = new GameObject("StartupError", typeof(RectTransform), typeof(Image));
        errorPanel.transform.SetParent(safeArea, false);
        Place((RectTransform)errorPanel.transform, Vector2.one * 0.5f, new Vector2(1020f, 530f), Vector2.zero);
        errorPanel.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.16f, 0.98f);
        errorTitle = CreateText("Title", errorPanel.transform, 48f);
        Place(errorTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(940f, 90f), new Vector2(0f, -95f));
        errorBody = CreateText("Message", errorPanel.transform, 36f);
        Place(errorBody.rectTransform, Vector2.one * 0.5f, new Vector2(920f, 175f), new Vector2(0f, 0f));
        var buttonObject = new GameObject("RetryOrUpdate", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(errorPanel.transform, false);
        Place((RectTransform)buttonObject.transform, new Vector2(0.5f, 0f), new Vector2(650f, 94f), new Vector2(0f, 90f));
        Image buttonImage = buttonObject.GetComponent<Image>();
        buttonImage.color = new Color(1f, 0.43f, 0.08f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = buttonImage;
        button.onClick.AddListener(HandleAction);
        actionText = CreateText("Label", buttonObject.transform, 38f);
        Place(actionText.rectTransform, Vector2.one * 0.5f, new Vector2(620f, 85f), Vector2.zero);
        errorPanel.SetActive(false);
        ApplySafeArea();
    }

    TMP_Text CreateText(string name, Transform parent, float size)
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
    }
}
