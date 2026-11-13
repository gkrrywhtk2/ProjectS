using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

public enum UiTextRole
{
    Unassigned,
    Title,
    SectionTitle,
    Body,
    Action,
    Label,
    Numeric,
    Caption,
    Display,
    Timer,
    CombatNumeric
}

public enum UiTextSurface { Default, Light }
public enum UiTextEmphasis { Default, Authored, Gold, Skill, Warning }

[CreateAssetMenu(menuName = "ProjectS/UI/Typography Theme")]
public sealed class UiTypographyTheme : ScriptableObject
{
    public const string ResourcePath = "UI/UiTypographyTheme";

    [Serializable]
    public sealed class FontSet
    {
        public TMP_FontAsset title;
        public TMP_FontAsset body;
        public TMP_FontAsset label;
        public TMP_FontAsset caption;
    }

    [Serializable]
    public sealed class RoleStyle
    {
        public UiTextRole role;
        public float size, minimum, maximum, outline, lineHeight = 1.2f;
        public RoleStyle(UiTextRole role, float size, float minimum, float maximum, float outline, float lineHeight = 1.2f)
        { this.role = role; this.size = size; this.minimum = minimum; this.maximum = maximum; this.outline = outline; this.lineHeight = lineHeight; }
    }

    [Serializable]
    public sealed class RoleFont
    {
        public UiTextRole role;
        public TMP_FontAsset font;
    }

    [Serializable]
    public sealed class LocaleProfile
    {
        public string locale;
        public FontSet fonts = new();
        public RoleStyle[] styles = Array.Empty<RoleStyle>();
        public RoleFont[] roleFonts = Array.Empty<RoleFont>();
        [Tooltip("Compatibility with the approved Korean presentation fields. Do not enable for a new language.")]
        public bool legacyKoreanPresentation;
        public bool useAuthoredSize;
        public bool reserveGlyphMetrics = true;
        public bool outlineKeyword = true;
        [Tooltip("Enable mark positioning and prepare OpenType features for scripts with combining marks.")]
        public bool useMarkPositioning;
        public bool allowUnregisteredRegionVariants;
        public float compactMinimum = 26, compactLabelMaximum = 30, compactControlMaximum = 36;
        public Color outlineColor = new Color32(21, 16, 24, 255);
        public Color inkColor = new Color32(24, 32, 48, 255);
        public Color goldColor = new Color32(255, 204, 51, 255);
        public Color skillColor = new Color32(30, 216, 180, 255);
        public Color warningColor = new Color32(255, 114, 114, 255);

        public TMP_FontAsset GetFont(UiTextRole role)
        {
            foreach (var binding in roleFonts ?? Array.Empty<RoleFont>())
                if (binding != null && binding.role == role) return binding.font;
            if (role == UiTextRole.Caption) return fonts.caption != null ? fonts.caption : fonts.body;
            if (IsNumeric(role)) return fonts.label;
            return role is UiTextRole.Title or UiTextRole.SectionTitle or UiTextRole.Action or UiTextRole.Display
                ? fonts.title : role == UiTextRole.Label ? fonts.label : fonts.body;
        }

        public IEnumerable<TMP_FontAsset> Fonts => new[] { fonts.title, fonts.body, fonts.label, fonts.caption }
            .Concat((roleFonts ?? Array.Empty<RoleFont>()).Where(b => b != null).Select(b => b.font))
            .Where(f => f != null).Distinct();
    }

    public List<LocaleProfile> localeProfiles = new();
    // Source compatibility for existing integrations; serialized profile data has one owner.
    public FontSet english => GetProfile("en").fonts;
    public FontSet korean => GetProfile("ko").fonts;
    public FontSet japanese => GetProfile("ja").fonts;
    public RoleStyle[] englishStyles => GetProfile("en").styles;
    public RoleStyle[] koreanStyles => GetProfile("ko").styles;
    public RoleStyle[] japaneseStyles => GetProfile("ja").styles;
    public Color outlineColor = new Color32(13, 30, 48, 255);
    public Color koreanOutlineColor = new Color32(21, 16, 24, 255);
    public Color koreanInkColor = new Color32(24, 32, 48, 255);
    public Color koreanGoldColor = new Color32(255, 204, 51, 255);
    public Color koreanSkillColor = new Color32(30, 216, 180, 255);
    public Color koreanWarningColor = new Color32(255, 114, 114, 255);


    static UiTypographyTheme current;
    readonly Dictionary<(TMP_FontAsset, UiTextRole, string, UiTextSurface), Material> materials = new();

    public static UiTypographyTheme Current => current != null
        ? current : current = Resources.Load<UiTypographyTheme>(ResourcePath);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCurrent() => current = null;

    public TMP_FontAsset GetFont(UiTextRole role, string locale)
    {
        if (role == UiTextRole.Unassigned) return null;
        return GetProfile(locale).GetFont(role);
    }

    public static bool IsKorean(string locale) => ProfileCode(locale) == "ko";
    // An unknown code retains its identity. It must never edit another language's calibration.
    public static string ProfileCode(string locale)
    {
        var catalog = ProjectSLanguageCatalog.Load();
        string code = string.IsNullOrWhiteSpace(locale) ? catalog?.DefaultLanguageCode ?? "en" : locale.Trim();
        return catalog?.Find(code)?.Code ?? code;
    }

    public LocaleProfile GetProfile(string locale)
    {
        string code = ProfileCode(locale);
        foreach (var profile in localeProfiles)
            if (profile != null && string.Equals(profile.locale, code, StringComparison.OrdinalIgnoreCase)) return profile;
        // Font-only legacy compatibility. A separately registered locale always needs its own profile.
        if (ProjectSLanguageCatalog.Load()?.Find(code) == null && code.Contains("-"))
        {
            string parent = code.Substring(0, code.IndexOf('-'));
            foreach (var profile in localeProfiles)
                if (profile != null && profile.allowUnregisteredRegionVariants
                    && string.Equals(profile.locale, parent, StringComparison.OrdinalIgnoreCase)) return profile;
        }
        throw new InvalidOperationException("No approved typography profile is registered for '" + code + "'.");
    }

    public IEnumerable<string> GetConfigurationErrors(ProjectSLanguageCatalog catalog)
    {
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in localeProfiles)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.locale))
            { yield return "Every typography profile needs a locale code."; continue; }
            if (!codes.Add(profile.locale)) yield return "Duplicate typography profile: " + profile.locale;
            var registered = catalog?.Find(profile.locale);
            if (catalog != null && (registered == null || registered.Code != profile.locale))
                yield return "Typography profile must use a catalog's canonical locale code: " + profile.locale;
            if (profile.fonts == null)
            { yield return profile.locale + ": missing font set."; continue; }
            foreach (UiTextRole role in Enum.GetValues(typeof(UiTextRole)))
            {
                if (role == UiTextRole.Unassigned) continue;
                var matches = (profile.styles ?? Array.Empty<RoleStyle>()).Where(s => s != null && s.role == role).ToArray();
                if (matches.Length != 1) yield return profile.locale + ": exactly one style is required for " + role;
                else if (matches[0].minimum <= 0 || matches[0].maximum < matches[0].minimum
                    || matches[0].size < matches[0].minimum || matches[0].size > matches[0].maximum)
                    yield return profile.locale + ": invalid size range for " + role;
                if (profile.GetFont(role) == null) yield return profile.locale + ": missing font for " + role;
            }
            if (profile.compactMinimum <= 0 || profile.compactLabelMaximum < profile.compactMinimum
                || profile.compactControlMaximum < profile.compactMinimum)
                yield return profile.locale + ": invalid compact size limits.";
        }
        if (catalog == null) { yield return "The language catalog is missing."; yield break; }
        foreach (var language in catalog.Languages)
        {
            if (language.State == ProjectSLanguageState.Released && !codes.Contains(language.Code))
                yield return "Released language has no approved typography profile: " + language.Code;
            if (language.State == ProjectSLanguageState.Released && language.RightToLeft)
                yield return language.Code + ": release requires a validated RTL shaping/layout adapter; the current UI renderer is LTR.";
        }
    }
    public static bool IsNumeric(UiTextRole role) => role is UiTextRole.Numeric or UiTextRole.Timer or UiTextRole.CombatNumeric;
    public Font GetUnityFont(string locale, Font fallback, UiTextRole role = UiTextRole.Body)
    {
        var catalog = ProjectSLanguageCatalog.Load();
        string display = catalog?.GetReleasedCode(locale)
            ?? catalog?.ResolveDisplayLanguage(locale)?.Code ?? catalog?.DefaultLanguageCode ?? "en";
        return GetFont(role, display)?.sourceFontFile ?? fallback;
    }

    public RoleStyle GetKoreanStyle(UiTextRole role)
    {
        return GetStyle(role, "ko");
    }

    public RoleStyle GetStyle(UiTextRole role, string locale)
    {
        return GetStyleForProfile(role, GetProfile(locale));
    }

    internal RoleStyle GetStyleForProfile(UiTextRole role, LocaleProfile profile)
    {
        foreach (var style in profile.styles) if (style.role == role) return style;
        throw new InvalidOperationException(profile.locale + ": missing typography role " + role);
    }

    public Material GetMaterial(TMP_FontAsset font, UiTextRole role, string locale = null, UiTextSurface surface = UiTextSurface.Default)
    {
        if (font == null || font.material == null) return null;
        return GetMaterialForProfile(font, role, GetProfile(locale), surface);
    }

    // UiTextStyle has already resolved the locale. Reuse that profile rather
    // than resolving aliases and searching the catalog again for each label.
    internal Material GetMaterialForProfile(TMP_FontAsset font, UiTextRole role, LocaleProfile settings, UiTextSurface surface)
    {
        if (font == null || font.material == null) return null;
        string profile = settings.locale;
        var key = (font, role, profile, surface);
        if (materials.TryGetValue(key, out Material material) && material != null)
        {
            // Saving/reimporting a Dynamic font can replace its atlas object while
            // the locale material remains cached in the editor or an open view.
            if (material.GetTexture(ShaderUtilities.ID_MainTex) != font.atlasTexture)
                material.SetTexture(ShaderUtilities.ID_MainTex, font.atlasTexture);
            return material;
        }

        material = new Material(font.material)
        {
            name = $"{font.name} · {role} · {profile} · {surface}",
            hideFlags = HideFlags.HideAndDontSave
        };
        material.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
        material.SetFloat(ShaderUtilities.ID_FaceDilate, 0f);
        material.SetColor(ShaderUtilities.ID_OutlineColor, settings.outlineColor);
        float outline = surface == UiTextSurface.Light ? 0f : GetStyleForProfile(role, settings).outline;
        material.SetFloat(ShaderUtilities.ID_OutlineWidth, outline);
        // The mobile SDF shader compiles outlines as a keyword variant; a width alone
        // changes padding but otherwise leaves English/Japanese glyphs without an outline.
        if (settings.outlineKeyword && outline > 0) material.EnableKeyword("OUTLINE_ON");
        else if (settings.outlineKeyword) material.DisableKeyword("OUTLINE_ON");
        // TMP centers the outline on the contour. Offset it outward to preserve the source face weight.
        if (surface != UiTextSurface.Light)
            material.SetFloat(ShaderUtilities.ID_FaceDilate, outline);
        material.DisableKeyword("UNDERLAY_ON");
        material.DisableKeyword("UNDERLAY_INNER");
        materials[key] = material;
        return material;
    }

    void OnDisable()
    {
        foreach (Material material in materials.Values)
        {
            if (material == null) continue;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
        materials.Clear();
    }
}
