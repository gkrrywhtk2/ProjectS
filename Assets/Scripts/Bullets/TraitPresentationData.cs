using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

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
    [FormerlySerializedAs("iconId")]
    [SerializeField] Sprite icon;
    [FormerlySerializedAs("iocn_Color")]
    [SerializeField] Color iconColor;
    [SerializeField] TraitPresentationType presentationType;
    [SerializeField] TraitLocalizationEntry title;
    [SerializeField] TraitLocalizationEntry description;
    [SerializeField] string highlightValue;
    [SerializeField] bool isUnlockLevel;

    public Sprite Icon => icon;
    public Color IconColor => iconColor;
    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
    public bool IsUnlockLevel => isUnlockLevel;
}
