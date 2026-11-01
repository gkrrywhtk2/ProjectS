using System;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;

/// <summary>
/// Process-wide fail-closed overlay for a service-control rejection received
/// after Main has already loaded. It pauses scaled gameplay and sends retry
/// attempts back through the normal BackendStartup handshake.
/// </summary>
public sealed class BackendServiceControlOverlay : MonoBehaviour
{
    float timeScaleBeforeBlock = 1f;
    bool ownsPause;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        GameObject overlayObject = new(nameof(BackendServiceControlOverlay));
        DontDestroyOnLoad(overlayObject);
        overlayObject.AddComponent<BackendServiceControlOverlay>();
    }

    void OnEnable()
    {
        BackendSession.StateChanged += HandleStateChanged;
        HandleStateChanged(BackendSession.State);
    }

    void OnDisable()
    {
        BackendSession.StateChanged -= HandleStateChanged;
        ReleasePause();
    }

    void HandleStateChanged(BackendSessionState state)
    {
        if (!IsBlocked(state))
        {
            ReleasePause();
            return;
        }

        if (!ownsPause)
        {
            timeScaleBeforeBlock = Time.timeScale;
            ownsPause = true;
        }
        Time.timeScale = 0f;
    }

    void ReleasePause()
    {
        if (!ownsPause)
        {
            return;
        }
        Time.timeScale = timeScaleBeforeBlock;
        ownsPause = false;
    }

    void OnGUI()
    {
        if (BackendStartupLoadingView.Current != null && BackendStartupLoadingView.Current.IsVisible)
            return;
        if (!IsBlocked(BackendSession.State)
            || string.Equals(
                SceneManager.GetActiveScene().name,
                BackendStartupGate.StartupSceneName,
                StringComparison.Ordinal))
        {
            return;
        }

        GUI.depth = -10_000;
        Color previousColor = GUI.color;
        GUI.color = new Color(0.02f, 0.03f, 0.05f, 0.96f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previousColor;

        float width = Mathf.Min(620f, Screen.width - 48f);
        Rect panel = new((Screen.width - width) * 0.5f, (Screen.height - 320f) * 0.5f, width, 320f);
        GUI.Box(panel, GUIContent.none);

        GUIStyle titleStyle = new(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 32,
            fontStyle = FontStyle.Bold,
            wordWrap = true
        };
        titleStyle.normal.textColor = Color.white;
        GUIStyle bodyStyle = new(titleStyle) { fontSize = 20, fontStyle = FontStyle.Normal };
        string code = LocalizationSettings.SelectedLocale?.Identifier.Code;
        if (UiTypographyTheme.Current != null)
        {
            titleStyle.font = UiTypographyTheme.Current.GetUnityFont(code, GUI.skin.font, UiTextRole.Title);
            bodyStyle.font = UiTypographyTheme.Current.GetUnityFont(code, GUI.skin.font);
            titleStyle.fontStyle = FontStyle.Normal;
        }

        GUI.Label(new Rect(panel.x + 24f, panel.y + 35f, panel.width - 48f, 55f), Title(), titleStyle);
        GUI.Label(new Rect(panel.x + 24f, panel.y + 105f, panel.width - 48f, 80f), Message(), bodyStyle);

        string storeUrl = BackendSession.ServiceControl?.storeUrl;
        bool canOpenStore = BackendSession.State == BackendSessionState.UpdateRequired
            && !string.IsNullOrWhiteSpace(storeUrl);
        string buttonLabel = SystemUiCopy.Get(canOpenStore ? "system.action.update" : "system.action.reconnect");
        var buttonStyle = new GUIStyle(GUI.skin.button);
        if (UiTypographyTheme.Current != null)
        { buttonStyle.font = UiTypographyTheme.Current.GetUnityFont(code, GUI.skin.font, UiTextRole.Action); buttonStyle.fontStyle = FontStyle.Normal; }
        if (GUI.Button(
            new Rect(panel.x + (panel.width - 220f) * 0.5f, panel.y + 220f, 220f, 54f),
            buttonLabel, buttonStyle))
        {
            if (canOpenStore)
            {
                Application.OpenURL(storeUrl);
            }
            else
            {
                ReleasePause();
                SceneManager.LoadScene(BackendStartupGate.StartupSceneName, LoadSceneMode.Single);
            }
        }
    }

    static bool IsBlocked(BackendSessionState state)
    {
        return state == BackendSessionState.UpdateRequired
            || state == BackendSessionState.Maintenance
            || state == BackendSessionState.ReadOnly
            || state == BackendSessionState.ServiceUnavailable;
    }

    static string Title()
    {
        return BackendStartupGate.ServiceBlockedTitle();
    }

    static string Message()
    {
        string configuredMessage = BackendStartupGate.ConfiguredServiceMessage();
        if (!string.IsNullOrWhiteSpace(configuredMessage))
        {
            return configuredMessage;
        }
        return SystemUiCopy.Get("system.service.paused");
    }
}
