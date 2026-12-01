using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>Displays service-control rejections using the game's confirmation artwork.</summary>
public sealed class BackendServiceControlOverlay : MonoBehaviour
{
    static BackendServiceControlOverlay instance;
    bool requestNotice;
    string requestBodyKey;
    float timeScaleBeforeBlock = 1f;
    bool ownsPause;
    GameObject popup;
    TMP_Text title, body, actionLabel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        GameObject overlayObject = new(nameof(BackendServiceControlOverlay));
        DontDestroyOnLoad(overlayObject);
        overlayObject.AddComponent<BackendServiceControlOverlay>();
    }

    void OnEnable()
    {
        instance = this;
        BackendSession.StateChanged += HandleStateChanged;
        LocalizationSettings.SelectedLocaleChanged += LocaleChanged;
        HandleStateChanged(BackendSession.State);
    }

    void OnDisable()
    {
        BackendSession.StateChanged -= HandleStateChanged;
        LocalizationSettings.SelectedLocaleChanged -= LocaleChanged;
        ReleasePause();
        if (instance == this) instance = null;
    }

    public static void ShowRequestFailure(System.Exception error, bool write)
    {
        if (instance == null || BackendSession.State != BackendSessionState.Ready
            || (BackendStartupLoadingView.Current != null && BackendStartupLoadingView.Current.IsVisible)) return;
        // Maintenance switched on while playing: show the maintenance notice (whose action quits the app).
        if (TryGetMaintenanceRejection(error, out RemoteServiceControl control))
        {
            BackendSession.MarkServiceBlocked(control ?? new RemoteServiceControl
            {
                access = RemoteServiceControl.AccessMaintenance,
                mode = "HARD_MAINTENANCE",
            });
            return;
        }
        string key = ServerNoticePolicy.BodyKey(error, write);
        if (key == null) return;
        // An uncertain write outcome takes priority over a read-only failure.
        if (instance.requestNotice && (key != "system.notice.pending"
            || instance.requestBodyKey == "system.notice.pending")) return;
        instance.EnsurePopup();
        instance.requestBodyKey = key;
        instance.requestNotice = true;
        instance.RefreshText();
        instance.popup.SetActive(true);
    }

    void HandleStateChanged(BackendSessionState state)
    {
        if (!BackendStartupGate.IsServiceBlockedState(state))
        {
            if (state != BackendSessionState.Ready) requestNotice = false;
            if (popup != null && !requestNotice) popup.SetActive(false);
            ReleasePause();
            return;
        }
        requestNotice = false;
        if (!ownsPause) { timeScaleBeforeBlock = Time.timeScale; ownsPause = true; }
        Time.timeScale = 0f;
        EnsurePopup();
        RefreshText();
        popup.SetActive(true);
    }

    void EnsurePopup()
    {
        if (popup != null) return;
        var canvasObject = new GameObject("ServiceNoticeCanvas", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1170f, 2532f);
        scaler.matchWidthOrHeight = 0.5f;
        popup = ServerNoticePopup.Create(canvasObject.transform, "ServiceNotice", OnAction,
            out title, out body, out actionLabel);
    }

    void LocaleChanged(Locale _) { if (popup != null && popup.activeSelf) RefreshText(); }

    void RefreshText()
    {
        if (requestNotice)
        {
            SystemUiLocalizedLabel.Bind(title, "system.notice.title");
            SystemUiLocalizedLabel.Bind(body, requestBodyKey);
            SystemUiLocalizedLabel.Bind(actionLabel, "system.notice.ok");
            return;
        }
        SystemUiLocalizedLabel.Bind(title, BackendStartupGate.ServiceBlockedTitleKey());
        SystemUiLocalizedLabel.SetRaw(body, BackendStartupGate.ServiceBlockedMessage());
        SystemUiLocalizedLabel.Bind(actionLabel, CanOpenStore() ? "system.action.update"
            : BackendSession.State == BackendSessionState.Maintenance ? "system.notice.ok" : "system.action.reconnect");
    }

    static bool TryGetMaintenanceRejection(System.Exception error, out RemoteServiceControl control)
    {
        control = null;
        while (error != null)
        {
            if (error is RemotePlayerApiException api
                && string.Equals(api.ErrorCode, "SERVICE_MAINTENANCE", System.StringComparison.Ordinal))
            {
                control = api.ServiceControl;
                return true;
            }

            error = error.InnerException;
        }

        return false;
    }

    static void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    static bool CanOpenStore() => BackendSession.State == BackendSessionState.UpdateRequired
        && !string.IsNullOrWhiteSpace(BackendSession.ServiceControl?.storeUrl);

    void OnAction()
    {
        if (requestNotice) { requestNotice = false; popup.SetActive(false); return; }
        if (CanOpenStore()) { Application.OpenURL(BackendSession.ServiceControl.storeUrl); return; }
        // Maintenance: acknowledge and close the app; the player returns after maintenance ends.
        if (BackendSession.State == BackendSessionState.Maintenance) { QuitApplication(); return; }
        ReleasePause();
        SceneManager.LoadScene(BackendStartupGate.StartupSceneName, LoadSceneMode.Single);
    }

    void ReleasePause()
    {
        if (!ownsPause) return;
        Time.timeScale = timeScaleBeforeBlock;
        ownsPause = false;
    }
}
