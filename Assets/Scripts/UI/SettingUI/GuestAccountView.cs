using System;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Account details, provider linking, and sign-out in the existing settings popup.</summary>
public sealed class GuestAccountView : MonoBehaviour
{
    [SerializeField] TMP_Text uidText;
    [SerializeField] Button copyButton;
    [SerializeField] Button appleButton;
    [SerializeField] Button googleButton;
    [SerializeField] TMP_Text linkedLabel;
    [SerializeField] Image linkedIcon;
    [SerializeField] Sprite appleIcon;
    [SerializeField] Sprite googleIcon;
    [SerializeField] TMP_Text feedback;
    [SerializeField] Button signOutButton;
    [SerializeField] Button closeButton;
    [SerializeField] Button withdrawalButton;
    [SerializeField] AccountWithdrawalView withdrawal;
    bool submitting, withdrawalOpen;
    ProjectSBackendSettings settings;
    CancellationTokenSource lifetime;
    SettingUI overlayHost;
    RectTransform overlayRect;

    static RemotePlayerBootstrapResponse Account => BackendSession.HandshakeResult?.Bootstrap;
    static bool HasApple => Account?.capabilities?.appleLinked == true || AppleLoginSession.IsActive;
    static bool HasGoogle => Account?.capabilities?.googleLinked == true || GoogleLoginSession.IsActive;
    bool CanLink => isActiveAndEnabled && !submitting && !withdrawalOpen
        && !HasApple && !HasGoogle && GuestLoginSession.CanSignOut;

    public void Open()
    {
        if (submitting) return;
        settings ??= ProjectSBackendSettings.LoadFromResources();
        overlayHost = null;
        overlayRect = transform as RectTransform;
        GameManager manager = FindFirstObjectByType<GameManager>(FindObjectsInactive.Include);
        if (manager?.settingUI != null && manager.settingUI.ShowPopupAbove(overlayRect))
            overlayHost = manager.settingUI;
        else
            overlayRect = null;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        Refresh();
    }

    void OnEnable()
    {
        lifetime = new CancellationTokenSource();
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (GooglePlayTestPurchaseService.Existing != null)
            GooglePlayTestPurchaseService.Existing.Changed += OnPurchaseAvailabilityChanged;
#endif
    }
    void OnDisable()
    {
        if (overlayHost != null && overlayRect != null)
            overlayHost.DeferRestorePopup(overlayRect);
        overlayHost = null;
        overlayRect = null;
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (GooglePlayTestPurchaseService.Existing != null)
            GooglePlayTestPurchaseService.Existing.Changed -= OnPurchaseAvailabilityChanged;
#endif
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
    }

#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
    void OnPurchaseAvailabilityChanged() { if (isActiveAndEnabled) Refresh(); }
#endif

    void Refresh(string status = null)
    {
        string uid = Account?.state?.playerId;
        uidText.text = string.IsNullOrEmpty(uid) ? "—" : uid;
        copyButton.interactable = !string.IsNullOrEmpty(uid);
        bool appleLinked = HasApple;
        bool googleLinked = HasGoogle;
        bool linked = appleLinked || googleLinked;
        linkedIcon.transform.parent.gameObject.SetActive(linked);
        if (linked)
        {
            // Legacy dual links remain usable. Display the provider of this session.
            bool showGoogle = googleLinked && (!appleLinked || GoogleLoginSession.IsActive);
            linkedIcon.sprite = showGoogle ? googleIcon : appleIcon;
            linkedIcon.color = showGoogle ? Color.white : Color.black;
            linkedLabel.text = showGoogle ? "Signed in with Google" : "Signed in with Apple";
        }
        bool canLinkApple = CanLink && AppleLoginSession.IsSupported(settings);
        bool canLinkGoogle = CanLink && GoogleLoginSession.IsSupported(settings)
            && Account?.capabilities?.googleLink == true;
        appleButton.gameObject.SetActive(canLinkApple);
        googleButton.gameObject.SetActive(canLinkGoogle);
        if (withdrawalButton != null) withdrawalButton.interactable = !submitting && !withdrawalOpen
            && withdrawal != null && GuestLoginSession.CanSignOut;
        signOutButton.interactable = !submitting && !withdrawalOpen && GuestLoginSession.CanSignOut;
        closeButton.interactable = !submitting;
        SetFeedback(status);
    }

    public void CopyUid()
    {
        string uid = Account?.state?.playerId;
        if (string.IsNullOrEmpty(uid)) return;
        GUIUtility.systemCopyBuffer = uid;
        SetFeedback("system.account.uid_copied");
    }

    void SetFeedback(string key)
    {
        if (key == null) SystemUiLocalizedLabel.SetRaw(feedback, "");
        else SystemUiLocalizedLabel.Bind(feedback, key);
    }

    public async void LinkGoogle()
    {
        if (!CanLink || !GoogleLoginSession.IsSupported(settings) || Account?.capabilities?.googleLink != true) return;
        submitting = true;
        Refresh();
        string status = null;
        try
        {
            using var account = new RemotePlayerDataStore(settings);
            await GoogleLoginSession.AuthenticateAsync(settings, account, lifetime.Token);
        }
        catch (OperationCanceledException) { }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "GOOGLE_SIGN_IN_REQUIRED")
        {
            await GuestLoginSession.RecoverCommittedProviderLinkAsync(settings);
        }
        catch (GoogleLoginException error) when (error.Code == "GOOGLE_KEYCHAIN_FAILED")
        {
            await GuestLoginSession.RecoverCommittedProviderLinkAsync(settings);
        }
        catch (Exception error) { status = GoogleLoginException.MessageKey(error); }
        finally
        {
            submitting = false;
            if (this != null && isActiveAndEnabled) Refresh(status);
        }
    }

    public async void LinkApple()
    {
        if (!CanLink || !AppleLoginSession.IsSupported(settings)) return;
        submitting = true;
        Refresh();
        string status = null;
        try
        {
            using var guest = new RemotePlayerDataStore(settings);
            await AppleLoginSession.AuthenticateAsync(settings, guest, lifetime.Token);
        }
        catch (OperationCanceledException) { }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "APPLE_SIGN_IN_REQUIRED")
        {
            await GuestLoginSession.RecoverCommittedProviderLinkAsync(settings);
        }
        catch (AppleLoginException error) when (error.Code == "APPLE_KEYCHAIN_FAILED")
        {
            await GuestLoginSession.RecoverCommittedProviderLinkAsync(settings);
        }
        catch (Exception error) { status = AppleLoginException.MessageKey(error); }
        finally
        {
            submitting = false;
            if (this != null && isActiveAndEnabled) Refresh(status);
        }
    }

    public void OpenWithdrawal()
    {
        if (withdrawalButton == null || !withdrawalButton.interactable || withdrawalOpen) return;
        withdrawalOpen = true;
        Refresh();
        withdrawal.ShowAbove(overlayHost);
        withdrawal.Open(this, Account?.capabilities?.accountWithdrawal == true);
    }

    internal void EndWithdrawal()
    {
        withdrawalOpen = false;
        if (isActiveAndEnabled) Refresh();
    }

    public void Close()
    {
        if (submitting || withdrawalOpen) return;
        RestoreOverlayPlacement();
        gameObject.SetActive(false);
    }

    void RestoreOverlayPlacement()
    {
        if (overlayHost != null && overlayRect != null)
            overlayHost.RestorePopup(overlayRect);
        overlayHost = null;
        overlayRect = null;
    }

    public async void SignOut()
    {
        if (submitting || withdrawalOpen || !GuestLoginSession.CanSignOut) return;
        submitting = true;
        Refresh();
        string status = null;
        try { await GuestLoginSession.SignOutAsync(); }
        catch (Exception error)
        {
            Debug.LogWarning("[GuestAccount] Sign-out could not finish: " + error.Message, this);
            status = "system.account.logout_failed";
        }
        finally
        {
            submitting = false;
            if (this != null && isActiveAndEnabled) Refresh(status);
        }
    }

}
