using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;

/// <summary>
/// The only production route into Main. It lives in the lightweight
/// BackendStartup scene, verifies the guest session, then activates Main behind
/// the persistent startup view. The view waits for Main's initialization before
/// offering the start tap. Failure leaves the player on the retry UI.
/// </summary>
public sealed class BackendStartupGate : MonoBehaviour
{
    public const string StartupSceneName = "BackendStartup";
    public const string DefaultGameplaySceneName = "Main";

    [SerializeField] private string gameplaySceneName = DefaultGameplaySceneName;
    [SerializeField] private Font messageFont;
    [SerializeField] private BackendStartupLoadingView loadingView;

    ProjectSBackendSettings settings;
    CancellationTokenSource cancellationTokenSource;
    RemoteGuestBootstrapService bootstrapService;
    Exception lastFailure;
    bool isConnecting;
    bool isLoadingGameplayScene;
    AsyncOperation gameplayLoadOperation;

    void Awake()
    {
        settings = ProjectSBackendSettings.LoadFromResources();
        cancellationTokenSource = new CancellationTokenSource();
        if (loadingView == null) loadingView = FindFirstObjectByType<BackendStartupLoadingView>();
        EnsureBootCamera();
    }

    async void Start() => await BeginStartupAsync();

    async Task BeginStartupAsync()
    {
        if (isConnecting || isLoadingGameplayScene) return;
        loadingView?.BeginAttempt(this, gameplaySceneName);
        loadingView?.SetProgress(5f, "게임 서버에 연결하고 있습니다");
        if (settings == null)
        {
            if (MustFailClosedWithoutSettings())
            {
                SetFailure(new InvalidOperationException("The backend startup settings are missing."));
                return;
            }

            BackendSession.MarkBypassed();
            await LoadGameplaySceneAsync();
            return;
        }

        if (!settings.RequiresSuccessfulHandshakeForCurrentBuild)
        {
            BackendSession.MarkBypassed();
            await LoadGameplaySceneAsync();
            return;
        }

        await AttemptHandshakeAsync();
    }

    public void RetryHandshake()
    {
        _ = BeginStartupAsync();
    }

    async Task AttemptHandshakeAsync()
    {
        if (isConnecting || isLoadingGameplayScene)
        {
            return;
        }

        isConnecting = true;
        lastFailure = null;
        BackendSession.MarkConnecting();
        try
        {
            await PlayerAccountReset.RecoverBeforeBootstrapAsync(cancellationTokenSource.Token);
            if (settings == null || !settings.IsConfigured)
            {
                throw new InvalidOperationException("The backend startup settings are incomplete.");
            }

            // The live API rejects client-authored full snapshots. Until the
            // remaining gameplay writes move to server-owned commands, do not
            // admit a release client that cannot save its progress safely.
            if (string.Equals(settings.Environment, "live", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Live gameplay requires server-authoritative economy commands.");
            }

            bootstrapService ??= new RemoteGuestBootstrapService(settings);
            RemoteGuestBootstrapResult result = await bootstrapService.HandshakeAsync(
                cancellationTokenSource.Token);
            BackendSession.MarkReady(result);
            Debug.Log(result.ToLogMessage(), this);
            string languageCode = result.EconomySnapshot?.profileState?.profile?.languageCode
                ?? result.Bootstrap?.state?.profile?.languageCode;
            loadingView?.SetProgress(55f, "게임 정보를 확인하고 있습니다");
            await PreloadBossRankingAsync();
            loadingView?.SetProgress(65f, "화면을 준비하고 있습니다");
            await LoadGameplaySceneAsync(languageCode);
        }
        catch (OperationCanceledException) when (cancellationTokenSource.IsCancellationRequested)
        {
            // Expected when the app is closing or this startup scene is replaced.
        }
        catch (RemoteServiceAccessException exception)
        {
            lastFailure = exception;
            BackendSession.MarkServiceBlocked(exception.ServiceControl);
            Debug.LogWarning(
                $"[BackendStartup] Main entry blocked by service control: " +
                $"{exception.ServiceControl?.access ?? "UNAVAILABLE"}. {ClientDiagnostic()}",
                this);
        }
        catch (RemotePlayerApiException exception)
            when (string.Equals(
                exception.ErrorCode,
                "SERVICE_CONTROL_UNAVAILABLE",
                StringComparison.Ordinal))
        {
            lastFailure = exception;
            BackendSession.MarkServiceUnavailable(exception);
            Debug.LogWarning("[BackendStartup] Service control is unavailable. Main remains blocked.", this);
        }
        catch (RemotePlayerApiException exception)
            when (IsServiceControlRejection(exception.ErrorCode))
        {
            lastFailure = exception;
            BackendSession.MarkServiceBlocked(exception.ServiceControl);
            Debug.LogWarning(
                $"[BackendStartup] Main entry blocked by {exception.ErrorCode}. {ClientDiagnostic()}",
                this);
        }
        catch (Exception exception)
        {
            SetFailure(exception);
        }
        finally
        {
            isConnecting = false;
        }
    }

    async Task PreloadBossRankingAsync()
    {
        string identity = settings.Environment + "." + BackendSession.HandshakeResult.Bootstrap.state.playerId;
        using CancellationTokenSource preload = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationTokenSource.Token);
        // A boss-only outage must not indefinitely hold the whole game at startup.
        preload.CancelAfter(TimeSpan.FromSeconds(5));
        using IDisposable overlay = PlayLoading.SuppressBackendRequestOverlay();
        try
        {
            BossRankingResponse ranking = await bootstrapService.LoadBossRankingAsync(preload.Token);
            preload.Token.ThrowIfCancellationRequested();
            if (!BackendSession.BossRankings.Store(identity, ranking, Time.realtimeSinceStartupAsDouble))
                throw new InvalidOperationException("The boss preload response is incomplete.");
        }
        catch (Exception exception) when (!cancellationTokenSource.IsCancellationRequested
            && BackendSession.State == BackendSessionState.Ready)
        {
            // The boss UI can retry quietly. Service-control rejections still
            // propagate to the entry gate and keep Main blocked.
            Debug.LogWarning($"[BackendStartup] Boss preload will retry in the boss screen: {exception.Message}", this);
        }
    }

    async Task LoadGameplaySceneAsync(string languageCode = null)
    {
        if (isLoadingGameplayScene)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(gameplaySceneName))
        {
            SetFailure(new InvalidOperationException("A gameplay scene name is required."));
            return;
        }

        isLoadingGameplayScene = true;
        try
        {
            if (loadingView == null)
                throw new InvalidOperationException("The startup loading view is required to cover Main's initialization.");
            loadingView?.SetProgress(65f, "화면을 준비하고 있습니다");
            // A pending scene blocks other Addressables operations. Warm up before
            // the first preload; a changed locale on retry is applied by the view
            // after activation, while its opaque overlay still covers Main.
            if (gameplayLoadOperation == null)
                await LocalizationWarmup.PrepareAsync(languageCode, cancellationTokenSource.Token);
            cancellationTokenSource.Token.ThrowIfCancellationRequested();
            loadingView.SetGameplayLanguage(languageCode ?? LocalizationSettings.SelectedLocale?.Identifier.Code);
            loadingView?.SetProgress(75f, "게임을 불러오고 있습니다");

            if (gameplayLoadOperation == null)
            {
                gameplayLoadOperation = SceneManager.LoadSceneAsync(gameplaySceneName, LoadSceneMode.Single);
                if (gameplayLoadOperation == null)
                    throw new InvalidOperationException($"Could not load scene '{gameplaySceneName}'.");
                gameplayLoadOperation.allowSceneActivation = false;
            }
            // Activate under the persistent view so Main can finish Awake/Start
            // and its data load before the view offers a start tap.
            while (gameplayLoadOperation.progress < 0.9f)
            {
                cancellationTokenSource.Token.ThrowIfCancellationRequested();
                loadingView.ReportSceneProgress(gameplayLoadOperation.progress);
                await Task.Yield();
            }
            cancellationTokenSource.Token.ThrowIfCancellationRequested();
            if (!BackendSession.CanEnterGameplay)
                throw new InvalidOperationException("The backend session no longer permits game entry.");
            gameplayLoadOperation.allowSceneActivation = true;
            while (!gameplayLoadOperation.isDone)
            {
                await Task.Yield();
            }
        }
        catch (OperationCanceledException) when (cancellationTokenSource.IsCancellationRequested)
        {
            isLoadingGameplayScene = false;
        }
        catch (Exception exception)
        {
            isLoadingGameplayScene = false;
            // A service rejection during preloading already has its own
            // error/action UI. Preserve that state and the pending preload for retry.
            if (!IsServiceBlockedState(BackendSession.State)) SetFailure(exception);
        }
    }

    void SetFailure(Exception exception)
    {
        lastFailure = exception;
        BackendSession.MarkFailed(exception);
        if (loadingView != null) loadingView.ShowFailure(exception);
        Debug.LogWarning(
            "[BackendStartup] Guest handshake failed. Main will remain blocked until retry succeeds. " +
            exception.Message,
            this);
    }

    void OnGUI()
    {
        if (loadingView != null && loadingView.IsVisible) return;
        Color previousColor = GUI.color;
        GUI.color = new Color(0.035f, 0.055f, 0.09f, 1f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previousColor;

        float panelWidth = Mathf.Min(620f, Screen.width - 48f);
        bool serviceBlocked = IsServiceBlockedState(BackendSession.State);
        float panelHeight = lastFailure == null ? 230f : 360f;
        Rect panelRect = new(
            (Screen.width - panelWidth) * 0.5f,
            (Screen.height - panelHeight) * 0.5f,
            panelWidth,
            panelHeight);

        GUIStyle panelStyle = new(GUI.skin.box);
        panelStyle.normal.background = Texture2D.whiteTexture;
        GUI.color = new Color(0.1f, 0.15f, 0.23f, 0.98f);
        GUI.Box(panelRect, GUIContent.none, panelStyle);
        GUI.color = previousColor;

        GUIStyle titleStyle = CreateLabelStyle(34, FontStyle.Bold, Color.white);
        GUIStyle bodyStyle = CreateLabelStyle(21, FontStyle.Normal, new Color(0.83f, 0.88f, 0.95f));
        bool snapshotRecoveryFailed = IsSnapshotRecoveryFailure(lastFailure);
        string title = serviceBlocked ? ServiceBlockedTitle()
            : snapshotRecoveryFailed ? "저장 데이터 확인이 필요합니다"
            : BackendSession.State == BackendSessionState.Ready ? "게임을 준비하는 중입니다"
            : "게임 서버에 연결하는 중입니다";
        GUI.Label(
            new Rect(panelRect.x + 24f, panelRect.y + 42f, panelRect.width - 48f, 50f),
            title,
            titleStyle);

        if (lastFailure == null)
        {
            GUI.Label(
                new Rect(panelRect.x + 24f, panelRect.y + 118f, panelRect.width - 48f, 42f),
                "잠시만 기다려주세요.",
                bodyStyle);
            return;
        }

        string failureMessage = serviceBlocked
            ? ServiceBlockedMessage()
            : snapshotRecoveryFailed
                ? "저장 데이터 동기화에 실패했습니다.\n앱을 삭제하지 말고 고객 지원에 문의해주세요."
            : "서버에 연결할 수 없습니다.\n인터넷 연결을 확인한 뒤 다시 시도해주세요.";
        GUI.Label(
            new Rect(panelRect.x + 24f, panelRect.y + 118f, panelRect.width - 48f, 70f),
            failureMessage,
            bodyStyle);

        GUIStyle buttonStyle = new(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            font = messageFont != null ? messageFont : GUI.skin.font,
            fontSize = 22,
            fontStyle = FontStyle.Bold
        };
        string actionLabel = BackendSession.State == BackendSessionState.UpdateRequired
            && !string.IsNullOrWhiteSpace(BackendSession.ServiceControl?.storeUrl)
            ? "업데이트 페이지 열기"
            : "다시 시도";
        if (GUI.Button(
                new Rect(panelRect.x + (panelRect.width - 200f) * 0.5f, panelRect.y + 235f, 200f, 52f),
                actionLabel,
                buttonStyle))
        {
            if (actionLabel == "업데이트 페이지 열기")
            {
                Application.OpenURL(BackendSession.ServiceControl.storeUrl);
            }
            else
            {
                RetryHandshake();
            }
        }
    }

    internal static bool IsSnapshotRecoveryFailure(Exception failure)
    {
        return failure is InvalidDataException
            || failure is RemotePlayerApiException api
                && string.Equals(api.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal);
    }

    string ClientDiagnostic() =>
        $"platform={ProjectSClientPlatform.Current}, version={settings?.ClientVersion ?? Application.version}, " +
        $"build={settings?.ClientBuild ?? 0}, environment={settings?.Environment ?? ProjectSClientPlatform.Unknown}";

    internal static bool IsServiceBlockedState(BackendSessionState sessionState)
    {
        return sessionState == BackendSessionState.UpdateRequired
            || sessionState == BackendSessionState.Maintenance
            || sessionState == BackendSessionState.ReadOnly
            || sessionState == BackendSessionState.ServiceUnavailable;
    }

    static bool IsServiceControlRejection(string errorCode)
    {
        return string.Equals(errorCode, "CLIENT_UPDATE_REQUIRED", StringComparison.Ordinal)
            || string.Equals(errorCode, "SERVICE_MAINTENANCE", StringComparison.Ordinal)
            || string.Equals(errorCode, "SERVICE_READ_ONLY", StringComparison.Ordinal);
    }

    internal static string ServiceBlockedTitle()
    {
        return BackendSession.State switch
        {
            BackendSessionState.UpdateRequired => "업데이트가 필요합니다",
            BackendSessionState.ReadOnly => "현재 읽기 전용 상태입니다",
            BackendSessionState.Maintenance => "서버 점검 중입니다",
            _ => "서버 상태를 확인할 수 없습니다"
        };
    }

    internal static string ServiceBlockedMessage()
    {
        string configuredMessage = BackendSession.ServiceControl?.message?.ko;
        if (!string.IsNullOrWhiteSpace(configuredMessage))
        {
            return configuredMessage;
        }

        return BackendSession.State switch
        {
            BackendSessionState.UpdateRequired => "최신 버전으로 업데이트한 뒤 다시 실행해주세요.",
            BackendSessionState.ReadOnly => "현재 게임에 입장할 수 없습니다. 잠시 후 다시 시도해주세요.",
            BackendSessionState.Maintenance => "점검이 끝난 뒤 다시 시도해주세요.",
            _ => "안전을 위해 게임 진입을 중단했습니다. 잠시 후 다시 시도해주세요."
        };
    }

    GUIStyle CreateLabelStyle(int fontSize, FontStyle fontStyle, Color color)
    {
        GUIStyle style = new(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            font = messageFont != null ? messageFont : GUI.skin.font,
            fontSize = fontSize,
            fontStyle = fontStyle,
            wordWrap = true
        };
        style.normal.textColor = color;
        return style;
    }

    void EnsureBootCamera()
    {
        if (GetComponentInChildren<Camera>() != null)
        {
            return;
        }

        GameObject cameraObject = new("BackendStartupCamera");
        cameraObject.transform.SetParent(transform, false);
        Camera bootCamera = cameraObject.AddComponent<Camera>();
        bootCamera.clearFlags = CameraClearFlags.SolidColor;
        bootCamera.backgroundColor = new Color(0.035f, 0.055f, 0.09f, 1f);
        bootCamera.orthographic = true;
    }

    static bool MustFailClosedWithoutSettings()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        return false;
#else
        return true;
#endif
    }

    void OnDestroy()
    {
        cancellationTokenSource?.Cancel();
        cancellationTokenSource?.Dispose();
        bootstrapService?.Dispose();
    }

    /// <summary>
    /// Keeps an editor started directly from Main from silently bypassing a
    /// configured internal-test gate. Production starts in BackendStartup from
    /// Build Settings, so Main normally never appears before this check.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void RedirectDirectGameplayEntryWhenRequired()
    {
        ProjectSBackendSettings startupSettings = ProjectSBackendSettings.LoadFromResources();
        if (startupSettings == null
            || !startupSettings.RequiresSuccessfulHandshakeForCurrentBuild
            || BackendSession.CanEnterGameplay)
        {
            return;
        }

        Scene activeScene = SceneManager.GetActiveScene();
        if (!string.Equals(activeScene.name, DefaultGameplaySceneName, StringComparison.Ordinal))
        {
            return;
        }

        Debug.LogWarning("[BackendStartup] Main was opened before the required guest handshake. Redirecting to BackendStartup.");
        SceneManager.LoadScene(StartupSceneName, LoadSceneMode.Single);
    }
}
