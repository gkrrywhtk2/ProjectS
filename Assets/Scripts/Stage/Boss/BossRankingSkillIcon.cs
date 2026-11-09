using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A read-only copy of the skill page's Frame artwork, bound to a recorded run.</summary>
public sealed class BossRankingSkillIcon : MonoBehaviour
{
    public Image icon;
    public Image border;
    public TMP_Text levelLabel;
    int recordedLevel;
    bool hasRecord;

    public void Bind(BossRecordSkill record, SkillDefinitionSO definition)
    {
        hasRecord = record != null;
        recordedLevel = record?.level ?? 0;
        icon.sprite = hasRecord && definition != null ? definition.Icon : null;
        icon.enabled = icon.sprite != null;
        icon.color = Color.white;
        icon.type = Image.Type.Simple;
        icon.preserveAspect = true;
        border.color = definition != null ? definition.IconColor : Color.white;
        if (border.color.a <= 0f) border.color = Color.white;
        RefreshLocale();
        gameObject.SetActive(hasRecord);
    }

    public void RefreshLocale()
    {
        levelLabel.text = hasRecord
            ? PublicProfileLocalization.Get("profile.skillLevel", "Lv.{0}", recordedLevel)
            : string.Empty;
    }
}
