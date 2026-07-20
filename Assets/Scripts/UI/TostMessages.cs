using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class TostMessages : MonoBehaviour
{
    const string ToastTable = "ToastMessage";
    const string ComingSoonKey = "toast.coming_soon";
    const string NotEnoughCurrencyKey = "toast.not_enough_currency";

    public ToastMessage parent;
    public Sprite[] colors;
    public TMP_Text message;

    Image backgroundImage;
    LocalizedFontManager localizedFontManager;
    ToastMessageMenu currentMenu = ToastMessageMenu.ComingSoon;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        Refresh(currentMenu);
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
    }

    void OnValidate()
    {
        CacheReferences();
    }

    public void Refresh(ToastMessageMenu menu)
    {
        currentMenu = menu;
        CacheReferences();
        RefreshColor(menu);
        RefreshMessage(menu);
    }

    public void ColseParent()
    {
        if (parent != null)
        {
            parent.gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(false);
    }

    public void CloseParent()
    {
        ColseParent();
    }

    void RefreshColor(ToastMessageMenu menu)
    {
        if (backgroundImage == null || colors == null || colors.Length == 0)
        {
            return;
        }

        int colorIndex = Mathf.Clamp((int)menu, 0, colors.Length - 1);
        Sprite color = colors[colorIndex];
        if (color != null)
        {
            backgroundImage.sprite = color;
        }
    }

    void RefreshMessage(ToastMessageMenu menu)
    {
        if (message == null)
        {
            return;
        }

        message.text = LocalizationSettings.StringDatabase.GetLocalizedString(
            ToastTable,
            GetMessageKey(menu));

        localizedFontManager?.ApplyFonts(transform);
    }

    static string GetMessageKey(ToastMessageMenu menu)
    {
        return menu switch
        {
            ToastMessageMenu.NotEnoughCurrency => NotEnoughCurrencyKey,
            _ => ComingSoonKey
        };
    }

    void OnSelectedLocaleChanged(Locale locale)
    {
        Refresh(currentMenu);
    }

    void CacheReferences()
    {
        if (backgroundImage == null)
        {
            backgroundImage = GetComponent<Image>();
        }

        if (message == null)
        {
            message = GetComponentInChildren<TMP_Text>(true);
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = GetComponentInParent<LocalizedFontManager>();
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = FindFirstObjectByType<LocalizedFontManager>();
        }
    }
}
