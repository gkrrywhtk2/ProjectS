using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Opens the public Korean legal pages from the settings screen.</summary>
public sealed class LegalDocumentsSettingsLinks : MonoBehaviour
{
    [SerializeField] string privacyPolicyUrl;
    [SerializeField] string termsOfServiceUrl;
    static AdPrivacyOptionsEntryPoint privacyOptionsEntryPoint;

    void Awake()
    {
        if (privacyOptionsEntryPoint != null) return;
        Button source = null;
        foreach (Button candidate in GetComponentsInChildren<Button>(true))
            if (candidate != null && candidate.gameObject.name == "Button_Privacy")
            { source = candidate; break; }
        if (source == null) return;

        GameObject copy = Instantiate(source.gameObject, source.transform.parent, false);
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
        Graphic targetGraphic = oldButton != null ? oldButton.targetGraphic : copy.GetComponent<Graphic>();
        if (oldButton != null) oldButton.enabled = false;
        Button optionsButton = copy.AddComponent<Button>();
        optionsButton.targetGraphic = targetGraphic;
        if (oldButton != null)
        {
            optionsButton.transition = oldButton.transition;
            optionsButton.colors = oldButton.colors;
            optionsButton.spriteState = oldButton.spriteState;
            optionsButton.animationTriggers = oldButton.animationTriggers;
            optionsButton.navigation = oldButton.navigation;
            Destroy(oldButton);
        }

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
    public void OpenPrivacyPolicy() => OpenHttpsPage(privacyPolicyUrl);
    public void OpenTermsOfService() => OpenHttpsPage(termsOfServiceUrl);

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

[DisallowMultipleComponent]
sealed class AdPrivacyOptionsEntryPoint : MonoBehaviour
{
    Button button;
    CanvasGroup canvasGroup;

    void Awake()
    {
        Button[] buttons = GetComponents<Button>();
        button = buttons.Length == 0 ? null : buttons[buttons.Length - 1];
        canvasGroup = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
        button?.onClick.AddListener(RewardedAdConsentCoordinator.ShowPrivacyOptionsForm);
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
        if (button != null) button.interactable = required;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = required ? 1f : 0f;
            canvasGroup.interactable = required;
            canvasGroup.blocksRaycasts = required;
        }
    }
}
