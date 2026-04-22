using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class BulletManager : MonoBehaviour
{
    static readonly int AttackTriggerHash = Animator.StringToHash("Attack");
    const int BulletSpawnDelayFrames = 1;

    [Serializable]
    public class BulletSlot
    {
        [SerializeField] BulletData bulletData;
        [SerializeField] bool isEnabled;

        float nextFireTime;

        public BulletData BulletData => bulletData;
        public bool IsEnabled
        {
            get => isEnabled;
            set => isEnabled = value;
        }

        public BulletSlot(BulletData bulletData, bool isEnabled)
        {
            this.bulletData = bulletData;
            this.isEnabled = isEnabled;
        }

        public bool CanFire(float currentTime)
        {
            return currentTime >= nextFireTime;
        }

        public void ScheduleNextFire(float currentTime, float attackSpeedMultiplier)
        {
            float interval = bulletData != null ? Mathf.Max(0.01f, bulletData.FireInterval) : 0.01f;
            float multiplier = Mathf.Max(0.01f, attackSpeedMultiplier);
            nextFireTime = currentTime + (interval / multiplier);
        }

        public void ResetFireTimer(float currentTime)
        {
            nextFireTime = currentTime;
        }
    }

    struct PendingBulletSpawn
    {
        public BulletData BulletData { get; }
        public int TargetFrame { get; }

        public PendingBulletSpawn(BulletData bulletData, int targetFrame)
        {
            BulletData = bulletData;
            TargetFrame = targetFrame;
        }
    }

    [SerializeField] BulletsPolling bulletsPolling;
    [SerializeField] Transform muzzle;
    [SerializeField] Transform ownerRoot;
    [SerializeField] Animator attackAnimator;
    [SerializeField] float attackSpeedMultiplier = 1f;
    [SerializeField] List<BulletSlot> bulletSlots = new();

    readonly Queue<PendingBulletSpawn> pendingBulletSpawns = new();

    void Awake()
    {
        if (attackAnimator != null)
        {
            return;
        }

        Transform animatorRoot = ownerRoot != null ? ownerRoot : transform.root;
        attackAnimator = animatorRoot != null ? animatorRoot.GetComponentInChildren<Animator>() : null;
    }

    void Start()
    {
        BindToggleEvents();
    }

    void Update()
    {
        if (bulletsPolling == null)
        {
            return;
        }

        ProcessPendingBulletSpawns();

        float currentTime = Time.time;
        bool hasTriggeredAttack = false;

        foreach (BulletSlot bulletSlot in bulletSlots)
        {
            if (bulletSlot == null || !bulletSlot.IsEnabled || bulletSlot.BulletData == null || !bulletSlot.CanFire(currentTime))
            {
                continue;
            }

            bulletSlot.ScheduleNextFire(currentTime, attackSpeedMultiplier);
            pendingBulletSpawns.Enqueue(new PendingBulletSpawn(
                bulletSlot.BulletData,
                Time.frameCount + BulletSpawnDelayFrames));
            hasTriggeredAttack = true;
        }

        if (hasTriggeredAttack)
        {
            attackAnimator?.SetTrigger(AttackTriggerHash);
        }
    }

    void ProcessPendingBulletSpawns()
    {
        if (pendingBulletSpawns.Count == 0)
        {
            return;
        }

        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;

        while (pendingBulletSpawns.Count > 0 && pendingBulletSpawns.Peek().TargetFrame <= Time.frameCount)
        {
            PendingBulletSpawn pendingSpawn = pendingBulletSpawns.Dequeue();
            if (pendingSpawn.BulletData == null)
            {
                continue;
            }

            bulletsPolling.Spawn(
                pendingSpawn.BulletData,
                fireTransform.position,
                fireTransform.up,
                bulletOwnerRoot);
        }
    }

    public void SetAttackSpeedMultiplier(float multiplier)
    {
        attackSpeedMultiplier = Mathf.Max(0.01f, multiplier);
    }

    void BindToggleEvents()
    {
        Toggle[] toggles = FindObjectsByType<Toggle>(FindObjectsSortMode.None);
        foreach (BulletSlot bulletSlot in bulletSlots)
        {
            if (bulletSlot?.BulletData == null)
            {
                continue;
            }

            string toggleName = $"{bulletSlot.BulletData.name}_Toggle";
            foreach (Toggle toggle in toggles)
            {
                if (toggle == null || toggle.name != toggleName)
                {
                    continue;
                }

                toggle.onValueChanged.AddListener(isOn => SetBulletEnabled(bulletSlot.BulletData, isOn));
                SetBulletEnabled(bulletSlot.BulletData, toggle.isOn);
                break;
            }
        }
    }

    public void SetBulletEnabled(BulletData bulletData, bool isEnabled)
    {
        if (bulletData == null)
        {
            return;
        }

        BulletSlot bulletSlot = FindSlot(bulletData);
        if (bulletSlot != null)
        {
            bulletSlot.IsEnabled = isEnabled;
            if (isEnabled)
            {
                bulletSlot.ResetFireTimer(Time.time);
            }
            return;
        }

        BulletSlot newBulletSlot = new(bulletData, isEnabled);
        if (isEnabled)
        {
            newBulletSlot.ResetFireTimer(Time.time);
        }

        bulletSlots.Add(newBulletSlot);
    }

    public void EnableBullet(BulletData bulletData)
    {
        SetBulletEnabled(bulletData, true);
    }

    public void DisableBullet(BulletData bulletData)
    {
        SetBulletEnabled(bulletData, false);
    }

    BulletSlot FindSlot(BulletData bulletData)
    {
        foreach (BulletSlot bulletSlot in bulletSlots)
        {
            if (bulletSlot != null && bulletSlot.BulletData == bulletData)
            {
                return bulletSlot;
            }
        }

        return null;
    }
}
