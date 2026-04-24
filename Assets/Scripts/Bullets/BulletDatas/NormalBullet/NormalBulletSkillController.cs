using System.Collections.Generic;
using UnityEngine;

public class NormalBulletSkillController : MonoBehaviour, IBulletSkillController
{
    static readonly int AttackTriggerHash = Animator.StringToHash("Attack");
    const int BulletSpawnDelayFrames = 5;

    struct PendingBulletSpawn
    {
        public DamageContext DamageContext { get; }
        public BulletRuntimeData RuntimeData { get; }
        public Vector2 Direction { get; }
        public GameObject ImpactEffectPrefab { get; }
        public int TargetFrame { get; }

        public PendingBulletSpawn(
            DamageContext damageContext,
            BulletRuntimeData runtimeData,
            Vector2 direction,
            GameObject impactEffectPrefab,
            int targetFrame)
        {
            DamageContext = damageContext;
            RuntimeData = runtimeData;
            Direction = direction;
            ImpactEffectPrefab = impactEffectPrefab;
            TargetFrame = targetFrame;
        }
    }

    [SerializeField] BulletData bulletData;
    [SerializeField] BulletsPolling bulletsPolling;
    [SerializeField] Transform muzzle;
    [SerializeField] Transform ownerRoot;
    [SerializeField] Animator attackAnimator;
    [SerializeField] HeroFinalStatus heroFinalStatus;
    [SerializeField] NormalBulletUpgradeManager normalBulletUpgradeManager;
    [SerializeField] GameObject impactEffectPrefab;

    [Header("Runtime Tuning")]
    [SerializeField] NormalBulletRuntimeStats runtimeStats;
    [SerializeField] float projectileSpeed;
    [SerializeField] float projectileLifeTime;
    [SerializeField] int projectilePenetration = 1;
    [SerializeField] int projectileCount = 1;
    [SerializeField] float attackPowerMultiplier = 1f;
    [SerializeField] float attackSpeedMultiplier = 1f;
    [SerializeField] float spreadAngleStep = 12f;

    readonly Queue<PendingBulletSpawn> pendingBulletSpawns = new();

    float nextFireTime;
    bool isSkillEnabled;

    public BulletData BulletData => bulletData;

    void Awake()
    {
        CacheReferences();
        RefreshRuntimeValues();
    }

    void Reset()
    {
        CacheReferences();
        RefreshRuntimeValues();
    }

    void OnValidate()
    {
        CacheReferences();
        RefreshRuntimeValues();
    }

    void Update()
    {
        ProcessPendingBulletSpawns();

        if (!isSkillEnabled || bulletData == null || bulletsPolling == null)
        {
            return;
        }

        RefreshRuntimeValues();

        float currentTime = Time.time;
        if (currentTime < nextFireTime)
        {
            return;
        }

        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;
        DamageContext damageContext = DamageCalculator.Build(
            heroFinalStatus,
            bulletData,
            bulletOwnerRoot,
            attackPowerMultiplier);
        Vector2 baseDirection = muzzle != null ? muzzle.up : transform.up;
        BulletRuntimeData runtimeData = BulletRuntimeData.Create(
            projectileSpeed,
            projectileLifeTime,
            projectilePenetration);

        for (int projectileIndex = 0; projectileIndex < projectileCount; projectileIndex++)
        {
            Vector2 spreadDirection = GetSpreadDirection(baseDirection, projectileIndex, projectileCount);
            pendingBulletSpawns.Enqueue(new PendingBulletSpawn(
                damageContext,
                runtimeData,
                spreadDirection,
                impactEffectPrefab,
                Time.frameCount + BulletSpawnDelayFrames));
        }

        ScheduleNextFire(currentTime);
        attackAnimator?.SetTrigger(AttackTriggerHash);
    }

    public void SetSkillEnabled(bool enabled)
    {
        isSkillEnabled = enabled;

        if (enabled)
        {
            RefreshRuntimeValues();
            nextFireTime = Time.time;
        }
    }

    public void RefreshRuntimeValues()
    {
        runtimeStats = normalBulletUpgradeManager != null
            ? normalBulletUpgradeManager.GetRuntimeStats()
            : NormalBulletRuntimeStats.CreateFromBulletData(bulletData);

        projectileSpeed = runtimeStats.ProjectileSpeed;
        projectileLifeTime = runtimeStats.ProjectileLifeTime;
        projectilePenetration = runtimeStats.ProjectilePenetration;
        projectileCount = runtimeStats.ProjectileCount;
        attackPowerMultiplier = runtimeStats.AttackPowerMultiplier;
        attackSpeedMultiplier = runtimeStats.AttackSpeedMultiplier;
    }

    void ProcessPendingBulletSpawns()
    {
        if (pendingBulletSpawns.Count == 0 || bulletsPolling == null)
        {
            return;
        }

        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;

        while (pendingBulletSpawns.Count > 0 && pendingBulletSpawns.Peek().TargetFrame <= Time.frameCount)
        {
            PendingBulletSpawn pendingSpawn = pendingBulletSpawns.Dequeue();
            IPoolableBullet spawnedBullet = bulletsPolling.Spawn(
                bulletData,
                pendingSpawn.DamageContext,
                fireTransform.position,
                pendingSpawn.Direction,
                bulletOwnerRoot,
                pendingSpawn.RuntimeData);

            if (spawnedBullet is NormalBullet normalBullet)
            {
                normalBullet.SetImpactEffectPrefab(pendingSpawn.ImpactEffectPrefab);
            }
        }
    }

    void ScheduleNextFire(float currentTime)
    {
        float interval = bulletData != null ? Mathf.Max(0.01f, bulletData.FireInterval) : 0.01f;
        float heroAttackSpeedMultiplier = heroFinalStatus != null ? heroFinalStatus.AttackSpeedMultiplier : 1f;
        float totalAttackSpeedMultiplier = Mathf.Max(0.01f, heroAttackSpeedMultiplier * attackSpeedMultiplier);
        nextFireTime = currentTime + (interval / totalAttackSpeedMultiplier);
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

        if (attackAnimator == null)
        {
            Transform animatorRoot = ownerRoot != null ? ownerRoot : transform.root;
            attackAnimator = animatorRoot != null ? animatorRoot.GetComponentInChildren<Animator>() : null;
        }

        if (normalBulletUpgradeManager == null)
        {
            normalBulletUpgradeManager = GetComponentInParent<NormalBulletUpgradeManager>();
        }

        if (normalBulletUpgradeManager == null)
        {
            normalBulletUpgradeManager = FindFirstObjectByType<NormalBulletUpgradeManager>();
        }
    }
}
