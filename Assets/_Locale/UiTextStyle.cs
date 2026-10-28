using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

/// <summary>Explicit semantic style, retained by prefab clones and locale changes.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
public sealed class UiTextStyle : MonoBehaviour
{
    [SerializeField] UiTextRole role;
    [Tooltip("Zero preserves the authored size and layout. Sizes are canvas units, not screen pixels.")]
    [SerializeField, Min(0)] float pointSize;
    [Tooltip("Zero retains the authored minimum for compact labels and user names.")]
    [SerializeField, Range(0f, 1f)] float minimumSizeRatio;
    [SerializeField] bool overrideColor;
    [SerializeField] Color textColor = Color.white;

    TMP_Text label;
    bool capturedLayout;
    float authoredSize;
    float authoredMinimum;
    bool authoredAutoSize;
    public UiTextRole Role => role;

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Apply();
    }

    void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    void OnLocaleChanged(Locale locale) => Apply(locale != null ? locale.Identifier.Code : "en");

    public static UiTextStyle SetRole(TMP_Text text, UiTextRole role, float pointSize = 0f)
    {
        if (text == null) return null;
        UiTextStyle style = text.GetComponent<UiTextStyle>();
        if (style == null) style = text.gameObject.AddComponent<UiTextStyle>();
        style.role = role;
        style.pointSize = pointSize;
        style.capturedLayout = false;
        style.Apply();
        return style;
    }

    public void Apply() => Apply(LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en");

    public void Apply(string locale)
    {
        // Numeric labels retain their authored font, material, spacing and sizing.
        if (role is UiTextRole.Unassigned or UiTextRole.Numeric) return;
        label ??= GetComponent<TMP_Text>();
        UiTypographyTheme theme = UiTypographyTheme.Current;
        TMP_FontAsset font = theme != null ? theme.GetFont(role, locale) : null;
        if (label == null || font == null) return;
        if (!capturedLayout)
        {
            authoredAutoSize = label.enableAutoSizing;
            authoredSize = authoredAutoSize ? label.fontSizeMax : label.fontSize;
            authoredMinimum = label.fontSizeMin;
            capturedLayout = true;
        }

        label.font = font;
        label.fontSharedMaterial = theme.GetMaterial(font, role);
        // Weight comes from the actual typeface, not synthetic emboldening.
        label.fontStyle &= ~FontStyles.Bold;
        label.fontWeight = FontWeight.Regular;
        label.characterSpacing = 0f;
        label.wordSpacing = 0f;
        label.lineSpacing = role == UiTextRole.Body ? 8f : 0f;
        float size = pointSize > 0f ? pointSize : authoredSize;
        label.fontSize = size;
        label.enableAutoSizing = authoredAutoSize;
        if (authoredAutoSize)
        {
            label.fontSizeMax = size;
            label.fontSizeMin = minimumSizeRatio > 0f ? size * minimumSizeRatio : Mathf.Min(size, authoredMinimum);
        }
        if (role == UiTextRole.Body) label.textWrappingMode = TextWrappingModes.Normal;
        if (overrideColor) label.color = textColor;
        label.UpdateMeshPadding();
    }
}
