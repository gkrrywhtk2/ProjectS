using UnityEngine;

public class NormalBulletRuntimeManager : MonoBehaviour, ISkillRuntimeManager
{
    [Header("Skill")]
    [SerializeField] private int skillId = 0;
    [SerializeField] private NormalBulletTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private BulletData bulletData;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;
    [SerializeField] private GameObject impactEffectPrefab;

    [Header("Base Stats")]
    [SerializeField] private float baseAttackPower = 10f;
    [SerializeField] private float baseCooldown = 1f;
    [SerializeField] private int baseFireCount = 1;
    [SerializeField] private float spreadAngleStep = 12f;

    [Header("Runtime Stats")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private int fireCountBonus;

    private float cooldownTimer;

    public int SkillId => skillId;
    public NormalBulletTraitDatabase TraitDatabase => traitDatabase;

    public float FinalAttackPower =>
        baseAttackPower * (1f + attackPowerBonusPercent / 100f);

    public float AttackPowerMultiplier =>
        1f + (attackPowerBonusPercent / 100f);

    public float FinalCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - cooldownReductionPercent / 100f));

    public int FinalFireCount =>
        Mathf.Max(1, baseFireCount + fireCountBonus);

    private void Update()
    {
        if (bulletData == null || bulletsPolling == null)
        {
            return;
        }

        cooldownTimer -= Time.deltaTime;

        if (cooldownTimer > 0f)
        {
            return;
        }

        Fire();
        cooldownTimer = FinalCooldown;
    }

    public void ApplyTraitEffect(int traitId, int level)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[NormalBulletRuntimeManager] Trait database is missing.", this);
            return;
        }

        NormalBulletTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);

        if (effect == null)
        {
            Debug.LogWarning(
                $"[NormalBulletRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        cooldownReductionPercent += effect.CooldownReductionPercent;
        fireCountBonus += effect.FireCountBonus;
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[NormalBulletRuntimeManager] Trait database is missing.", this);
            return false;
        }

        return traitDatabase.CanUpgradeTrait(skillTraitState, traitId, nextLevel);
    }

    public void ResetRuntimeValues()
    {
        attackPowerBonusPercent = 0f;
        cooldownReductionPercent = 0f;
        fireCountBonus = 0;
        cooldownTimer = 0f;
    }

    private void Fire()
    {
        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;
        Vector2 baseDirection = fireTransform.up;
        int fireCount = FinalFireCount;

        DamageContext damageContext = DamageCalculator.Build(
            heroFinalStatus,
            bulletData,
            bulletOwnerRoot,
            AttackPowerMultiplier);

        BulletRuntimeData runtimeData = BulletRuntimeData.Create(
            bulletData.Speed,
            bulletData.LifeTime,
            bulletData.Penetration);

        for (int projectileIndex = 0; projectileIndex < fireCount; projectileIndex++)
        {
            Vector2 spreadDirection = GetSpreadDirection(baseDirection, projectileIndex, fireCount);
            IPoolableBullet spawnedBullet = bulletsPolling.Spawn(
                bulletData,
                damageContext,
                fireTransform.position,
                spreadDirection,
                bulletOwnerRoot,
                runtimeData);

            if (spawnedBullet is NormalBullet normalBullet)
            {
                normalBullet.SetImpactEffectPrefab(impactEffectPrefab);
            }
        }
    }

    Vector2 GetSpreadDirection(Vector2 baseDirection, int projectileIndex, int totalProjectileCount)
    {
        if (totalProjectileCount <= 1)
        {
            return baseDirection.normalized;
        }

        float centerOffset = (totalProjectileCount - 1) * 0.5f;
        float angleOffset = (projectileIndex - centerOffset) * spreadAngleStep;
        return Rotate(baseDirection.normalized, angleOffset);
    }

    static Vector2 Rotate(Vector2 direction, float angleDegrees)
    {
        Quaternion rotation = Quaternion.Euler(0f, 0f, angleDegrees);
        return rotation * direction;
    }

    void Reset()
    {
        CacheReferences();
    }

    void OnValidate()
    {
        baseAttackPower = Mathf.Max(0f, baseAttackPower);
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        baseFireCount = Mathf.Max(1, baseFireCount);
        spreadAngleStep = Mathf.Max(0f, spreadAngleStep);
    }

    void CacheReferences()
    {
        if (bulletsPolling == null)
        {
            bulletsPolling = FindFirstObjectByType<BulletsPolling>();
        }

        if (heroFinalStatus == null)
        {
            heroFinalStatus = GetComponentInParent<HeroFinalStatus>();
        }

        if (heroFinalStatus == null)
        {
            heroFinalStatus = FindFirstObjectByType<HeroFinalStatus>();
        }
    }
}
