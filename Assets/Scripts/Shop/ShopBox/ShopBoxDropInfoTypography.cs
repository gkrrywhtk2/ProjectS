using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

/// <summary>Clean, locale-aware text for the white information surface inside the themed popup.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
public sealed class ShopBoxDropInfoTypography : MonoBehaviour
{
    public TMP_FontAsset korean;
    public TMP_FontAsset english;
    public TMP_FontAsset japanese;

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Apply();
    }

    void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    void OnLocaleChanged(Locale _) => Apply();

    public void Apply()
    {
        string locale = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en";
        if (UiTypographyTheme.Current != null)
        {
            var shared = GetComponent<UiTextStyle>();
            if (shared == null) shared = UiTextStyle.SetRole(GetComponent<TMP_Text>(), UiTextRole.Body);
            shared.Configure(UiTextSurface.Light, true);
            shared.Apply(locale);
            return;
        }
        TMP_FontAsset font = locale.StartsWith("ko") ? korean : locale.StartsWith("ja") ? japanese : english;
        if (font == null) return;
        var text = GetComponent<TMP_Text>();
        text.font = font;
        text.fontSharedMaterial = UiTypographyTheme.Current != null
            ? UiTypographyTheme.Current.GetMaterial(font, UiTextRole.Body) : font.material;
        text.fontStyle = FontStyles.Normal;
        text.fontWeight = FontWeight.Regular;
        text.characterSpacing = text.wordSpacing = 0;
        text.UpdateMeshPadding();
    }
}
