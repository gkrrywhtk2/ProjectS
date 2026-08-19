using UnityEngine;

[CreateAssetMenu(
    fileName = "PeriodicChanceSpeedBoostMonsterTrait",
    menuName = "ProjectS/Monster/Traits/Periodic Chance Speed Boost")]
public class PeriodicChanceSpeedBoostMonsterTraitSO : MonsterTraitSO
{
    [SerializeField, Min(0.01f)] private float checkIntervalSeconds = 3f;
    [SerializeField, Range(0f, 1f)] private float triggerChance = 0.5f;
    [SerializeField, Min(0.01f)] private float boostDurationSeconds = 1f;
    [SerializeField, Min(0f)] private float speedMultiplier = 2f;

    public float CheckIntervalSeconds => Mathf.Max(0.01f, checkIntervalSeconds);
    public float TriggerChance => Mathf.Clamp01(triggerChance);
    public float BoostDurationSeconds => Mathf.Max(0.01f, boostDurationSeconds);
    public float SpeedMultiplier => Mathf.Max(0f, speedMultiplier);

    public override void OnSpawn(MonsterSpawnContext context)
    {
        if (context.RootObject == null || context.MonsterMovement == null)
        {
            return;
        }

        PeriodicChanceSpeedBoostMonsterTraitRuntime runtime =
            context.RootObject.GetComponent<PeriodicChanceSpeedBoostMonsterTraitRuntime>();
        if (runtime == null)
        {
            runtime = context.RootObject.AddComponent<PeriodicChanceSpeedBoostMonsterTraitRuntime>();
        }

        runtime.Initialize(
            context.MonsterHealth,
            context.MonsterMovement,
            CheckIntervalSeconds,
            TriggerChance,
            BoostDurationSeconds,
            SpeedMultiplier);
    }

    private void OnValidate()
    {
        checkIntervalSeconds = Mathf.Max(0.01f, checkIntervalSeconds);
        triggerChance = Mathf.Clamp01(triggerChance);
        boostDurationSeconds = Mathf.Max(0.01f, boostDurationSeconds);
        speedMultiplier = Mathf.Max(0f, speedMultiplier);
    }
}
