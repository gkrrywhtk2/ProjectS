using System;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public struct SkillAcquirePresentationData
{
    [SerializeField] private TraitPresentationType presentationType;
    [SerializeField] private TraitLocalizationEntry title;
    [SerializeField] private TraitLocalizationEntry description;
    [SerializeField] private string highlightValue;

    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
}

[CreateAssetMenu(
    fileName = "SkillDefinition",
    menuName = "Skill/Skill Definition")]
public class SkillDefinitionSO : ScriptableObject
{
    [Header("Identity")]
    [SerializeField, Min(0)] private int skillId;
    [FormerlySerializedAs("iconId")]
    [SerializeField] private Sprite icon;
    [FormerlySerializedAs("icon_Color")]
    [SerializeField] private Color iconColor;
    [SerializeField] private TraitLocalizationEntry displayName;

    [Header("Acquire")]
    [SerializeField] private SkillAcquirePresentationData acquirePresentation;

    public int SkillId => skillId;
    public Sprite Icon => icon;
    public Color IconColor => iconColor;
    public TraitLocalizationEntry DisplayName => displayName;
    public SkillAcquirePresentationData AcquirePresentation => acquirePresentation;

    void OnValidate()
    {
        skillId = Mathf.Max(0, skillId);
    }
}
