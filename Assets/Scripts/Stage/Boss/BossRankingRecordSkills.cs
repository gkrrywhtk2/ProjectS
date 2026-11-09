using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

/// <summary>Five reusable slots belonging to a ranking row. Never reads the viewer's skill progress.</summary>
public sealed class BossRankingRecordSkills : MonoBehaviour
{
    public const int MaximumSkills = 5;
    public BossRankingSkillIcon[] slots;
    public TMP_Text unavailableLabel;
    public TMP_Text scoreLabel;
    long score;
    bool bound, available;

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        RefreshLocale();
    }

    void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    void OnLocaleChanged(Locale locale) => RefreshLocale();

    public void Bind(BossRankingEntry entry, IReadOnlyDictionary<int, SkillDefinitionSO> definitions)
    {
        bound = true;
        score = entry.score;
        BossRecordLoadout record = entry.recordLoadout;
        available = IsValid(record);
        for (int index = 0; index < slots.Length; index++)
        {
            BossRecordSkill skill = available && index < record.skills.Length ? record.skills[index] : null;
            SkillDefinitionSO definition = null;
            if (skill != null) definitions.TryGetValue(skill.skillId, out definition);
            slots[index].Bind(skill, definition);
        }
        unavailableLabel.gameObject.SetActive(!available);
        RefreshLocale();
    }

    public void RefreshLocale()
    {
        if (!bound) return;
        scoreLabel.text = score.ToString("N0", ProjectSLocalization.CultureFor());
        unavailableLabel.text = PublicProfileLocalization.Get("profile.recordMissingShort", "No data");
        foreach (var slot in slots) slot.RefreshLocale();
    }

    static bool IsValid(BossRecordLoadout record)
    {
        if (record == null || record.schemaVersion != 1 || string.IsNullOrEmpty(record.heroId)
            || record.heroLevel < 1 || record.heroLevel > 1000 || record.skills == null
            || record.skills.Length < 1 || record.skills.Length > MaximumSkills) return false;
        for (int i = 0; i < record.skills.Length; i++)
        {
            BossRecordSkill skill = record.skills[i];
            if (skill == null || skill.skillId < 0 || skill.level < 0 || skill.level > 20) return false;
            for (int j = 0; j < i; j++)
                if (record.skills[j].skillId == skill.skillId) return false;
        }
        return true;
    }
}
