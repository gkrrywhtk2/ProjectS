using System;
using System.Collections.Generic;
using UnityEngine;

public enum TraitPresentationType
{
    StatIncrease,
    Unlock,
    Enhance,
    Special
}

public enum TraitRank
{
    Normal = 0,
    Rare = 1,
    Epic = 2,
    Legend = 3,
    Earn = 4
}

public enum TraitHighlightTone
{
    Positive = 0,
    Negative = 1,
    Neutral = 2
}

[Serializable]
public struct TraitHighlightValue
{
    [SerializeField] string value;
    [SerializeField] TraitHighlightTone tone;

    public string Value => value;
    public TraitHighlightTone Tone => tone;

    public TraitHighlightValue(string value, TraitHighlightTone tone)
    {
        this.value = value;
        this.tone = tone;
    }
}

[Serializable]
public struct TraitLocalizationEntry
{
    [SerializeField] string tableKey;
    [SerializeField] string key;
    [SerializeField] List<string> arguments;

    public string TableKey => tableKey;
    public string Key => key;
    public IReadOnlyList<string> Arguments => arguments;
}

[Serializable]
public struct TraitPresentationData
{
    [SerializeField] TraitPresentationType presentationType;
    [SerializeField] TraitLocalizationEntry title;
    [SerializeField] TraitLocalizationEntry description;
    [SerializeField] string highlightValue;
    [SerializeField] TraitHighlightValue[] highlightValues;
    [SerializeField] bool isUnlockLevel;
    [SerializeField] TraitRank rank;

    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
    public IReadOnlyList<TraitHighlightValue> HighlightValues => highlightValues;
    public bool IsUnlockLevel => isUnlockLevel;
    public TraitRank Rank => rank;
}
