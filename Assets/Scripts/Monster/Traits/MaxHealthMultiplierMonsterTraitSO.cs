using UnityEngine;

[CreateAssetMenu(
    fileName = "MaxHealthMultiplierMonsterTrait",
    menuName = "ProjectS/Monster/Traits/Max Health Multiplier")]
public class MaxHealthMultiplierMonsterTraitSO : MonsterTraitSO
{
    [SerializeField, Min(0f)] private float maxHealthMultiplier = 2f;

    public float MaxHealthMultiplier => Mathf.Max(0f, maxHealthMultiplier);

    public override float ModifyMaxHealth(MonsterData monsterData, float currentMaxHealth)
    {
        return Mathf.Max(0f, currentMaxHealth * MaxHealthMultiplier);
    }

    private void OnValidate()
    {
        maxHealthMultiplier = Mathf.Max(0f, maxHealthMultiplier);
    }
}
