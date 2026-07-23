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
    Special = 1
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
    [SerializeField] bool isUnlockLevel;
    [SerializeField] TraitRank rank;

    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
    public bool IsUnlockLevel => isUnlockLevel;
    public TraitRank Rank => rank;
}
