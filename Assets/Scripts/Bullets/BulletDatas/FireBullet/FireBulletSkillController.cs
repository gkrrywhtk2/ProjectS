using System.Collections.Generic;
using UnityEngine;

public class FireBulletSkillController : MonoBehaviour, IBulletSkillController
{
    static readonly int AttackTriggerHash = Animator.StringToHash("Attack");
    const int BulletSpawnDelayFrames = 5;

    struct PendingBulletSpawn
    {
        public DamageContext DamageContext { get; }
        public BulletRuntimeData RuntimeData { get; }
        public FireBulletBurnRuntimeData BurnRuntimeData { get; }
        public FireBulletShockWaveRuntimeData ShockWaveRuntimeData { get; }
        public int TargetFrame { get; }

        public PendingBulletSpawn(
            DamageContext damageContext,
            BulletRuntimeData runtimeData,
            FireBulletBurnRuntimeData burnRuntimeData,
            FireBulletShockWaveRuntimeData shockWaveRuntimeData,
            int targetFrame)
        {
            DamageContext = damageContext;
            RuntimeData = runtimeData;
            BurnRuntimeData = burnRuntimeData;
            ShockWaveRuntimeData = shockWaveRuntimeData;
            TargetFrame = targetFrame;
        }
    }

    [Header("References")]
    [SerializeField] BulletData bulletData;
    [SerializeField] BulletsPolling bulletsPolling;
    [SerializeField] Transform muzzle;
    [SerializeField] Transform ownerRoot;
    [SerializeField] Animator attackAnimator;
    [SerializeField] HeroFinalStatus heroFinalStatus;
    [SerializeField] FireBulletUpgradeManager fireBulletUpgradeManager;
    [SerializeField] GameObject fireBulletShockWavePrefab;

    [Header("Base Burn Settings")]
    [SerializeField] float baseBurnDamageCoefficientPercent = 10f;
    [SerializeField] float baseBurnDuration = 2f;
    [SerializeField] float baseBurnTickInterval = 0.5f;

    [Header("ShockWave")]
    [SerializeField] float shockWaveEffectDuration = 0.5f;
    [SerializeField] Vector2 shockWaveSpawnOffset;

    [Header("Runtime Tuning")]
    [SerializeField] FireBulletRuntimeStats runtimeStats;
    [SerializeField] float projectileSpeed;
    [SerializeField] float projectileLifeTime;
    [SerializeField] int projectilePenetration = 1;
    [SerializeField] float attackPowerMultiplier = 1f;
    [SerializeField] float cooldownMultiplier = 1f;

    readonly Queue<PendingBulletSpawn> pendingBulletSpawns = new();

    float nextFireTime;
    bool isSkillEnabled;

    public BulletData BulletData => bulletData;
    public float BaseBurnDamageCoefficientPercent => baseBurnDamageCoefficientPercent;
    public float BaseBurnDuration => baseBurnDuration;
    public float BaseBurnTickInterval => baseBurnTickInterval;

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

        pendingBulletSpawns.Enqueue(new PendingBulletSpawn(
            damageContext,
            BulletRuntimeData.Create(projectileSpeed, projectileLifeTime, projectilePenetration),
            BuildBurnRuntimeData(),
            BuildShockWaveRuntimeData(),
            Time.frameCount + BulletSpawnDelayFrames));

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
        runtimeStats = fireBulletUpgradeManager != null
            ? fireBulletUpgradeManager.GetRuntimeStats()
            : FireBulletRuntimeStats.CreateFromBulletData(
                bulletData,
                baseBurnDamageCoefficientPercent,
                baseBurnDuration,
                baseBurnTickInterval);

        projectileSpeed = runtimeStats.ProjectileSpeed;
        projectileLifeTime = runtimeStats.ProjectileLifeTime;
        projectilePenetration = runtimeStats.ProjectilePenetration;
        attackPowerMultiplier = runtimeStats.AttackPowerMultiplier;
        cooldownMultiplier = runtimeStats.CooldownMultiplier;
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
                fireTransform.up,
                bulletOwnerRoot,
                pendingSpawn.RuntimeData);

            if (spawnedBullet is FireBullet fireBullet)
            {
                fireBullet.SetRuntimeBurnData(pendingSpawn.BurnRuntimeData);
                fireBullet.SetRuntimeShockWaveData(pendingSpawn.ShockWaveRuntimeData);
                fireBullet.SetShockWaveEffect(fireBulletShockWavePrefab, shockWaveEffectDuration, shockWaveSpawnOffset);
            }
        }
    }

    void ScheduleNextFire(float currentTime)
    {
        float interval = bulletData != null ? Mathf.Max(0.01f, bulletData.FireInterval) : 0.01f;
        float heroAttackSpeedMultiplier = heroFinalStatus != null ? heroFinalStatus.AttackSpeedMultiplier : 1f;
        float totalCooldownModifier = Mathf.Max(0.01f, heroAttackSpeedMultiplier / Mathf.Max(0.01f, cooldownMultiplier));
        nextFireTime = currentTime + (interval / totalCooldownModifier);
    }

    FireBulletBurnRuntimeData BuildBurnRuntimeData()
    {
        return new FireBulletBurnRuntimeData(
            runtimeStats.EnableBurnEffect,
            runtimeStats.BurnDamageCoefficientPercent,
            runtimeStats.BurnDuration,
            runtimeStats.BurnTickInterval);
    }

    FireBulletShockWaveRuntimeData BuildShockWaveRuntimeData()
    {
        return new FireBulletShockWaveRuntimeData(
            runtimeStats.EnableShockWave,
            runtimeStats.ShockWaveRadius,
            runtimeStats.ShockWaveDamageCoefficientPercent);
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

        if (fireBulletUpgradeManager == null)
        {
            fireBulletUpgradeManager = GetComponentInParent<FireBulletUpgradeManager>();
        }

        if (fireBulletUpgradeManager == null)
        {
            fireBulletUpgradeManager = FindFirstObjectByType<FireBulletUpgradeManager>();
        }
    }
}
