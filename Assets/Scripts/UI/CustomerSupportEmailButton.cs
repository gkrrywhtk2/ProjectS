using System;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
using TMPro;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
#endif

/// <summary>Opens a prefilled customer-support email with the current player UID.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Button))]
public sealed class CustomerSupportEmailButton : MonoBehaviour
{
    const string SupportAddress = "komopirates@gmail.com";
    const string RefundQaButtonName = "Button_Customer_TestRefund";
    Button button;
#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
    TMP_Text refundLabel;
    UiTextStyle refundLabelStyle;
#endif

    void Awake()
    {
        // The authored QA button is active in the scene so its layout remains
        // editable. It must never be visible in normal players or the Editor.
        if (gameObject.name == RefundQaButtonName)
        {
#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
            // This authored button was copied from the support button. Its
            // normal localization event would overwrite the QA label.
            refundLabel = GetComponentInChildren<TMP_Text>(true);
            if (refundLabel != null)
            {
                var localizer = refundLabel.GetComponent<LocalizeStringEvent>();
                if (localizer != null) localizer.enabled = false;
                refundLabelStyle = refundLabel.GetComponent<UiTextStyle>();
                SetRefundLabel();
            }
#else
            gameObject.SetActive(false);
#endif
        }
    }

    void OnEnable()
    {
        button = GetComponent<Button>();
        if (gameObject.name == RefundQaButtonName)
        {
#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
            button.onClick.AddListener(ProjectSRefundQA.OpenFromButton);
            LocalizationSettings.SelectedLocaleChanged += OnRefundLocaleChanged;
            SetRefundLabel();
#else
            gameObject.SetActive(false);
#endif
            return;
        }
        button.onClick.AddListener(OpenSupportEmail);
    }

    void OnDisable()
    {
        if (button != null)
        {
            button.onClick.RemoveListener(OpenSupportEmail);
#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
            button.onClick.RemoveListener(ProjectSRefundQA.OpenFromButton);
            LocalizationSettings.SelectedLocaleChanged -= OnRefundLocaleChanged;
#endif
        }
        button = null;
    }

#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
    // Internal QA copy only; the normal customer-support label remains owned
    // by its localization table and no font or layout values are overridden.
    void OnRefundLocaleChanged(Locale _) => SetRefundLabel();

    void SetRefundLabel()
    {
        if (refundLabel == null) return;
        string code = ProjectSLocalization.SelectedCode ?? "";
        refundLabel.text = code.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? "환불 테스트"
            : code.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? "返金テスト"
            : "Refund test";
        refundLabelStyle?.Apply();
    }
#endif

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
