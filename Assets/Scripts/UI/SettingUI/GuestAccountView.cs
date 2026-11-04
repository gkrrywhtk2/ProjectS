using System;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Account details, Apple linking, and sign-out in the existing settings popup.</summary>
public sealed class GuestAccountView : MonoBehaviour
{
    [SerializeField] TMP_Text details;
    [SerializeField] Button signOutButton;
    [SerializeField] Button closeButton;
    bool submitting;
    AppleLoginButton appleButton;
    ProjectSBackendSettings settings;
    CancellationTokenSource lifetime;

    public void Open()
    {
        if (submitting) return;
        settings ??= ProjectSBackendSettings.LoadFromResources();
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        Refresh();
    }

    void OnEnable() => lifetime = new CancellationTokenSource();
    void OnDisable()
    {
        appleButton?.Dispose();
        appleButton = null;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
    }

    void Refresh(string status = null)
    {
        appleButton?.Dispose();
        appleButton = null;
        bool canLink = AppleLoginSession.IsSupported(settings) && !AppleLoginSession.IsActive && GuestLoginSession.CanSignOut;
        details.text = AccountDetails();
        if (status != null) details.text += "\n\n" + SystemUiCopy.Get(status);
        else if (AppleLoginSession.IsActive) details.text += "\n\n" + SystemUiCopy.Get("system.apple.linked");
        details.alignment = canLink && status == null ? TextAlignmentOptions.Top : TextAlignmentOptions.Center;
        signOutButton.interactable = !submitting && GuestLoginSession.CanSignOut;
        closeButton.interactable = !submitting;
        if (canLink && !submitting)
            appleButton = new AppleLoginButton(details.rectTransform, new Rect(.12f, .03f, .76f, .27f), LinkApple);
    }

    async void LinkApple()
    {
        if (submitting || !AppleLoginSession.IsSupported(settings) || AppleLoginSession.IsActive
            || !GuestLoginSession.CanSignOut) return;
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
            await GuestLoginSession.RecoverCommittedAppleLinkAsync(settings);
        }
        catch (AppleLoginException error) when (error.Code == "APPLE_KEYCHAIN_FAILED")
        {
            await GuestLoginSession.RecoverCommittedAppleLinkAsync(settings);
        }
        catch (Exception error) { status = AppleLoginException.MessageKey(error); }
        finally
        {
            submitting = false;
            if (this != null && isActiveAndEnabled) Refresh(status);
        }
    }

    public void Close()
    {
        if (!submitting) gameObject.SetActive(false);
    }

    public async void SignOut()
    {
        if (submitting || !GuestLoginSession.CanSignOut) return;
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

    static string AccountDetails() => "UID\n" + (BackendSession.HandshakeResult?.Bootstrap?.state?.playerId ?? "—");
}
