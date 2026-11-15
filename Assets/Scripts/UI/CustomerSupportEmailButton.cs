using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Opens a prefilled customer-support email with the current player UID.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Button))]
public sealed class CustomerSupportEmailButton : MonoBehaviour
{
    const string SupportAddress = "komopirates@gmail.com";
    Button button;

    void OnEnable()
    {
        button = GetComponent<Button>();
        button.onClick.AddListener(OpenSupportEmail);
    }

    void OnDisable()
    {
        if (button != null) button.onClick.RemoveListener(OpenSupportEmail);
        button = null;
    }

    public void OpenSupportEmail()
    {
        string locale = ProjectSLocalization.SelectedCode;
        string subject = CustomerSupportEmailCopy.Get("support.email.subject", locale);
        string uidLabel = CustomerSupportEmailCopy.Get("support.email.uid_label", locale);
        string issueLabel = CustomerSupportEmailCopy.Get("support.email.issue_label", locale);
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(uidLabel)
            || string.IsNullOrWhiteSpace(issueLabel))
        {
            Debug.LogError("Support email copy is incomplete for the selected language.", this);
            return;
        }

        string uid = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId?.Trim();
        if (string.IsNullOrEmpty(uid))
            uid = CustomerSupportEmailCopy.Get("support.email.uid_unavailable", locale) ?? string.Empty;
        uid = uid.Replace("\r", string.Empty).Replace("\n", string.Empty);

        string body = uidLabel + ": " + uid + "\n\n" + issueLabel + ":\n";
        string mailto = "mailto:" + SupportAddress
            + "?subject=" + Uri.EscapeDataString(subject)
            + "&body=" + Uri.EscapeDataString(body);
        Application.OpenURL(mailto);
    }
}
