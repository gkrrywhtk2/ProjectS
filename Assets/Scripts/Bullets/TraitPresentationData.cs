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

[Serializable]
public struct TraitLocalizationEntry
{
    [SerializeField] string key;
    [SerializeField] List<string> arguments;

    public string Key => key;
    public IReadOnlyList<string> Arguments => arguments;
}

[Serializable]
public struct TraitPresentationData
{
    [SerializeField] string iconId;
    [SerializeField] TraitPresentationType presentationType;
    [SerializeField] TraitLocalizationEntry title;
    [SerializeField] TraitLocalizationEntry description;
    [SerializeField] string highlightValue;
    [SerializeField] bool isUnlockLevel;

    public string IconId => iconId;
    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
    public bool IsUnlockLevel => isUnlockLevel;
}
