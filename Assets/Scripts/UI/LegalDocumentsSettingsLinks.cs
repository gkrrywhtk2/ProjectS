using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Opens the public legal pages in the currently selected game language.</summary>
public sealed class LegalDocumentsSettingsLinks : MonoBehaviour
{
    [SerializeField] string privacyPolicyUrl;
    [SerializeField] string termsOfServiceUrl;
    static AdPrivacyOptionsEntryPoint privacyOptionsEntryPoint;

    void Awake()
    {
        if (privacyOptionsEntryPoint != null)
        {
            privacyOptionsEntryPoint.gameObject.SetActive(false);
            return;
        }
        Button source = null;
        foreach (Button candidate in GetComponentsInChildren<Button>(true))
            if (candidate != null && candidate.gameObject.name == "Button_Privacy")
            { source = candidate; break; }
        if (source == null) return;

        GameObject copy = Instantiate(source.gameObject, source.transform.parent, false);
        copy.SetActive(false);
        copy.name = "Button_PrivacyOptions";
        RectTransform rect = copy.GetComponent<RectTransform>();
        if (rect != null)
        {
            // Keep this in the gap between the settings rows and the footer buttons.
            // The source privacy button sits in the footer; copying its coordinates would
            // overlap the existing account/delete button at (215, 135).
            rect.anchoredPosition = new Vector2(0f, 410f);
            rect.localScale = new Vector3(0.85f, 0.68f, 1f);
        }

        Button oldButton = copy.GetComponent<Button>();
        Graphic hitGraphic = oldButton != null ? oldButton.targetGraphic : null;
        if (hitGraphic == null || (hitGraphic.transform != copy.transform && !hitGraphic.transform.IsChildOf(copy.transform)))
            hitGraphic = copy.GetComponent<Graphic>() ?? copy.GetComponentInChildren<Image>(true);
        if (hitGraphic == null)
        {
            Debug.LogWarning("Could not create the Ad privacy options button because its graphic is missing.", this);
            Destroy(copy);
            return;
        }

        hitGraphic.raycastTarget = true;
        if (oldButton != null) oldButton.enabled = false;
        UiSoundEmitter soundEmitter = copy.GetComponent<UiSoundEmitter>();
        if (soundEmitter != null) soundEmitter.enabled = false;

        TMP_Text label = copy.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            SystemUiLocalizedLabel.Bind(label, "system.privacy.options");
            UiTextStyle.SetRole(label, UiTextRole.Action).Apply(ProjectSLocalization.SelectedCode);
        }
        privacyOptionsEntryPoint = copy.AddComponent<AdPrivacyOptionsEntryPoint>();
    }

    // Assign these in each button's OnClick list (Inspector). No listeners are added in code,
    // so the buttons never fire twice.
    public void OpenPrivacyPolicy() => LegalDocumentLinks.OpenPrivacyPolicy(privacyPolicyUrl);
    public void OpenTermsOfService() => LegalDocumentLinks.OpenTermsOfService(termsOfServiceUrl);
}

// Shared with the startup dialog, which has no dependency on the settings or ad options UI.
public static class LegalDocumentLinks
{
    const string Site = "https://d2wx9yigc6yy84.cloudfront.net/";
    public static void OpenPrivacyPolicy(string url = Site + "privacy/") => OpenLocalizedHttpsPage(url, "privacy");
    public static void OpenTermsOfService(string url = Site + "terms/") => OpenLocalizedHttpsPage(url, "terms");

    static void OpenLocalizedHttpsPage(string url, string documentKind)
    {
        string page = LocalizedUrl(url, documentKind, ProjectSLocalization.SelectedCode);
        if (page != null) Application.OpenURL(page);
    }

    public static string LocalizedUrl(string url, string documentKind, string language)
    {
        if (Uri.TryCreate(url?.Trim(), UriKind.Absolute, out Uri address)
            && address.Scheme == Uri.UriSchemeHttps)
        {
            ProjectSLanguageCatalog catalog = ProjectSLanguageCatalog.Load();
            string locale = catalog?.GetReleasedCode(language)
                ?? catalog?.GetReleasedCode(catalog.DefaultLanguageCode)
                ?? "en";

            var pathSegments = new List<string>();
            foreach (string segment in address.AbsolutePath.Split('/'))
                if (!string.IsNullOrEmpty(segment)) pathSegments.Add(segment);

            if (pathSegments.Count == 0 || !string.Equals(pathSegments[pathSegments.Count - 1], documentKind,
                StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogWarning($"The configured legal-document URL must end in '/{documentKind}/'.", null);
                return null;
            }

            // Replace an existing locale segment, or insert one before the document
            // route when the configured URL points at the Korean default route.
            pathSegments.RemoveAt(pathSegments.Count - 1);
            if (pathSegments.Count > 0 && catalog?.GetReleasedCode(pathSegments[pathSegments.Count - 1]) != null)
                pathSegments.RemoveAt(pathSegments.Count - 1);
            pathSegments.Add(locale);
            pathSegments.Add(documentKind);

            var localizedAddress = new UriBuilder(address)
            {
                Path = "/" + string.Join("/", pathSegments) + "/"
            };
            return localizedAddress.Uri.AbsoluteUri;
        }
        else
        {
            Debug.LogWarning("A valid HTTPS legal-document URL is not configured.");
            return null;
        }
    }
}

[DisallowMultipleComponent]
sealed class AdPrivacyOptionsEntryPoint : MonoBehaviour, IPointerClickHandler
{
    Graphic hitGraphic;
    CanvasGroup canvasGroup;

    void Awake()
    {
        hitGraphic = GetComponent<Graphic>() ?? GetComponentInChildren<Image>(true);
        canvasGroup = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left
            && RewardedAdConsentCoordinator.IsPrivacyOptionsRequired)
            RewardedAdConsentCoordinator.ShowPrivacyOptionsForm();
    }

    void OnEnable()
    {
        RewardedAdConsentCoordinator.PrivacyOptionsRequirementChanged += Refresh;
        Refresh();
    }

    void OnDisable() => RewardedAdConsentCoordinator.PrivacyOptionsRequirementChanged -= Refresh;

    void Refresh()
    {
        bool required = RewardedAdConsentCoordinator.IsPrivacyOptionsRequired;
        if (hitGraphic != null) hitGraphic.raycastTarget = required;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = required ? 1f : 0f;
            canvasGroup.interactable = required;
            canvasGroup.blocksRaycasts = required;
        }
    }
}
