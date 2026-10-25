using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Read-only record data drawn with the game's existing in-game skill frame.</summary>
public sealed class PublicProfileRecordSkillView : MonoBehaviour
{
    public RectTransform frame;
    public Image background, border, icon;
    public TMP_Text nameLabel, levelLabel;

    public void Bind(BossRecordSkill record, SkillDefinitionSO definition)
    {
        gameObject.SetActive(record != null);
        if (record == null) return;

        icon.sprite = definition != null ? definition.Icon : null;
        icon.enabled = icon.sprite != null;
        icon.type = Image.Type.Simple;
        icon.preserveAspect = true;
        Color color = definition != null ? definition.IconColor : Color.white;
        if (color.a <= 0f) color = Color.white;
        background.color = border.color = color;
        string unknown = PublicProfileLocalization.Get("profile.unknownSkill", "Unknown skill");
        TraitLocalizationEntry entry = definition != null ? definition.DisplayName : default;
        nameLabel.text = !string.IsNullOrEmpty(entry.TableKey) && !string.IsNullOrEmpty(entry.Key)
            ? PublicProfileLocalization.FromTable(entry.TableKey, entry.Key, unknown) : unknown;
        nameLabel.richText = false;
        levelLabel.text = PublicProfileLocalization.Get("profile.skillLevel", "Lv.{0}", record.level);
    }

    public void FitFrame(float cellWidth)
    {
        float size = Mathf.Min(128f, Mathf.Max(1f, cellWidth - 8f));
        frame.sizeDelta = Vector2.one * size;
        frame.anchoredPosition = new Vector2(0f, -size * 0.5f);
    }
}
