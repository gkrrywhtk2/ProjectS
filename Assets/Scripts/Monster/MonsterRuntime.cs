using UnityEngine;

public class MonsterRuntime : MonoBehaviour
{
    [SerializeField] private Monster_Health monsterHealth;
    [SerializeField] private MonsterVisual monsterVisual;
    [SerializeField] private MonsterMovement monsterMovement;
    [SerializeField] private MonsterAttack monsterAttack;
    [SerializeField] private MonsterHealthBarPresenter healthBarPresenter;

    public MonsterData MonsterData { get; private set; }

    private void Awake()
    {
        CacheReferences();
    }

    public void Initialize(MonsterSpawnRuntimeStats runtimeStats)
    {
        if (!runtimeStats.IsValid)
        {
            return;
        }

        CacheReferences();

        MonsterData monsterData = runtimeStats.MonsterData;
        MonsterData = monsterData;
        transform.localScale = monsterData.MonsterScale;

        if (monsterHealth != null)
        {
            monsterHealth.Initialize(monsterData, runtimeStats.MaxHealth, true, runtimeStats.SplitDepth);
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

        InitializeHealthBar(monsterData);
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

        if (healthBarPresenter == null)
        {
            healthBarPresenter = GetComponentInChildren<MonsterHealthBarPresenter>(true);
        }
    }

    private void InitializeHealthBar(MonsterData monsterData)
    {
        if (monsterData == null || monsterData.MonsterHealthBarType == MonsterData.HealthBarType.None)
        {
            if (healthBarPresenter != null)
            {
                healthBarPresenter.Initialize(monsterData, monsterHealth, monsterVisual);
            }

            return;
        }

        if (healthBarPresenter == null)
        {
            healthBarPresenter = gameObject.AddComponent<MonsterHealthBarPresenter>();
        }

        healthBarPresenter.Initialize(monsterData, monsterHealth, monsterVisual);
    }

    private void OnValidate()
    {
        CacheReferences();
    }
}
