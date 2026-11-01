using System;
using System.Collections.Generic;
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

    public FontSet english = new();
    public FontSet korean = new();
    public FontSet japanese = new();
    public Color outlineColor = new Color32(13, 30, 48, 255);
    public Color koreanOutlineColor = new Color32(21, 16, 24, 255);
    public Color koreanInkColor = new Color32(24, 32, 48, 255);
    public Color koreanGoldColor = new Color32(255, 204, 51, 255);
    public Color koreanSkillColor = new Color32(30, 216, 180, 255);
    public Color koreanWarningColor = new Color32(255, 114, 114, 255);
    public RoleStyle[] koreanStyles = {
        new(UiTextRole.Title, 60, 56, 68, .38f),
        new(UiTextRole.SectionTitle, 44, 40, 48, .28f),
        new(UiTextRole.Action, 44, 40, 48, .32f),
        new(UiTextRole.Body, 36, 34, 40, .20f),
        new(UiTextRole.Label, 32, 30, 36, .18f),
        new(UiTextRole.Numeric, 40, 32, 48, .24f),
        new(UiTextRole.Caption, 28, 26, 30, .08f, 1.35f),
        new(UiTextRole.Display, 80, 72, 96, .42f),
        new(UiTextRole.Timer, 64, 56, 68, .30f),
        new(UiTextRole.CombatNumeric, 40, 32, 60, .28f)
    };

    public RoleStyle[] englishStyles = {
        new(UiTextRole.Title, 64, 58, 72, .24f),
        new(UiTextRole.SectionTitle, 46, 40, 50, .20f),
        new(UiTextRole.Action, 46, 40, 50, .24f),
        new(UiTextRole.Body, 38, 34, 42, .14f),
        new(UiTextRole.Label, 34, 30, 38, .12f),
        new(UiTextRole.Numeric, 42, 32, 50, .18f),
        new(UiTextRole.Caption, 30, 26, 32, .05f, 1.35f),
        new(UiTextRole.Display, 86, 76, 102, .30f),
        new(UiTextRole.Timer, 48, 40, 68, .22f),
        new(UiTextRole.CombatNumeric, 42, 32, 64, .20f)
    };
    public RoleStyle[] japaneseStyles = {
        new(UiTextRole.Title, 60, 56, 68, .22f),
        new(UiTextRole.SectionTitle, 44, 40, 48, .18f),
        new(UiTextRole.Action, 44, 40, 48, .20f),
        new(UiTextRole.Body, 36, 34, 40, .12f),
        new(UiTextRole.Label, 32, 30, 36, .10f),
        new(UiTextRole.Numeric, 40, 32, 48, .16f),
        new(UiTextRole.Caption, 28, 26, 30, .04f, 1.35f),
        new(UiTextRole.Display, 80, 72, 96, .28f),
        new(UiTextRole.Timer, 44, 40, 68, .18f),
        new(UiTextRole.CombatNumeric, 40, 32, 60, .18f)
    };

    static UiTypographyTheme current;
    readonly Dictionary<(TMP_FontAsset, UiTextRole, string, UiTextSurface), Material> materials = new();

    public static UiTypographyTheme Current => current != null
        ? current : current = Resources.Load<UiTypographyTheme>(ResourcePath);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCurrent() => current = null;

    public TMP_FontAsset GetFont(UiTextRole role, string locale)
    {
        if (role == UiTextRole.Unassigned) return null;
        FontSet set = locale != null && locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? korean
            : locale != null && locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? japanese : english;
        if (role == UiTextRole.Action && set == japanese) return set.label;
        if (role == UiTextRole.Caption) return set.caption != null ? set.caption : set.body;
        if (!IsKorean(locale) && role is UiTextRole.Timer or UiTextRole.CombatNumeric) return set.title;
        if (IsNumeric(role)) return set.label;
        return role is UiTextRole.Title or UiTextRole.SectionTitle or UiTextRole.Action or UiTextRole.Display ? set.title
            : role == UiTextRole.Label ? set.label : set.body;
    }

    public static bool IsKorean(string locale) => locale != null && locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase);
    public static string ProfileCode(string locale) => IsKorean(locale) ? "ko"
        : locale != null && locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? "ja" : "en";
    public static bool IsNumeric(UiTextRole role) => role is UiTextRole.Numeric or UiTextRole.Timer or UiTextRole.CombatNumeric;
    public Font GetUnityFont(string locale, Font fallback, UiTextRole role = UiTextRole.Body)
        => GetFont(role, locale ?? "ko")?.sourceFontFile ?? fallback;

    public RoleStyle GetKoreanStyle(UiTextRole role)
    {
        foreach (RoleStyle style in koreanStyles) if (style.role == role) return style;
        return koreanStyles[0];
    }

    public RoleStyle GetStyle(UiTextRole role, string locale)
    {
        if (IsKorean(locale)) return GetKoreanStyle(role);
        var styles = ProfileCode(locale) == "ja" ? japaneseStyles : englishStyles;
        foreach (var style in styles) if (style.role == role) return style;
        return styles[0];
    }

    public Material GetMaterial(TMP_FontAsset font, UiTextRole role, string locale = null, UiTextSurface surface = UiTextSurface.Default)
    {
        if (font == null || font.material == null) return null;
        bool koreanLocale = IsKorean(locale);
        string profile = ProfileCode(locale);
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
        material.SetColor(ShaderUtilities.ID_OutlineColor, koreanOutlineColor);
        float outline = surface == UiTextSurface.Light ? 0f : GetStyle(role, locale).outline;
        material.SetFloat(ShaderUtilities.ID_OutlineWidth, outline);
        // The mobile SDF shader compiles outlines as a keyword variant; a width alone
        // changes padding but otherwise leaves English/Japanese glyphs without an outline.
        if (!koreanLocale && outline > 0) material.EnableKeyword("OUTLINE_ON");
        else if (!koreanLocale) material.DisableKeyword("OUTLINE_ON");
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
