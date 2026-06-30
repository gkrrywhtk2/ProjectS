using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "MonsterData", menuName = "ProjectS/Monster/Monster Data")]
public class MonsterData : ScriptableObject
{
    public enum MoveSpeedGrade
    {
        Low,
        Middle,
        High
    }

    public enum AttackPowerGrade
    {
        Low,
        Middle,
        High
    }

    public enum AttackSpeedGrade
    {
        Low,
        Middle,
        High
    }

    [Header("Profile")]
    [SerializeField] private string monsterName;
    [SerializeField] private Sprite profileImage;

    [Header("Stats")]
    [SerializeField] private float maxHealth = 10f;
    [SerializeField] private float expReward = 1f;
    [FormerlySerializedAs("movespeed")]
    [SerializeField] private MoveSpeedGrade moveSpeedGrade = MoveSpeedGrade.Middle;
    [SerializeField] private AttackPowerGrade attackPowerGrade = AttackPowerGrade.Middle;
    [SerializeField] private AttackSpeedGrade attackSpeedGrade = AttackSpeedGrade.Middle;

    [Header("Visual")]
    [SerializeField] private Vector3 monsterScale = Vector3.one;
    [SerializeField] private RuntimeAnimatorController animatorController;

    [Header("Death Effect")]
    [SerializeField] private GameObject deadEffectPrefab;
    [SerializeField] private Vector3 deadEffectScale = Vector3.one;

    [Header("Traits")]
    [SerializeField] private List<MonsterTraitSO> traits = new();

    public string MonsterName => monsterName;
    public Sprite ProfileImage => profileImage;
    public float MaxHealth => maxHealth;
    public float ExpReward => expReward;
    public MoveSpeedGrade MoveSpeed => moveSpeedGrade;
    public float MoveSpeedValue => MonsterStatValueTable.GetMoveSpeed(moveSpeedGrade);
    public AttackPowerGrade AttackPower => attackPowerGrade;
    public float AttackPowerValue => MonsterStatValueTable.GetAttackPower(attackPowerGrade);
    public AttackSpeedGrade AttackSpeed => attackSpeedGrade;
    public float AttackSpeedValue => MonsterStatValueTable.GetAttackSpeed(attackSpeedGrade);
    public Vector3 MonsterScale => monsterScale;
    public RuntimeAnimatorController AnimatorController => animatorController;
    public GameObject DeadEffectPrefab => deadEffectPrefab;
    public Vector3 DeadEffectScale => deadEffectScale;
    public IReadOnlyList<MonsterTraitSO> Traits => traits;

    private void OnValidate()
    {
        maxHealth = Mathf.Max(0f, maxHealth);
        expReward = Mathf.Max(0f, expReward);
        monsterScale.x = Mathf.Max(0.01f, monsterScale.x);
        monsterScale.y = Mathf.Max(0.01f, monsterScale.y);
        monsterScale.z = Mathf.Max(0.01f, monsterScale.z);
    }
}
