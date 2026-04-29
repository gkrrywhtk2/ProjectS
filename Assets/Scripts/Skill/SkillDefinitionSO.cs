using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(
    fileName = "SkillDefinition",
    menuName = "Skill/Skill Definition")]
public class SkillDefinitionSO : ScriptableObject
{
    [Header("Identity")]
    [SerializeField, Min(0)] private int skillId;
    [FormerlySerializedAs("iconId")]
    [SerializeField] private Sprite icon;
    [SerializeField] private Color icon_Color;
    [SerializeField] private TraitLocalizationEntry displayName;

    [Header("Acquire")]
    [SerializeField] private TraitPresentationData acquirePresentation;

    public int SkillId => skillId;
    public Sprite Icon => icon;
    public TraitLocalizationEntry DisplayName => displayName;
    public TraitPresentationData AcquirePresentation => acquirePresentation;

    void OnValidate()
    {
        skillId = Mathf.Max(0, skillId);
    }
}
