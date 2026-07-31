using UnityEngine;

public class MonsterRuntime : MonoBehaviour
{
    [SerializeField] private Monster_Health monsterHealth;
    [SerializeField] private MonsterVisual monsterVisual;
    [SerializeField] private MonsterMovement monsterMovement;
    [SerializeField] private MonsterAttack monsterAttack;

    public MonsterData MonsterData { get; private set; }

    private void Awake()
    {
        CacheReferences();
    }

    public void Initialize(MonsterData monsterData, float baseHealthPlus)
    {
        if (monsterData == null)
        {
            return;
        }

        CacheReferences();

        MonsterData = monsterData;
        transform.localScale = monsterData.MonsterScale;

        if (monsterHealth != null)
        {
            monsterHealth.SetMonsterData(monsterData, true, baseHealthPlus);
        }

        if (monsterVisual != null)
        {
            monsterVisual.SetAnimatorController(monsterData.AnimatorController);
        }

        if (monsterMovement != null)
        {
            monsterMovement.SetMonsterData(monsterData);
        }

        if (monsterAttack != null)
        {
            monsterAttack.SetMonsterData(monsterData);
        }
    }

    private void CacheReferences()
    {
        if (monsterHealth == null)
        {
            monsterHealth = GetComponentInChildren<Monster_Health>(true);
        }

        if (monsterVisual == null)
        {
            monsterVisual = GetComponentInChildren<MonsterVisual>(true);
        }

        if (monsterMovement == null)
        {
            monsterMovement = GetComponentInChildren<MonsterMovement>(true);
        }

        if (monsterAttack == null)
        {
            monsterAttack = GetComponentInChildren<MonsterAttack>(true);
        }
    }

    private void OnValidate()
    {
        CacheReferences();
    }
}
