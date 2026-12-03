using System;
using System.Globalization;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Controls the pre-authored withdrawal modal in Main.</summary>
public sealed class AccountWithdrawalView : MonoBehaviour
{
    const string Copy = "system.withdrawal.";
    const float ChallengeExtraHeight = 112f;
    [SerializeField] RectTransform panel;
    [SerializeField] TMP_Text title, body, codeLabel, placeholder, confirmLabel, cancelLabel;
    [SerializeField] TMP_InputField input;
    [SerializeField] Button confirm, cancel;
    CancellationTokenSource lifetime;
    ProjectSBackendSettings settings;
    GuestAccountView owner;
    AccountWithdrawalReply challenge;
    SettingUI overlayHost;
    RectTransform overlayRect;
    long due;
    bool busy, failed, serverUnavailable;
    Vector2 panelHome;
    float panelHeight;

    public void Open(GuestAccountView account, bool serverSupportsWithdrawal)
    {
        if (gameObject.activeSelf) return;
        settings = ProjectSBackendSettings.LoadFromResources();
        owner = account;
        challenge = null;
        due = 0;
        failed = false;
        serverUnavailable = !serverSupportsWithdrawal;
        gameObject.SetActive(true);
        input.SetTextWithoutNotify(string.Empty);
        if (serverUnavailable) Render();
        else _ = FetchChallengeAsync();
    }

    public void ShowAbove(SettingUI host)
    {
        if (host == null) return;
        RectTransform rect = transform as RectTransform;
        if (rect != null && host.ShowPopupAbove(rect))
        {
            overlayHost = host;
            overlayRect = rect;
        }
    }

    void OnEnable()
    {
        lifetime = new CancellationTokenSource();
        panelHome = panel.anchoredPosition;
        panelHeight = panel.rect.height;
        input.contentType = TMP_InputField.ContentType.Custom;
        input.characterValidation = TMP_InputField.CharacterValidation.Digit;
        input.characterLimit = 4;
        input.keyboardType = TouchScreenKeyboardType.NumberPad;
        input.onValueChanged.AddListener(InputChanged);
        confirm.onClick.AddListener(Confirm);
        cancel.onClick.AddListener(Close);
        LocalizationSettings.SelectedLocaleChanged += LocaleChanged;
    }

    void OnDisable()
    {
        if (overlayHost != null && overlayRect != null)
            overlayHost.DeferRestorePopup(overlayRect);
        overlayHost = null;
        overlayRect = null;
        LocalizationSettings.SelectedLocaleChanged -= LocaleChanged;
        input.onValueChanged.RemoveListener(InputChanged);
        confirm.onClick.RemoveListener(Confirm);
        cancel.onClick.RemoveListener(Close);
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, panelHeight);
        panel.anchoredPosition = panelHome;
    }

    void LateUpdate()
    {
        // A native numeric keyboard overlays the canvas on phones.
        if (!input.isFocused && panel.anchoredPosition == panelHome) return;
        var root = (RectTransform)transform;
        float offset = 0;
        if (input.isFocused && TouchScreenKeyboard.visible && Screen.height > 0)
        {
            float ratio = root.rect.height / Screen.height;
            float bottom = (root.rect.height - panel.rect.height) / 2 + panelHome.y;
            float top = (root.rect.height - panel.rect.height) / 2 - panelHome.y;
            offset = Mathf.Clamp(TouchScreenKeyboard.area.height * ratio - bottom + 24, 0, Mathf.Max(0, top - 24));
        }
        panel.anchoredPosition = panelHome + Vector2.up * offset;
    }

    void LocaleChanged(Locale _) => Render();
    void InputChanged(string _) => RefreshConfirm();
    bool CodeMatches => challenge != null && string.Equals(input.text, challenge.confirmationCode, StringComparison.Ordinal);

    void RefreshConfirm() => confirm.interactable = !serverUnavailable && !busy && (due > 0 || failed || CodeMatches);

    void Render()
    {
        SystemUiLocalizedLabel.Bind(title, "system.account.withdraw");
        SystemUiLocalizedLabel.Bind(cancelLabel, "system.account.close");
        SystemUiLocalizedLabel.Bind(confirmLabel, Copy + (due > 0 ? "return" : failed ? "retry" : "confirm"));
        SystemUiLocalizedLabel.Bind(placeholder, Copy + "input");
        if (due > 0)
        {
            string locale = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko";
            var date = DateTimeOffset.FromUnixTimeSeconds(due).ToLocalTime();
            var culture = ProjectSLocalization.CultureFor(locale);
            SystemUiLocalizedLabel.SetRaw(body, string.Format(culture, SystemUiCopy.Get(Copy + "receipt"), date.ToString("g", culture)));
        }
        else SystemUiLocalizedLabel.Bind(body, Copy + (serverUnavailable ? "unavailable" : "body"));

        if (failed) SystemUiLocalizedLabel.Bind(codeLabel, Copy + "failed");
        else if (challenge == null) SystemUiLocalizedLabel.Bind(codeLabel, Copy + "loading");
        else SystemUiLocalizedLabel.SetRaw(codeLabel, challenge.confirmationCode);

        bool showChallenge = !serverUnavailable && due == 0;
        // The action row is bottom-aligned, so the taller panel moves it clear of the input.
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
            panelHeight + (showChallenge ? ChallengeExtraHeight : 0f));
        codeLabel.gameObject.SetActive(showChallenge);
        input.gameObject.SetActive(showChallenge);
        input.interactable = showChallenge && !busy && challenge != null;
        confirm.gameObject.SetActive(!serverUnavailable);
        cancel.gameObject.SetActive(due == 0);
        cancel.interactable = !busy;
        RefreshConfirm();
    }

    async System.Threading.Tasks.Task FetchChallengeAsync()
    {
        var token = lifetime.Token;
        busy = true;
        failed = false;
        Render();
        try
        {
            using var store = new RemotePlayerDataStore(settings);
            challenge = await store.SendWithdrawalAsync(new AccountWithdrawalRequest { action = "challenge" }, token);
            if (challenge?.confirmationCode?.Length != 4 || string.IsNullOrEmpty(challenge.requestId))
                throw new InvalidOperationException("The confirmation is missing.");
            input.SetTextWithoutNotify(string.Empty);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "WITHDRAWAL_UNAVAILABLE")
        {
            challenge = null;
            serverUnavailable = true;
        }
        catch (Exception) { challenge = null; failed = true; }
        finally { if (!token.IsCancellationRequested) { busy = false; Render(); } }
    }

    async void Confirm()
    {
        if (busy || serverUnavailable) return;
        if (due > 0)
        {
            busy = true;
            Render();
            try { await GuestLoginSession.ExitAfterWithdrawalAsync(settings); }
            catch (Exception error)
            {
                Debug.LogWarning("[AccountWithdrawal] Title transition failed: " + error.GetType().Name, this);
                if (this != null && isActiveAndEnabled) { busy = false; Render(); }
            }
            return;
        }
        if (failed && (challenge == null || !CodeMatches)) { _ = FetchChallengeAsync(); return; }
        if (!CodeMatches) return;
        var token = lifetime.Token;
        var request = new AccountWithdrawalRequest
        {
            action = "submit", requestId = challenge.requestId, confirmationCode = input.text,
        };
        bool retry = failed;
        input.DeactivateInputField();
        busy = true;
        failed = false;
        Render();
        try
        {
            var reply = await GuestLoginSession.RequestWithdrawalAsync(settings, request, retry, token);
            due = reply.deletionDueAt;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "WITHDRAWAL_CONFIRMATION_INVALID")
        { challenge = null; failed = true; }
        catch (Exception) { failed = true; } // Keep the request ID so a lost receipt can be retried.
        finally { if (!token.IsCancellationRequested) { busy = false; Render(); } }
    }

    void Close()
    {
        if (busy || due > 0) return;
        RestoreOverlayPlacement();
        gameObject.SetActive(false);
        owner?.EndWithdrawal();
        owner = null;
    }

    void RestoreOverlayPlacement()
    {
        if (overlayHost != null && overlayRect != null)
            overlayHost.RestorePopup(overlayRect);
        overlayHost = null;
        overlayRect = null;
    }
}
