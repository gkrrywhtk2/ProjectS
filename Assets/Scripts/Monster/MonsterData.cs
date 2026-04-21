using UnityEngine;

[CreateAssetMenu(fileName = "MonsterData", menuName = "ProjectS/Monster/Monster Data")]
public class MonsterData : ScriptableObject
{
    [Header("Stats")]
    [SerializeField] private float maxHealth = 10f;

    [Header("Visual")]
    [SerializeField] private RuntimeAnimatorController animatorController;

    [Header("Death Effect")]
    [SerializeField] private GameObject deadEffectPrefab;
    [SerializeField] private Vector3 deadEffectScale = Vector3.one;

    public float MaxHealth => maxHealth;
    public RuntimeAnimatorController AnimatorController => animatorController;
    public GameObject DeadEffectPrefab => deadEffectPrefab;
    public Vector3 DeadEffectScale => deadEffectScale;
}
