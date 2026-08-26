using UnityEngine;

[CreateAssetMenu(
    fileName = "AttackBlockCountMonsterTrait",
    menuName = "ProjectS/Monster/Traits/Attack Block Count")]
public class AttackBlockCountMonsterTraitSO : MonsterTraitSO
{
    [SerializeField, Min(0)] private int blockCount = 1;

    public int BlockCount => Mathf.Max(0, blockCount);

    public override void OnSpawn(MonsterSpawnContext context)
    {
        if (context.RootObject == null || context.MonsterHealth == null)
        {
            return;
        }

        AttackBlockCountMonsterTraitRuntime runtime =
            context.MonsterHealth.GetComponent<AttackBlockCountMonsterTraitRuntime>();
        if (runtime == null)
        {
            runtime = context.MonsterHealth.gameObject.AddComponent<AttackBlockCountMonsterTraitRuntime>();
        }

        runtime.Initialize(BlockCount);
    }

    public override int ModifyIncomingDamage(
        Monster_Health monster,
        DamageContext damageContext,
        int currentDamage)
    {
        if (monster == null || currentDamage <= 0)
        {
            return currentDamage;
        }

        AttackBlockCountMonsterTraitRuntime runtime =
            monster.GetComponent<AttackBlockCountMonsterTraitRuntime>();
        if (runtime == null || !runtime.TryConsumeBlock())
        {
            return currentDamage;
        }

        return 0;
    }

    private void OnValidate()
    {
        blockCount = Mathf.Max(0, blockCount);
    }
}
