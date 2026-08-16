using UnityEngine;

public enum BoxSkinUnlockConditionType
{
    None = 0,
    StageClear = 1,
    BoxLevel = 2
}

[CreateAssetMenu(fileName = "BoxSkin", menuName = "Box/Box Skin")]
public class BoxSkinSO : ScriptableObject
{
    [SerializeField] private string skinId;
    [SerializeField] private Sprite skinSprite;

    [Header("Name Localization")]
    [SerializeField] private string skinNameTable;
    [SerializeField] private string skinNameKey;

    [Header("Unlock Text Localization")]
    [SerializeField] private string unlockTextTable;
    [SerializeField] private string unlockTextKey;

    [Header("Unlock Condition")]
    [SerializeField] private BoxSkinUnlockConditionType unlockConditionType = BoxSkinUnlockConditionType.StageClear;
    [SerializeField, Min(1)] private int requiredStageNumber = 1;
    [SerializeField, Min(1)] private int requiredStageLevel = 2;
    [SerializeField, Range(BoxProgressManager.MinLevel, BoxProgressManager.MaxLevel)] private int requiredBoxLevel = 1;

    [Header("Presentation")]
    [SerializeField] private bool isDefaultSkin;
    [SerializeField] private int displayOrder;

    public string SkinId => skinId;
    public Sprite SkinSprite => skinSprite;
    public string SkinNameTable => skinNameTable;
    public string SkinNameKey => skinNameKey;
    public string UnlockTextTable => unlockTextTable;
    public string UnlockTextKey => unlockTextKey;
    public BoxSkinUnlockConditionType UnlockConditionType => unlockConditionType;
    public int RequiredStageNumber => Mathf.Max(1, requiredStageNumber);
    public int RequiredStageLevel => Mathf.Max(1, requiredStageLevel);
    public int RequiredBoxLevel => BoxProgressManager.ClampLevel(requiredBoxLevel);
    public bool IsDefaultSkin => isDefaultSkin;
    public int DisplayOrder => displayOrder;
}
