using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Controls the authored startup dialog. Only explicit confirmation resolves the wait.</summary>
[DisallowMultipleComponent]
public sealed class TermsAgreementPopup : MonoBehaviour
{
    [SerializeField] GameObject dialog;
    [SerializeField] Toggle terms;
    [SerializeField] Toggle privacy;
    [SerializeField] Toggle agreeAll;
    [SerializeField] Button viewTerms;
    [SerializeField] Button viewPrivacy;
    [SerializeField] Button cancel;
    [SerializeField] Button confirm;
    [SerializeField] Button reopen;

    bool initialized;
    TaskCompletionSource<bool> approval;

    public void Init()
    {
        if (initialized) return;
        if (!dialog || !terms || !privacy || !agreeAll || !viewTerms || !viewPrivacy || !cancel || !confirm || !reopen)
            throw new InvalidOperationException("Bind all Popup_TermsAgreement controls in BackendStartup.");

        terms.onValueChanged.AddListener(Refresh);
        privacy.onValueChanged.AddListener(Refresh);
        agreeAll.onValueChanged.AddListener(SetAll);
        viewTerms.onClick.AddListener(() => LegalDocumentLinks.OpenTermsOfService());
        viewPrivacy.onClick.AddListener(() => LegalDocumentLinks.OpenPrivacyPolicy());
        confirm.onClick.AddListener(Confirm);
        cancel.onClick.AddListener(Cancel);
        reopen.onClick.AddListener(ShowDialog);
        initialized = true;
    }

    public async Task WaitForAgreementAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Init();
        if (approval != null) throw new InvalidOperationException("Already waiting for terms agreement.");
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        approval = pending;
        using var registration = token.Register(() => pending.TrySetCanceled());
        try
        {
            ShowDialog();
            gameObject.SetActive(true);
            await pending.Task;
        }
        finally
        {
            approval = null;
            if (this != null) gameObject.SetActive(false);
        }
    }

    void ShowDialog()
    {
        SetAll(false);
        reopen.gameObject.SetActive(false);
        dialog.SetActive(true);
    }

    void Cancel()
    {
        dialog.SetActive(false);
        reopen.gameObject.SetActive(true);
    }

    void SetAll(bool value)
    {
        terms.SetIsOnWithoutNotify(value);
        privacy.SetIsOnWithoutNotify(value);
        Refresh(value);
    }

    void Refresh(bool _)
    {
        bool accepted = terms.isOn && privacy.isOn;
        agreeAll.SetIsOnWithoutNotify(accepted);
        confirm.interactable = accepted;
    }

    void Confirm()
    {
        if (!dialog.activeInHierarchy || !terms.isOn || !privacy.isOn) return;
        if (approval?.TrySetResult(true) == true) confirm.interactable = false;
    }

    void OnDestroy() => approval?.TrySetCanceled();
}
