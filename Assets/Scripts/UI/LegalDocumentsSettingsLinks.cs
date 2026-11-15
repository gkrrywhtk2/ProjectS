using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Opens the public Korean legal pages from the settings screen.</summary>
public sealed class LegalDocumentsSettingsLinks : MonoBehaviour
{
    [SerializeField] Button privacyPolicyButton;
    [SerializeField] Button termsOfServiceButton;
    [SerializeField] string privacyPolicyUrl;
    [SerializeField] string termsOfServiceUrl;

    void OnEnable()
    {
        if (privacyPolicyButton != null)
            privacyPolicyButton.onClick.AddListener(OpenPrivacyPolicy);
        if (termsOfServiceButton != null)
            termsOfServiceButton.onClick.AddListener(OpenTermsOfService);
    }

    void OnDisable()
    {
        if (privacyPolicyButton != null)
            privacyPolicyButton.onClick.RemoveListener(OpenPrivacyPolicy);
        if (termsOfServiceButton != null)
            termsOfServiceButton.onClick.RemoveListener(OpenTermsOfService);
    }

    void OpenPrivacyPolicy() => OpenHttpsPage(privacyPolicyUrl);
    void OpenTermsOfService() => OpenHttpsPage(termsOfServiceUrl);

    static void OpenHttpsPage(string url)
    {
        if (Uri.TryCreate(url?.Trim(), UriKind.Absolute, out Uri address)
            && address.Scheme == Uri.UriSchemeHttps)
        {
            Application.OpenURL(address.AbsoluteUri);
        }
        else
        {
            Debug.LogWarning("A valid HTTPS legal-document URL is not configured.");
        }
    }
}
