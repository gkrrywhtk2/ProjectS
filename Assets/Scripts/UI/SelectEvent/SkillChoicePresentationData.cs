using System;
using System.Collections.Generic;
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
    [SerializeField] private TraitHighlightValue[] highlightValues;
    [SerializeField] private string countText;
    [SerializeField] private TraitRank rank;

    public Sprite Icon => icon;
    public Color IconColor => iconColor;
    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
    public IReadOnlyList<TraitHighlightValue> HighlightValues => highlightValues;
    public string CountText => countText;
    public TraitRank Rank => rank;

    public SkillChoicePresentationData(
        Sprite icon,
        Color iconColor,
        TraitPresentationType presentationType,
        TraitLocalizationEntry title,
        TraitLocalizationEntry description,
        string highlightValue,
        IReadOnlyList<TraitHighlightValue> highlightValues,
        string countText,
        TraitRank rank)
    {
        this.icon = icon;
        this.iconColor = iconColor;
        this.presentationType = presentationType;
        this.title = title;
        this.description = description;
        this.highlightValue = highlightValue;
        this.highlightValues = CopyHighlightValues(highlightValues);
        this.countText = countText;
        this.rank = rank;
    }

    static TraitHighlightValue[] CopyHighlightValues(IReadOnlyList<TraitHighlightValue> source)
    {
        if (source == null || source.Count == 0)
        {
            return null;
        }

        TraitHighlightValue[] copy = new TraitHighlightValue[source.Count];
        for (int index = 0; index < source.Count; index++)
        {
            copy[index] = source[index];
        }

        return copy;
    }
}
