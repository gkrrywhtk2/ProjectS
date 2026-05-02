using System;
using UnityEngine;

[Serializable]
public struct SkillChoicePresentationData
{
    [SerializeField] private Sprite icon;
    [SerializeField] private Color iconColor;
    [SerializeField] private TraitPresentationType presentationType;
    [SerializeField] private TraitLocalizationEntry title;
    [SerializeField] private TraitLocalizationEntry description;
    [SerializeField] private string highlightValue;
    [SerializeField] private string countText;

    public Sprite Icon => icon;
    public Color IconColor => iconColor;
    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
    public string CountText => countText;

    public SkillChoicePresentationData(
        Sprite icon,
        Color iconColor,
        TraitPresentationType presentationType,
        TraitLocalizationEntry title,
        TraitLocalizationEntry description,
        string highlightValue,
        string countText)
    {
        this.icon = icon;
        this.iconColor = iconColor;
        this.presentationType = presentationType;
        this.title = title;
        this.description = description;
        this.highlightValue = highlightValue;
        this.countText = countText;
    }
}
