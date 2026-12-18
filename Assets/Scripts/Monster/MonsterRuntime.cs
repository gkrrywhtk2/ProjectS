using UnityEngine;
using UnityEngine.Pool;

public class MonsterRuntime : MonoBehaviour
{
    [SerializeField] private Monster_Health monsterHealth;
    [SerializeField] private MonsterVisual monsterVisual;
    [SerializeField] private MonsterMovement monsterMovement;
    [SerializeField] private MonsterAttack monsterAttack;
    [SerializeField] private MonsterHealthBarPresenter healthBarPresenter;
    [SerializeField] private MonsterStatusEffectProfile statusEffectProfile;

    public MonsterData MonsterData { get; private set; }

    private void Awake()
    {
        CacheReferences();
    }

    public void Initialize(MonsterSpawnRuntimeStats runtimeStats)
    {
        InitializeFromRoot(runtimeStats, gameObject);
    }

    internal void InitializeFromRoot(MonsterSpawnRuntimeStats runtimeStats, GameObject spawnRoot)
    {
        if (!runtimeStats.IsValid)
        {
            return;
        }

        CacheReferences();
        ResetTraitRuntimes(spawnRoot);

        MonsterData monsterData = runtimeStats.MonsterData;
        MonsterData = monsterData;
        transform.localScale = monsterData.MonsterScale;

        if (monsterHealth != null)
        {
            monsterHealth.Initialize(monsterData, runtimeStats.MaxHealth, true, runtimeStats.SplitDepth, runtimeStats.Training);
        }

        if (statusEffectProfile != null)
        {
            statusEffectProfile.ApplyRulesFromMonsterData(monsterData);
        }

        if (monsterVisual != null)
        {
            monsterVisual.SetAnimatorController(monsterData.AnimatorController);
        }

        if (monsterMovement != null)
        {
            monsterMovement.SetMonsterData(monsterData);
            if (runtimeStats.Training != null) monsterMovement.SetRuntimeMoveSpeed(runtimeStats.Training.Speed);
        }

        if (monsterAttack != null)
        {
            monsterAttack.SetMonsterData(monsterData);
            if (runtimeStats.Training != null) monsterAttack.SetRuntimeAttackPower(runtimeStats.Training.Attack);
        }

        InitializeHealthBar(monsterData);
        ApplySpawnTraits(runtimeStats);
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

        if (statusEffectProfile == null)
        {
            statusEffectProfile = GetComponentInChildren<MonsterStatusEffectProfile>(true);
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

    private void ApplySpawnTraits(MonsterSpawnRuntimeStats runtimeStats)
    {
        MonsterData monsterData = runtimeStats.MonsterData;
        var traits = monsterData?.Traits;
        if (traits == null || traits.Count == 0 || runtimeStats.Training != null)
        {
            return;
        }

        MonsterSpawnContext context = new(
            gameObject,
            monsterData,
            monsterHealth,
            monsterMovement,
            monsterAttack,
            runtimeStats);
        for (int i = 0; i < traits.Count; i++)
        {
            MonsterTraitSO trait = traits[i];
            if (trait == null)
            {
                continue;
            }

            trait.OnSpawn(context);
        }
    }

    internal static void ResetTraitRuntimes(GameObject spawnRoot)
    {
        // Traits can be added at runtime or live outside a nested MonsterRuntime.
        using var lease = ListPool<MonoBehaviour>.Get(out var behaviours);
        spawnRoot.GetComponentsInChildren(true, behaviours);
        foreach (MonoBehaviour behaviour in behaviours)
        {
            if (behaviour is IMonsterTraitRuntime traitRuntime)
            {
                traitRuntime.ResetTraitRuntime();
            }
        }
    }

    private void OnValidate()
    {
        CacheReferences();
    }
}
