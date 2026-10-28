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
    Numeric
}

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
    }

    public FontSet english = new();
    public FontSet korean = new();
    public FontSet japanese = new();
    public Color outlineColor = new Color32(13, 30, 48, 255);

    static UiTypographyTheme current;
    readonly Dictionary<(TMP_FontAsset, UiTextRole), Material> materials = new();

    public static UiTypographyTheme Current => current != null
        ? current : current = Resources.Load<UiTypographyTheme>(ResourcePath);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCurrent() => current = null;

    public TMP_FontAsset GetFont(UiTextRole role, string locale)
    {
        if (role is UiTextRole.Numeric or UiTextRole.Unassigned) return null;
        FontSet set = locale != null && locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? korean
            : locale != null && locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? japanese : english;
        if (role == UiTextRole.Action && set == japanese) return set.label;
        return role is UiTextRole.Title or UiTextRole.SectionTitle or UiTextRole.Action ? set.title
            : role == UiTextRole.Label ? set.label : set.body;
    }

    public Material GetMaterial(TMP_FontAsset font, UiTextRole role)
    {
        if (font == null || font.material == null) return null;
        var key = (font, role);
        if (materials.TryGetValue(key, out Material material) && material != null) return material;

        material = new Material(font.material)
        {
            name = $"{font.name} · {role}",
            hideFlags = HideFlags.HideAndDontSave
        };
        material.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
        material.SetFloat(ShaderUtilities.ID_FaceDilate, 0f);
        material.SetColor(ShaderUtilities.ID_OutlineColor, outlineColor);
        material.SetFloat(ShaderUtilities.ID_OutlineWidth, role == UiTextRole.Title ? 0.13f
            : role == UiTextRole.Action ? 0.1f : role == UiTextRole.SectionTitle ? 0.08f
            : role == UiTextRole.Label ? 0.04f : 0f);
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
