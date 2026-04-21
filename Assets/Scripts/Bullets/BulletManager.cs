using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class BulletManager : MonoBehaviour
{
    static readonly int AttackTriggerHash = Animator.StringToHash("Attack");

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

    [SerializeField] BulletsPolling bulletsPolling;
    [SerializeField] Transform muzzle;
    [SerializeField] Transform ownerRoot;
    [SerializeField] Animator attackAnimator;
    [SerializeField] float attackSpeedMultiplier = 1f;
    [SerializeField] List<BulletSlot> bulletSlots = new();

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

        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;
        float currentTime = Time.time;
        bool hasTriggeredAttack = false;

        foreach (BulletSlot bulletSlot in bulletSlots)
        {
            if (bulletSlot == null || !bulletSlot.IsEnabled || bulletSlot.BulletData == null || !bulletSlot.CanFire(currentTime))
            {
                continue;
            }

            IPoolableBullet spawnedBullet = bulletsPolling.Spawn(
                bulletSlot.BulletData,
                fireTransform.position,
                fireTransform.up,
                bulletOwnerRoot);

            if (spawnedBullet != null)
            {
                bulletSlot.ScheduleNextFire(currentTime, attackSpeedMultiplier);
                hasTriggeredAttack = true;
            }
        }

        if (hasTriggeredAttack)
        {
            attackAnimator?.SetTrigger(AttackTriggerHash);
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
