using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Semantic role, shared layout intent and independent locale overrides, retained by clones.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
public sealed class UiTextStyle : MonoBehaviour
{
    [SerializeField] UiTextRole role;
    [SerializeField, HideInInspector] UiTextRole legacyRole;
    [SerializeField, Min(0)] float pointSize;
    [SerializeField, Range(0f, 1f)] float minimumSizeRatio;
    [Tooltip("Keep the authored text rectangle and shrink long labels within it in every locale.")]
    [SerializeField] bool autoSizeInFixedRect;
    [SerializeField] bool overrideColor;
    [SerializeField] Color textColor = Color.white;
    [Header("Korean presentation")]
    [SerializeField] UiTextSurface koreanSurface;
    [SerializeField] UiTextEmphasis koreanEmphasis;
    [Tooltip("Local canvas units; zero uses the shared role range.")]
    [SerializeField, Min(0)] float koreanPointSize;
    [Tooltip("Authored scale relative to the root canvas. Independent of entrance/pop animations.")]
    [SerializeField, Min(.001f)] float koreanReferenceScale = 1f;
    [SerializeField] bool koreanCompact;
    [SerializeField] bool koreanKeepAlignment;
    [Tooltip("Center a standalone Korean prompt or short card summary within its text area.")]
    [SerializeField] bool koreanCenterAlignment;
    [Tooltip("Zero keeps role alignment; an explicit value applies only to this Korean view.")]
    [SerializeField] TextAlignmentOptions koreanAlignment;
    [Tooltip("Optional icon size for a compact icon/price button. Zero keeps its authored layout.")]
    [SerializeField, Min(0)] float koreanInlineIconSize;
    [SerializeField, HideInInspector] InlineState inlineState;
    [SerializeField] bool koreanSymmetricPadding;
    [SerializeField, HideInInspector] LayoutGroup paddingGroup;
    [SerializeField, HideInInspector] int originalPaddingLeft;
    [SerializeField] bool koreanOnly;
    [SerializeField, Min(0)] float koreanMinimumHeight;
    [SerializeField, Min(0)] float koreanMinimumWidth;
    [Tooltip("Optional horizontal column bounds within the parent (0..1). Equal values keep the authored layout.")]
    [SerializeField] Vector2 koreanColumn;
    [SerializeField] Vector2 koreanPositionOffset;
    [Tooltip("Optional local width/height. Use for text inside content-sized layout parents.")]
    [SerializeField] Vector2 koreanSize;
    [SerializeField] Vector2 koreanRow;
    [SerializeField, HideInInspector] LayoutElement widthConstraint;
    [SerializeField, HideInInspector] float originalLayoutMinimumWidth;
    [SerializeField, HideInInspector] float originalLayoutMinimumHeight = -1;
    [SerializeField, HideInInspector] bool heightConstraintCaptured;
    [SerializeField, HideInInspector] bool ownsWidthConstraint, originalLayoutEnabled;

    [Serializable]
    public sealed class Presentation
    {
        public UiTextSurface surface;
        public UiTextEmphasis emphasis;
        public float referenceScale = 1;
        public bool compact, keepAlignment, centerAlignment, symmetricPadding;
        public TextAlignmentOptions alignment;
        public float inlineIconSize, minimumHeight, minimumWidth;
        public Vector2 column, row, size, positionOffset;
    }
    [Serializable]
    public sealed class LocaleOverride
    {
        public string locale;
        public float pointSize, minimumWidth, inlineTextPadding;
        public Vector2 size, positionOffset;
        public bool overrideColumn;
        public Vector2 column;
        public TextAlignmentOptions alignment;
        public bool multiline;
        public int maximumLines;
    }
    [Header("Shared layout intent and locale-specific calibration")]
    [SerializeField] Presentation presentation;
    [SerializeField] LocaleOverride[] localeOverrides = Array.Empty<LocaleOverride>();

    Presentation ReadLegacyPresentation() => new Presentation {
        surface = koreanSurface, emphasis = koreanEmphasis, referenceScale = koreanReferenceScale,
        compact = koreanCompact, keepAlignment = koreanKeepAlignment, centerAlignment = koreanCenterAlignment,
        symmetricPadding = koreanSymmetricPadding, alignment = koreanAlignment, inlineIconSize = koreanInlineIconSize,
        minimumHeight = koreanMinimumHeight, minimumWidth = koreanMinimumWidth, column = koreanColumn,
        row = koreanRow, size = koreanSize, positionOffset = koreanPositionOffset
    };

    // One-time compatibility migration. Font metrics remain in the locale profile; only the
    // accepted relationship between controls is shared. Each locale can then calibrate its own area.
    public void MigratePresentation()
    {
        localeOverrides ??= Array.Empty<LocaleOverride>();
        if (presentation != null) return;
        presentation = ReadLegacyPresentation();
        if (koreanPointSize > 0 && localeOverrides.Length == 0)
            localeOverrides = new[] {
                new LocaleOverride { locale = "en", pointSize = koreanPointSize },
                new LocaleOverride { locale = "ja", pointSize = koreanPointSize }
            };
    }
    LocaleOverride FindOverride(string locale)
    {
        string profile = UiTypographyTheme.ProfileCode(locale);
        foreach (var item in localeOverrides)
            if (item != null && string.Equals(UiTypographyTheme.ProfileCode(item.locale), profile, StringComparison.OrdinalIgnoreCase))
                return item;
        return null;
    }
    public LocaleOverride EditLocale(string locale)
    {
        MigratePresentation();
        var found = FindOverride(locale);
        if (found != null) return found;
        var list = new System.Collections.Generic.List<LocaleOverride>(localeOverrides);
        found = new LocaleOverride { locale = UiTypographyTheme.ProfileCode(locale) };
        list.Add(found); localeOverrides = list.ToArray(); return found;
    }

    // Serialized so Instantiate while Korean is active can still restore the authored font/layout.
    [SerializeField, HideInInspector] TextState authored;
    [SerializeField, HideInInspector] TextState applied;
    TMP_Text label;
    public UiTextRole Role => role;
    public TMP_FontAsset AuthoredFont => authored != null ? authored.font : GetComponent<TMP_Text>().font;
    public Material AuthoredMaterial => authored != null ? authored.material : GetComponent<TMP_Text>().fontSharedMaterial;

    [Serializable]
    sealed class RectState
    {
        public RectTransform rect;
        public Vector2 minimum, maximum, position, size, pivot;
        public static RectState Read(RectTransform r) => new RectState { rect = r, minimum = r.anchorMin,
            maximum = r.anchorMax, position = r.anchoredPosition, size = r.sizeDelta, pivot = r.pivot };
        public void Restore()
        {
            if (rect == null) return;
            rect.anchorMin = minimum; rect.anchorMax = maximum; rect.pivot = pivot;
            rect.sizeDelta = size; rect.anchoredPosition = position;
        }
    }
    [Serializable]
    sealed class InlineState
    {
        public RectState group, icon;
        public LayoutGroup layout;
        public bool enabled;
        public static InlineState Read(TMP_Text text)
        {
            var parent = text.transform.parent as RectTransform;
            var layout = parent != null ? parent.GetComponent<HorizontalLayoutGroup>() : null;
            if (layout == null) return null;
            foreach (Transform child in parent)
                if (child != text.transform && child.GetComponent<Image>() != null)
                    return new InlineState { group = RectState.Read(parent), icon = RectState.Read((RectTransform)child),
                        layout = layout, enabled = layout.enabled };
            return null;
        }
        public void Restore()
        { group?.Restore(); icon?.Restore(); if (layout != null) layout.enabled = enabled; }
        public void Apply(TMP_Text text, float iconSize, float textPadding)
        {
            layout.enabled = false;
            var parent = group.rect;
            parent.anchorMin = Vector2.zero; parent.anchorMax = Vector2.one;
            parent.pivot = new Vector2(.5f, .5f); parent.sizeDelta = new Vector2(-16, -12); parent.anchoredPosition = Vector2.zero;
            var image = icon.rect;
            image.anchorMin = image.anchorMax = new Vector2(0, .5f); image.pivot = new Vector2(.5f, .5f);
            image.sizeDelta = Vector2.one * iconSize; image.anchoredPosition = new Vector2(iconSize / 2, 0);
            var rect = text.rectTransform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            float inset = iconSize + 8;
            rect.sizeDelta = new Vector2(-inset, 0);
            rect.anchoredPosition = new Vector2(inset * (1 - rect.pivot.x), 0);
            text.margin = new Vector4(textPadding, 0, textPadding, 0); text.alignment = TextAlignmentOptions.Midline;
        }
    }

    [Serializable]
    sealed class TextState
    {
        public TMP_FontAsset font;
        public Material material;
        public float size, minimum, maximum, characterSpacing, wordSpacing, lineSpacing;
        public bool autoSize, vertexGradient;
        public Color color;
        public FontStyles style;
        public FontWeight weight;
        public int maximumLines = 99999;
        public TextAlignmentOptions alignment;
        public TextWrappingModes wrapping;
        public Vector4 margin;
        public Vector2 sizeDelta, anchorMin, anchorMax, position;
        public static TextState Read(TMP_Text t) => new TextState {
            font = t.font, material = t.fontSharedMaterial, size = t.fontSize,
            minimum = t.fontSizeMin, maximum = t.fontSizeMax, autoSize = t.enableAutoSizing, vertexGradient = t.enableVertexGradient,
            characterSpacing = t.characterSpacing, wordSpacing = t.wordSpacing, lineSpacing = t.lineSpacing,
            color = t.color, style = t.fontStyle, weight = t.fontWeight, alignment = t.alignment, maximumLines = t.maxVisibleLines,
            wrapping = t.textWrappingMode, margin = t.margin, sizeDelta = t.rectTransform.sizeDelta,
            anchorMin = t.rectTransform.anchorMin, anchorMax = t.rectTransform.anchorMax, position = t.rectTransform.anchoredPosition };
        public void Write(TMP_Text t)
        {
            t.font = font; t.fontSharedMaterial = material;
            t.fontSize = size; t.fontSizeMin = minimum; t.fontSizeMax = maximum; t.enableAutoSizing = autoSize;
            t.enableVertexGradient = vertexGradient;
            t.characterSpacing = characterSpacing; t.wordSpacing = wordSpacing; t.lineSpacing = lineSpacing;
            t.color = color; t.fontStyle = style; t.fontWeight = weight; t.alignment = alignment;
            t.textWrappingMode = wrapping; t.margin = margin;
            t.maxVisibleLines = maximumLines;
            t.rectTransform.anchorMin = anchorMin; t.rectTransform.anchorMax = anchorMax;
            t.rectTransform.sizeDelta = sizeDelta; t.rectTransform.anchoredPosition = position;
        }
        public void Absorb(TMP_Text t, TextState last)
        {
            if (last == null) return;
            if (t.font != last.font) { font = t.font; material = t.fontSharedMaterial; }
            else if (t.fontSharedMaterial != last.material && t.fontSharedMaterial != null
                && (t.fontSharedMaterial.hideFlags & HideFlags.DontSave) == 0) material = t.fontSharedMaterial;
            if (!t.enableAutoSizing && !Mathf.Approximately(t.fontSize, last.size)) size = t.fontSize;
            if (!Mathf.Approximately(t.fontSizeMax, last.maximum)) maximum = t.fontSizeMax;
            if (!Mathf.Approximately(t.fontSizeMin, last.minimum)) minimum = t.fontSizeMin;
            if (t.enableAutoSizing != last.autoSize) autoSize = t.enableAutoSizing;
            if (t.enableVertexGradient != last.vertexGradient) vertexGradient = t.enableVertexGradient;
            if (t.color != last.color) color = t.color;
            if (t.alignment != last.alignment) alignment = t.alignment;
            if (t.textWrappingMode != last.wrapping) wrapping = t.textWrappingMode;
            if (t.margin != last.margin) margin = t.margin;
            if (t.rectTransform.sizeDelta != last.sizeDelta) sizeDelta = t.rectTransform.sizeDelta;
            if (t.rectTransform.anchorMin != last.anchorMin) anchorMin = t.rectTransform.anchorMin;
            if (t.rectTransform.anchorMax != last.anchorMax) anchorMax = t.rectTransform.anchorMax;
            if (t.rectTransform.anchoredPosition != last.position) position = t.rectTransform.anchoredPosition;
            if (t.fontStyle != last.style) style = t.fontStyle;
            if (t.fontWeight != last.weight) weight = t.fontWeight;
            if (t.maxVisibleLines != last.maximumLines) maximumLines = t.maxVisibleLines;
            if (!Mathf.Approximately(t.characterSpacing, last.characterSpacing)) characterSpacing = t.characterSpacing;
            if (!Mathf.Approximately(t.wordSpacing, last.wordSpacing)) wordSpacing = t.wordSpacing;
            if (!Mathf.Approximately(t.lineSpacing, last.lineSpacing)) lineSpacing = t.lineSpacing;
        }
    }

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Apply();
    }
    void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    void OnLocaleChanged(Locale locale) => Apply();

    public static UiTextStyle SetRole(TMP_Text text, UiTextRole role, float pointSize = 0f)
    {
        if (text == null) return null;
        UiTextStyle style = text.GetComponent<UiTextStyle>();
        if (style == null) style = text.gameObject.AddComponent<UiTextStyle>();
        style.role = role; style.pointSize = pointSize;
        style.Apply();
        return style;
    }

    public static UiTextStyle SetKoreanRole(TMP_Text text, UiTextRole koreanRole)
    {
        if (text == null) return null;
        var style = text.GetComponent<UiTextStyle>();
        if (style == null) return SetRole(text, koreanRole);
        if (style.legacyRole == UiTextRole.Unassigned) style.legacyRole = style.role;
        style.role = koreanRole; style.Apply();
        return style;
    }

    public void Apply() => Apply(ProjectSLocalization.SelectedCode);

    public void SetAutoSizeInFixedRect(float minimumRatio = .25f)
    {
        minimumRatio = Mathf.Clamp(minimumRatio, .01f, 1f);
        if (autoSizeInFixedRect && Mathf.Approximately(minimumSizeRatio, minimumRatio)) return;
        autoSizeInFixedRect = true;
        minimumSizeRatio = minimumRatio;
        Apply();
    }

    public void Apply(string locale)
    {
        if (role == UiTextRole.Unassigned) return;
        if (label == null) label = GetComponent<TMP_Text>();
        UiTypographyTheme theme = UiTypographyTheme.Current;
        if (label == null || theme == null) return;
        if (authored == null) authored = TextState.Read(label);
        else authored.Absorb(label, applied);
        authored.Write(label);
        inlineState?.Restore();
        if (paddingGroup != null)
        {
            paddingGroup.padding.left = originalPaddingLeft;
            LayoutRebuilder.MarkLayoutForRebuild(paddingGroup.transform as RectTransform);
        }
        bool korean = theme.GetProfile(locale).legacyKoreanPresentation;
        MigratePresentation();
        Presentation intent = korean ? ReadLegacyPresentation() : presentation;
        if (intent.symmetricPadding)
        {
            if (paddingGroup == null && label.transform.parent != null)
            {
                paddingGroup = label.transform.parent.GetComponent<LayoutGroup>();
                if (paddingGroup != null) originalPaddingLeft = paddingGroup.padding.left;
            }
            if (paddingGroup != null)
            {
                paddingGroup.padding.left = paddingGroup.padding.right;
                LayoutRebuilder.MarkLayoutForRebuild(paddingGroup.transform as RectTransform);
            }
        }
        if (widthConstraint != null)
        {
            widthConstraint.minWidth = originalLayoutMinimumWidth;
            if (heightConstraintCaptured) widthConstraint.minHeight = originalLayoutMinimumHeight;
            widthConstraint.enabled = !ownsWidthConstraint && originalLayoutEnabled;
        }
        ApplyProfile(theme, locale, intent, korean || autoSizeInFixedRect ? null : FindOverride(locale));
        label.UpdateMeshPadding();
        applied = TextState.Read(label);
    }

    public void ConfigureKorean(UiTextSurface surface, bool keepAlignment = false, bool onlyKorean = false)
    {
        koreanSurface = surface; koreanKeepAlignment = keepAlignment; koreanOnly = onlyKorean;
        if (presentation != null) { presentation.surface = surface; presentation.keepAlignment = keepAlignment; }
    }

    public void Configure(UiTextSurface surface, bool keepAlignment = false)
        => ConfigureKorean(surface, keepAlignment);

    public void SetKoreanRow(Vector2 row)
    { koreanRow = row; if (presentation != null) presentation.row = row; Apply(); }

    public void SetKoreanAlignment(TextAlignmentOptions alignment)
    { koreanAlignment = alignment; if (presentation != null) presentation.alignment = alignment; Apply(); }

    public void SetValueRow(Vector2 row) => SetKoreanRow(row);
    public void SetAlignment(TextAlignmentOptions alignment) => SetKoreanAlignment(alignment);

    public void InheritTypeface(TMP_Text source)
    {
        if (label == null) label = GetComponent<TMP_Text>();
        if (authored == null) authored = TextState.Read(label);
        var sourceStyle = source.GetComponent<UiTextStyle>();
        authored.font = sourceStyle != null ? sourceStyle.AuthoredFont : source.font;
        authored.material = sourceStyle != null ? sourceStyle.AuthoredMaterial : source.fontSharedMaterial;
    }

    void ApplyProfile(UiTypographyTheme theme, string locale, Presentation intent, LocaleOverride calibration)
    {
        TMP_FontAsset font = theme.GetFont(role, locale);
        if (font == null) return;
        var rule = theme.GetStyle(role, locale);
        var profile = theme.GetProfile(locale);
        label.font = font; label.fontSharedMaterial = theme.GetMaterial(font, role, locale, intent.surface);
        label.fontStyle &= ~(FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase | FontStyles.SmallCaps);
        label.fontWeight = FontWeight.Regular;
        label.enableVertexGradient = false;
        label.characterSpacing = label.wordSpacing = 0f;
        float scale = Mathf.Max(.001f, intent.referenceScale);
        bool korean = profile.legacyKoreanPresentation;
        float min = rule.minimum, max = rule.maximum;
        if (intent.compact && role is UiTextRole.Label or UiTextRole.Action or UiTextRole.SectionTitle or UiTextRole.Numeric)
        { min = profile.compactMinimum; max = role == UiTextRole.Label ? profile.compactLabelMaximum : profile.compactControlMaximum; }
        float authoredSize = authored.autoSize ? authored.maximum : authored.size;
        float localSize = korean ? koreanPointSize : calibration?.pointSize ?? 0;
        float size = localSize > 0 ? localSize : (profile.useAuthoredSize ? Mathf.Clamp(authoredSize * scale, min, max) : Mathf.Clamp(rule.size, min, max)) / scale;
        if (label is TextMeshPro) size = localSize > 0 ? localSize : authoredSize;
        label.fontSize = size;
        if (profile.reserveGlyphMetrics && label is TextMeshProUGUI)
        {
            // Content-sized price labels must reserve the visible SDF outline as well
            // as the glyph advance. This also protects negative side bearings (J, j).
            float inset = Mathf.Ceil(rule.outline * (font.atlasPadding + 1) * size / Mathf.Max(1, font.faceInfo.pointSize)) + 1
                + Mathf.Max(0, label.margin.y) + Mathf.Max(0, label.margin.w);
            label.margin += new Vector4(inset, 0, inset, 0);
        }
        if (authored.autoSize)
        {
            label.fontSizeMax = size;
            label.fontSizeMin = Mathf.Min(size, Mathf.Max(min / scale, size * .9f));
        }
        label.lineSpacing = role is UiTextRole.Body or UiTextRole.Caption
            ? (rule.lineHeight * font.faceInfo.pointSize - font.faceInfo.lineHeight) / Mathf.Max(.01f, font.faceInfo.scale) : 0;
        if (!intent.keepAlignment)
        {
            if (role is UiTextRole.Title or UiTextRole.Action or UiTextRole.Display or UiTextRole.Timer)
                label.alignment = TextAlignmentOptions.Center;
            else if (role is UiTextRole.Body or UiTextRole.Caption)
                label.alignment = TextAlignmentOptions.MidlineLeft;
            if (intent.centerAlignment) label.horizontalAlignment = HorizontalAlignmentOptions.Center;
        }
        if (intent.alignment != 0) label.alignment = intent.alignment;
        if (role is UiTextRole.Body or UiTextRole.Caption) label.textWrappingMode = TextWrappingModes.Normal;
        else if (UiTypographyTheme.IsNumeric(role) || role is UiTextRole.Action or UiTextRole.Title or UiTextRole.Display)
            label.textWrappingMode = TextWrappingModes.NoWrap;
        Color color = authored.color;
        if (intent.emphasis != UiTextEmphasis.Authored)
        {
            Color.RGBToHSV(color, out _, out float saturation, out float brightness);
            if (intent.surface == UiTextSurface.Light) color = profile.inkColor;
            else if (brightness < .55f || saturation < .22f) color = Color.white;
            color = intent.emphasis == UiTextEmphasis.Gold ? profile.goldColor
                : intent.emphasis == UiTextEmphasis.Skill ? profile.skillColor
                : intent.emphasis == UiTextEmphasis.Warning ? profile.warningColor : color;
            color.a = authored.color.a;
        }
        label.color = color;
        if (autoSizeInFixedRect)
        {
            // TMP measures the current translation after Bind/localization and again when
            // its parent is laid out. Keep the box fixed instead of growing it per locale.
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = size * Mathf.Clamp(minimumSizeRatio, .01f, 1f);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.maxVisibleLines = 1;
            return;
        }
        if (intent.size.x > 0) label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, intent.size.x);
        if (intent.size.y > 0) label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, intent.size.y);
        if (intent.column.y > intent.column.x)
        {
            var rect = label.rectTransform;
            rect.anchorMin = new Vector2(intent.column.x, rect.anchorMin.y);
            rect.anchorMax = new Vector2(intent.column.y, rect.anchorMax.y);
            rect.anchoredPosition = new Vector2((.5f - rect.pivot.x) * 20, rect.anchoredPosition.y);
            rect.sizeDelta = new Vector2(-20, rect.sizeDelta.y);
        }
        if (intent.row.y > intent.row.x)
        {
            var rect = label.rectTransform;
            rect.anchorMin = new Vector2(rect.anchorMin.x, intent.row.x);
            rect.anchorMax = new Vector2(rect.anchorMax.x, intent.row.y);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, (.5f - rect.pivot.y) * 8);
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, -8);
            if (UiTypographyTheme.IsNumeric(role) && intent.alignment == 0) label.alignment = TextAlignmentOptions.MidlineRight;
        }
        if (intent.minimumHeight > 0 && label.rectTransform.rect.height < intent.minimumHeight)
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, intent.minimumHeight);
        float minimumWidth = Mathf.Max(intent.minimumWidth, calibration?.minimumWidth ?? 0);
        if (minimumWidth > 0 && label.rectTransform.rect.width < minimumWidth)
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, minimumWidth);
        if (minimumWidth > 0 && label.transform.parent != null && label.transform.parent.GetComponent<LayoutGroup>() != null)
        {
            if (widthConstraint == null)
            {
                widthConstraint = label.GetComponent<LayoutElement>();
                ownsWidthConstraint = widthConstraint == null;
                if (ownsWidthConstraint) widthConstraint = label.gameObject.AddComponent<LayoutElement>();
                originalLayoutMinimumWidth = ownsWidthConstraint ? -1 : widthConstraint.minWidth;
                originalLayoutEnabled = widthConstraint.enabled;
            }
            widthConstraint.enabled = true;
            widthConstraint.minWidth = Mathf.Max(originalLayoutMinimumWidth, minimumWidth);
        }
        if (calibration != null)
        {
            if (calibration.size.x > 0) label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, calibration.size.x);
            if (calibration.size.y > 0) label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, calibration.size.y);
            if (calibration.overrideColumn)
            {
                var rect = label.rectTransform;
                rect.anchorMin = new Vector2(calibration.column.x, rect.anchorMin.y);
                rect.anchorMax = new Vector2(calibration.column.y, rect.anchorMax.y);
                rect.sizeDelta = new Vector2(-20, rect.sizeDelta.y);
                rect.anchoredPosition = new Vector2((.5f - rect.pivot.x) * 20, rect.anchoredPosition.y);
            }
            if (calibration.alignment != 0) label.alignment = calibration.alignment;
            if (calibration.multiline) label.textWrappingMode = TextWrappingModes.Normal;
            if (calibration.maximumLines > 0) label.maxVisibleLines = calibration.maximumLines;
            label.rectTransform.anchoredPosition += calibration.positionOffset;
        }
        if (profile.reserveGlyphMetrics && label is TextMeshProUGUI)
        {
            // The same visible glyph height has a different line box in Sen and Noto JP.
            // Reserve that box instead of shrinking every locale to the Korean font's metrics.
            float lineBox = Mathf.Ceil((font.faceInfo.ascentLine - font.faceInfo.descentLine)
                * size / Mathf.Max(1, font.faceInfo.pointSize)) + 1
                + Mathf.Max(0, label.margin.y) + Mathf.Max(0, label.margin.w);
            if (label.rectTransform.rect.height < lineBox)
            {
                label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, lineBox);
                var group = label.transform.parent != null ? label.transform.parent.GetComponent<LayoutGroup>() : null;
                if (group != null && group.enabled)
                {
                    if (widthConstraint == null)
                    {
                        widthConstraint = label.GetComponent<LayoutElement>();
                        ownsWidthConstraint = widthConstraint == null;
                        if (ownsWidthConstraint) widthConstraint = label.gameObject.AddComponent<LayoutElement>();
                        originalLayoutMinimumWidth = ownsWidthConstraint ? -1 : widthConstraint.minWidth;
                        originalLayoutEnabled = widthConstraint.enabled;
                    }
                    if (!heightConstraintCaptured)
                    { originalLayoutMinimumHeight = widthConstraint.minHeight; heightConstraintCaptured = true; }
                    widthConstraint.enabled = true;
                    widthConstraint.minHeight = Mathf.Max(originalLayoutMinimumHeight, lineBox);
                    LayoutRebuilder.MarkLayoutForRebuild(group.transform as RectTransform);
                }
            }
        }
        label.rectTransform.anchoredPosition += intent.positionOffset;
        if (intent.inlineIconSize > 0)
        {
            if (inlineState?.layout == null || inlineState.group?.rect == null || inlineState.icon?.rect == null)
                inlineState = InlineState.Read(label);
            inlineState?.Apply(label, intent.inlineIconSize, Mathf.Max(0, calibration?.inlineTextPadding ?? 0));
        }
    }
}
