using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using TMPro;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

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
    [SerializeField] private TermsAgreementPopup termsAgreement;
    [SerializeField] private GameObject loginSelection;
    [SerializeField] private GameObject guestAccountPopup;
    [SerializeField] private Button appleButton;
    [SerializeField] private Button googleButton;
    [SerializeField] private Button guestButton;
    [SerializeField] private TMP_Text loginStatus;

    ProjectSBackendSettings settings;
    CancellationTokenSource cancellationTokenSource;
    RemoteGuestBootstrapService bootstrapService;
    Exception lastFailure;
    bool startupAllowed;
    bool isConnecting;
    bool guestChosen;
    // Automatic first launch may also choose a guest. Only an explicit choice
    // may cancel a pending account deletion on the server.
    bool guestChosenExplicitly;
    bool firstLaunchStartConfirmed;
    bool awaitingFirstLaunchStart;
    bool providerConnecting;
    string signupTicket, signupUser, googleSignupTicket;
    bool isLoadingGameplayScene;
    AsyncOperation gameplayLoadOperation;
    bool GuestNoticeIsOpen => guestAccountPopup != null && guestAccountPopup.activeInHierarchy;
    bool CanChooseLogin => startupAllowed && loginSelection != null && loginSelection.activeInHierarchy
        && !providerConnecting && !isConnecting && !isLoadingGameplayScene;

    void Awake()
    {
        settings = ProjectSBackendSettings.LoadFromResources();
        cancellationTokenSource = new CancellationTokenSource();
        if (loadingView == null) loadingView = FindFirstObjectByType<BackendStartupLoadingView>();
        if (IsFreshAutomaticGuest()) loadingView?.HideSettingsForFirstLaunch();
        // A designer can leave the dialog visible while editing the startup scene.
        if (termsAgreement != null) termsAgreement.gameObject.SetActive(false);
        EnsureBootCamera();
    }

    bool IsFreshAutomaticGuest()
    {
#if PROJECTS_INTERNAL_BILLING_TEST || PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        return false;
#else
        if (settings == null || !settings.RequiresSuccessfulHandshakeForCurrentBuild) return false;
        bool automaticGuestEnvironment = settings.Environment == "live";
#if UNITY_EDITOR
        automaticGuestEnvironment |= EditorFirstLaunchTest.Active && settings.Environment == "dev";
#endif
        return automaticGuestEnvironment && GuestLoginSession.IsFirstLaunch(settings.IdentityPoolId)
            && !AppleLoginSession.CanResume(settings) && !GoogleLoginSession.CanResume(settings)
            && !GuestLoginSession.ShouldResume(settings.IdentityPoolId);
#endif
    }

    async void Start()
    {
        // Gate the automatic live guest path, provider login and pending sign-out notices alike.
        if (!TermsAgreementStore.IsCurrent)
        {
            CancellationToken token = cancellationTokenSource.Token;
            try
            {
                if (termsAgreement == null || loadingView == null)
                    throw new InvalidOperationException("BackendStartup requires the title and terms dialog.");
                if (loginSelection != null) loginSelection.SetActive(false);
                await PrepareAgreementLanguageAsync(token);
                loadingView.ShowTitleForInput();
                await termsAgreement.WaitForAgreementAsync(token);
                token.ThrowIfCancellationRequested();
                TermsAgreementStore.Accept();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                if (this != null) SetFailure(error);
                return;
            }
        }
        startupAllowed = true;
#if UNITY_ANDROID && !UNITY_EDITOR
        RewardedAdConsentCoordinator.GatherConsentAtLaunch();
#endif
        string sessionNotice = GuestLoginSession.ConsumePendingSessionNotice();
        if (!string.IsNullOrEmpty(sessionNotice))
        {
            ShowLoginSelection(sessionNotice);
            return;
        }
        await BeginStartupAsync();
    }

    async Task PrepareAgreementLanguageAsync(CancellationToken token)
    {
        // A fresh install has no profile yet. Unity's default startup locale is English.
        bool firstLaunch = !PlayerPrefs.HasKey(ProjectSInitialLanguageResolver.LocalePreferenceKey)
            || (settings != null && GuestLoginSession.IsFirstLaunch(settings.IdentityPoolId));
        await LocalizationSettings.InitializationOperation.Task;
        token.ThrowIfCancellationRequested();
        if (!firstLaunch) return;
        var locale = LocalizationSettings.AvailableLocales.GetLocale(ProjectSInitialLanguageResolver.ResolveForNewProfile());
        if (locale == null || locale == LocalizationSettings.SelectedLocale) return;
        LocalizationSettings.SelectedLocale = locale;
        await LocalizationSettings.InitializationOperation.Task;
        token.ThrowIfCancellationRequested();
    }

    async Task BeginStartupAsync()
    {
        if (!startupAllowed || GuestNoticeIsOpen || providerConnecting || isConnecting || isLoadingGameplayScene || awaitingFirstLaunchStart) return;
        bool serverLogin = settings != null && settings.RequiresSuccessfulHandshakeForCurrentBuild;
#if PROJECTS_INTERNAL_BILLING_TEST || PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        // A billing-only build must never enter via a local/offline session.
        if (!serverLogin)
        {
            SetFailure(new InvalidOperationException("The internal billing test requires a live server handshake."));
            return;
        }
#endif
#if !PROJECTS_INTERNAL_BILLING_TEST && !PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        // Live launch: a brand-new install starts as a guest without the login screen.
        // Account linking (Google/Apple) lives in Settings; explicit logout still shows the selection.
        bool automaticGuestEnvironment = settings != null && settings.Environment == "live";
#if UNITY_EDITOR
        automaticGuestEnvironment |= EditorFirstLaunchTest.Active && settings != null && settings.Environment == "dev";
#endif
        if (serverLogin && !guestChosen && automaticGuestEnvironment
            && GuestLoginSession.IsFirstLaunch(settings.IdentityPoolId)
            && !AppleLoginSession.CanResume(settings) && !GoogleLoginSession.CanResume(settings))
        {
            // The first start tap belongs before loading. The ready tutorial is
            // revealed directly, without requiring a second tap on the title.
            // A legacy guest identity may exist even without the newer preference.
            // Preserve its returning-player flow instead of treating it as new.
            if (!GuestLoginSession.ShouldResume(settings.IdentityPoolId))
            {
                awaitingFirstLaunchStart = true;
                try
                {
                    if (loadingView == null) throw new InvalidOperationException("The startup loading view is required.");
                    await loadingView.WaitForFirstLaunchTapAsync(cancellationTokenSource.Token);
                    cancellationTokenSource.Token.ThrowIfCancellationRequested();
                    firstLaunchStartConfirmed = true;
                }
                catch (OperationCanceledException) { return; }
                catch (Exception error) { if (this != null) SetFailure(error); return; }
                finally { awaitingFirstLaunchStart = false; }
            }
            guestChosen = true;
        }
#endif
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (serverLogin && !GoogleLoginSession.CanResume(settings))
#else
        if (serverLogin && !guestChosen && !AppleLoginSession.CanResume(settings) && !GoogleLoginSession.CanResume(settings)
            && !GuestLoginSession.ShouldResume(settings.IdentityPoolId))
#endif
        {
            if (loginSelection == null)
            {
                SetFailure(new InvalidOperationException("The login selection is missing."));
                return;
            }
            ShowLoginSelection();
            return;
        }
        if (loginSelection != null) loginSelection.SetActive(false);
        loadingView?.BeginAttempt(this, gameplaySceneName, firstLaunchStartConfirmed);
        loadingView?.SetProgressKey(5f, "system.loading.server");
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

    public void ShowGuestLoginNotice()
    {
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        return;
#else
        if (!CanChooseLogin || guestAccountPopup == null || GuestNoticeIsOpen) return;
        guestAccountPopup.SetActive(true);
        RefreshLoginButtons();
#endif
    }

    public void CloseGuestLoginNotice()
    {
        if (!GuestNoticeIsOpen) return;
        guestAccountPopup.SetActive(false);
        RefreshLoginButtons();
    }

    public void ContinueAsGuest()
    {
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        return;
#else
        if (!CanChooseLogin || !GuestNoticeIsOpen) return;
        guestAccountPopup.SetActive(false);
        signupTicket = signupUser = null;
        googleSignupTicket = null;
        guestChosen = true;
        guestChosenExplicitly = true;
        _ = BeginStartupAsync();
#endif
    }

    void ShowLoginSelection(string statusKey = null)
    {
        firstLaunchStartConfirmed = false;
        guestChosenExplicitly = false;
        if (loginSelection == null) return;
        loadingView?.ShowTitleForInput();
        loginSelection.SetActive(true);
        SetLoginStatus(statusKey);
        RefreshLoginButtons();
    }

    void RefreshLoginButtons()
    {
        bool canChoose = CanChooseLogin && !GuestNoticeIsOpen;
        if (appleButton != null) appleButton.interactable = canChoose && AppleLoginSession.IsSupported(settings)
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
            && false
#endif
            ;
        if (googleButton != null) googleButton.interactable = canChoose && GoogleLoginSession.IsSupported(settings);
        if (guestButton != null) guestButton.interactable = canChoose
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
            && false
#endif
            ;
    }

    void SetLoginStatus(string key)
    {
        if (loginStatus == null) return;
        if (string.IsNullOrEmpty(key))
        {
            SystemUiLocalizedLabel.SetRaw(loginStatus, string.Empty);
            loginStatus.gameObject.SetActive(false);
            return;
        }
        loginStatus.gameObject.SetActive(true);
        SystemUiLocalizedLabel.Bind(loginStatus, key);
    }

    public async void ContinueWithApple()
    {
        if (!CanChooseLogin || GuestNoticeIsOpen || !AppleLoginSession.IsSupported(settings)) return;
        providerConnecting = true;
        googleSignupTicket = null;
        RefreshLoginButtons();
        string status = null;
        bool ready = false;
        try
        {
            CancellationToken token = cancellationTokenSource.Token;
            if (signupTicket != null)
            {
                var reply = await AppleLoginSession.ConfirmSignupAsync(settings, signupTicket, token);
                AppleLoginSession.Activate(settings, reply, signupUser);
                signupTicket = signupUser = null;
                ready = true;
            }
            else
            {
                var (reply, user) = await AppleLoginSession.AuthenticateAsync(settings, null, token);
                if (!string.IsNullOrEmpty(reply.signupTicket))
                {
                    signupTicket = reply.signupTicket;
                    signupUser = user;
                    status = "system.apple.confirm_signup";
                }
                else
                {
                    AppleLoginSession.Activate(settings, reply, user);
                    ready = true;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            signupTicket = signupUser = null;
            status = AppleLoginException.MessageKey(error);
        }
        finally { providerConnecting = false; }

        if (this == null) return;
        if (ready) await BeginStartupAsync();
        else ShowLoginSelection(status);
    }

    public async void ContinueWithGoogle()
    {
        if (!CanChooseLogin || GuestNoticeIsOpen || !GoogleLoginSession.IsSupported(settings)) return;
        providerConnecting = true;
        signupTicket = signupUser = null;
        RefreshLoginButtons();
        string status = null;
        bool ready = false;
        try
        {
            CancellationToken token = cancellationTokenSource.Token;
            var reply = googleSignupTicket == null
                ? await GoogleLoginSession.AuthenticateAsync(settings, null, token)
                : await GoogleLoginSession.ConfirmSignupAsync(settings, googleSignupTicket, token);
            token.ThrowIfCancellationRequested();
            googleSignupTicket = string.IsNullOrEmpty(reply.signupTicket) ? null : reply.signupTicket;
            if (googleSignupTicket != null)
                status = "system.google.confirm_signup";
            else
            {
                GoogleLoginSession.Activate(settings, reply);
                ready = true;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            googleSignupTicket = null;
            status = GoogleLoginException.MessageKey(error);
        }
        finally { providerConnecting = false; }

        if (this == null) return;
        if (ready) await BeginStartupAsync();
        else ShowLoginSelection(status);
    }

    public void RetryHandshake()
    {
        _ = BeginStartupAsync();
    }

    void RequireGoogleSignIn(Exception exception)
    {
        GoogleLoginSession.Clear(settings);
        GuestLoginSession.Remember(settings.IdentityPoolId, false);
        guestChosen = false;
        BackendSession.MarkSignedOut();
        ShowLoginSelection(GoogleLoginException.MessageKey(exception));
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
            if (GoogleLoginSession.CanResume(settings))
                await GoogleLoginSession.RestoreAsync(settings, cancellationTokenSource.Token);
            else if (AppleLoginSession.CanResume(settings))
                await AppleLoginSession.RestoreAsync(settings, cancellationTokenSource.Token);
            else
                await PlayerAccountReset.RecoverBeforeBootstrapAsync(cancellationTokenSource.Token);
            if (settings == null || !settings.IsConfigured)
            {
                throw new InvalidOperationException("The backend startup settings are incomplete.");
            }

            if (string.Equals(settings.Environment, "live", StringComparison.Ordinal))
            {
#if PROJECTS_INTERNAL_BILLING_TEST
                // This build profile is limited by a fixed guest identity and
                // must also be restricted by server and network policy.
                ProjectSInternalBillingTestConfig.LoadRequired(settings);
#elif PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
                if (!GoogleLoginSession.IsActive || !GoogleLoginSession.IsSupported(settings))
                    throw new InvalidOperationException("An approved Google session is required for the billing trial.");
#else
                // Public launch: gems are client-owned like gold, and the live
                // API now accepts the client's save with a purchased-gem ack.
#endif
            }

            RemoteGuestBootstrapResult result = await HandshakeAsync(cancellationTokenSource.Token);
            cancellationTokenSource.Token.ThrowIfCancellationRequested();
#if UNITY_EDITOR
            if (EditorFirstLaunchTest.Active
                && (settings.Environment != "dev"
                    || result.Bootstrap?.state?.storageMode != RemotePlayerState.ServerOnlyStorageMode
                    || result.Bootstrap.state.tutorialEligibleVersion <= 0
                    || result.Bootstrap.state.profile == null
                    || result.Bootstrap.state.profile.tutorialComplete))
                throw new InvalidOperationException("The DEV test account is not a new tutorial-eligible server player.");
#endif
#if PROJECTS_INTERNAL_BILLING_TEST
            if (!string.Equals(settings.Environment, "live", StringComparison.Ordinal)
                || result.Bootstrap.capabilities?.googlePlayLiveIap != true)
                throw new InvalidOperationException("The server has not enabled this internal billing test identity.");
#elif PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
            if (!GoogleLiveBillingTestPolicy.AllowsEntry(true, Application.platform == RuntimePlatform.Android,
                settings.Environment, Application.identifier, GoogleLoginSession.IsSupported(settings),
                GoogleLoginSession.IsActive, result.Bootstrap.capabilities?.googlePlayLiveGoogleAccount == true,
                GoogleLoginSession.PlayerId, result.Bootstrap.state?.playerId))
                throw new InvalidOperationException("The server has not approved this Google billing test session.");
#endif
            if (GoogleLoginSession.IsActive)
            {
                if (result.Bootstrap.state?.playerId != GoogleLoginSession.PlayerId)
                    throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
            }
            else if (AppleLoginSession.IsActive)
            {
                if (result.Bootstrap.state?.playerId != AppleLoginSession.PlayerId)
                    throw new AppleLoginException("APPLE_ACCOUNT_CHANGED");
            }
            else
                GuestLoginSession.Remember(settings.IdentityPoolId, true);
            BackendSession.MarkReady(result);
            Debug.Log(result.ToLogMessage(), this);
            string languageCode = result.EconomySnapshot?.profileState?.profile?.languageCode
                ?? result.Bootstrap?.state?.profile?.languageCode;
            if (string.IsNullOrWhiteSpace(languageCode))
            {
                // First run for this profile only: follow the device language once. GameManager
                // stores the prepared locale in the profile, so later launches use the saved language.
                languageCode = ProjectSInitialLanguageResolver.ResolveForNewProfile();
            }
            loadingView?.SetProgressKey(55f, "system.loading.info");
            await PreloadBossRankingAsync();
            loadingView?.SetProgressKey(65f, "system.loading.screen");
            await LoadGameplaySceneAsync(languageCode);
        }
        catch (OperationCanceledException) when (cancellationTokenSource.IsCancellationRequested)
        {
            // Expected when the app is closing or this startup scene is replaced.
        }
        catch (GoogleLoginException exception) when (exception.Code == "GOOGLE_SESSION_EXPIRED")
        {
            RequireGoogleSignIn(exception);
        }
        catch (RemotePlayerApiException exception)
            when (exception.ErrorCode is "GOOGLE_SIGN_IN_REQUIRED" or "GOOGLE_SESSION_EXPIRED")
        {
            RequireGoogleSignIn(exception);
        }
        catch (AppleLoginException exception) when (exception.Code == "APPLE_SESSION_EXPIRED")
        {
            AppleLoginSession.Clear(settings);
            GuestLoginSession.Remember(settings.IdentityPoolId, false);
            guestChosen = false;
            BackendSession.MarkSignedOut();
            ShowLoginSelection(AppleLoginException.MessageKey(exception));
        }
        catch (RemotePlayerApiException exception)
            when (exception.ErrorCode is "APPLE_SIGN_IN_REQUIRED" or "APPLE_SESSION_EXPIRED")
        {
            AppleLoginSession.Clear(settings);
            GuestLoginSession.Remember(settings.IdentityPoolId, false);
            guestChosen = false;
            BackendSession.MarkSignedOut();
            ShowLoginSelection(AppleLoginException.MessageKey(exception));
        }
        catch (RemotePlayerApiException exception) when (exception.ErrorCode is
            "ACCOUNT_WITHDRAWAL_PENDING" or "ACCOUNT_SESSION_EXPIRED" or "ACCOUNT_RETIRED")
        {
            AppleLoginSession.Clear(settings);
            GoogleLoginSession.Clear(settings);
            GuestLoginSession.Remember(settings.IdentityPoolId, false);
            guestChosen = false;
            BackendSession.MarkSignedOut();
            ShowLoginSelection();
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
            if (this != null && loginSelection != null && loginSelection.activeInHierarchy)
                RefreshLoginButtons();
        }
    }

    async Task<RemoteGuestBootstrapResult> HandshakeAsync(CancellationToken token)
    {
        bootstrapService ??= new RemoteGuestBootstrapService(settings);
        try
        {
            if (ShouldOpenGuestSession(guestChosen, guestChosenExplicitly, AppleLoginSession.IsActive, GoogleLoginSession.IsActive))
                await bootstrapService.OpenGuestSessionAsync(settings, token);
            return await bootstrapService.HandshakeAsync(token);
        }
        catch (RemotePlayerApiException error) when (!AppleLoginSession.IsActive && !GoogleLoginSession.IsActive
            && error.ErrorCode is "APPLE_SIGN_IN_REQUIRED" or "GOOGLE_SIGN_IN_REQUIRED" or "ACCOUNT_RETIRED")
        {
            // Older builds left the original guest identity on disk after linking it.
            GuestLoginSession.ForgetLinkedGuest(settings.IdentityPoolId);
            bootstrapService.Dispose();
            bootstrapService = null;
            if (!guestChosen) throw;
            token.ThrowIfCancellationRequested();
            bootstrapService = new RemoteGuestBootstrapService(settings);
            return await bootstrapService.HandshakeAsync(token);
        }
    }

    static bool ShouldOpenGuestSession(bool chosen, bool explicitlyChosen, bool appleActive, bool googleActive)
        => chosen && explicitlyChosen && !appleActive && !googleActive;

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
            loadingView?.SetProgressKey(65f, "system.loading.screen");
            // A pending scene blocks other Addressables operations. Warm up before
            // the first preload; a changed locale on retry is applied by the view
            // after activation, while its opaque overlay still covers Main.
            if (gameplayLoadOperation == null)
                await LocalizationWarmup.PrepareAsync(languageCode, cancellationTokenSource.Token);
            cancellationTokenSource.Token.ThrowIfCancellationRequested();
            loadingView.SetGameplayLanguage(languageCode ?? LocalizationSettings.SelectedLocale?.Identifier.Code);
            loadingView?.SetProgressKey(75f, "system.loading.scene");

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
            : snapshotRecoveryFailed ? SystemUiCopy.Get("system.title.recovery")
            : BackendSession.State == BackendSessionState.Ready ? SystemUiCopy.Get("system.title.preparing")
            : SystemUiCopy.Get("system.title.connecting");
        GUI.Label(
            new Rect(panelRect.x + 24f, panelRect.y + 42f, panelRect.width - 48f, 50f),
            title,
            titleStyle);

        if (lastFailure == null)
        {
            GUI.Label(
                new Rect(panelRect.x + 24f, panelRect.y + 118f, panelRect.width - 48f, 42f),
                SystemUiCopy.Get("system.please_wait"),
                bodyStyle);
            return;
        }

        string failureMessage = serviceBlocked
            ? ServiceBlockedMessage()
            : snapshotRecoveryFailed
                ? SystemUiCopy.Get("system.error.recovery")
            : SystemUiCopy.Get("system.error.connection");
        GUI.Label(
            new Rect(panelRect.x + 24f, panelRect.y + 118f, panelRect.width - 48f, 70f),
            failureMessage,
            bodyStyle);

        GUIStyle buttonStyle = new(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            font = UiTypographyTheme.Current != null
                ? UiTypographyTheme.Current.GetUnityFont(LocalizationSettings.SelectedLocale?.Identifier.Code, messageFont != null ? messageFont : GUI.skin.font, UiTextRole.Action)
                : messageFont != null ? messageFont : GUI.skin.font,
            fontSize = 22,
            fontStyle = UiTypographyTheme.Current != null ? FontStyle.Normal : FontStyle.Bold
        };
        bool canOpenStore = BackendSession.State == BackendSessionState.UpdateRequired
            && !string.IsNullOrWhiteSpace(BackendSession.ServiceControl?.storeUrl);
        string actionLabel = SystemUiCopy.Get(canOpenStore ? "system.action.update" : "system.action.retry");
        if (GUI.Button(
                new Rect(panelRect.x + (panelRect.width - 200f) * 0.5f, panelRect.y + 235f, 200f, 52f),
                actionLabel,
                buttonStyle))
        {
            if (canOpenStore)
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

    internal static string ServiceBlockedTitleKey()
    {
        return BackendSession.State switch
        {
            BackendSessionState.UpdateRequired => "system.service.update.title",
            BackendSessionState.ReadOnly => "system.service.read_only.title",
            BackendSessionState.Maintenance => "system.service.maintenance.title",
            _ => "system.service.unavailable.title"
        };
    }

    internal static string ServiceBlockedTitle() => SystemUiCopy.Get(ServiceBlockedTitleKey());

    internal static string ServiceBlockedMessage()
    {
        string configuredMessage = ConfiguredServiceMessage();
        if (!string.IsNullOrWhiteSpace(configuredMessage))
        {
            return configuredMessage;
        }

        return BackendSession.State switch
        {
            BackendSessionState.UpdateRequired => SystemUiCopy.Get("system.service.update.message"),
            BackendSessionState.ReadOnly => SystemUiCopy.Get("system.service.read_only.message"),
            BackendSessionState.Maintenance => SystemUiCopy.Get("system.service.maintenance.message"),
            _ => SystemUiCopy.Get("system.service.unavailable.message")
        };
    }

    internal static string ConfiguredServiceMessage()
    {
        var message = BackendSession.ServiceControl?.message;
        string code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko";
        return message?.Get(code);
    }

    GUIStyle CreateLabelStyle(int fontSize, FontStyle fontStyle, Color color)
    {
        GUIStyle style = new(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            font = UiTypographyTheme.Current != null
                ? UiTypographyTheme.Current.GetUnityFont(LocalizationSettings.SelectedLocale?.Identifier.Code, messageFont != null ? messageFont : GUI.skin.font,
                    fontStyle == FontStyle.Bold ? UiTextRole.Title : UiTextRole.Body)
                : messageFont != null ? messageFont : GUI.skin.font,
            fontSize = fontSize,
            fontStyle = UiTypographyTheme.Current != null ? FontStyle.Normal : fontStyle,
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
        // Keep the first scene frame the same color as the native and Unity splash screens;
        // the existing hero loading cover then fades in over this background.
        bootCamera.backgroundColor = new Color32(254, 254, 254, 255);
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
