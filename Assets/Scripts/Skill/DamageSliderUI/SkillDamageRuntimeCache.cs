using System.Collections.Generic;
using UnityEngine;

public class SkillDamageRuntimeCache : MonoBehaviour
{
    public readonly struct SkillDamageSnapshot
    {
        public SkillDamageSnapshot(
            int skillId,
            float totalDamage,
            int hitCount,
            int criticalHitCount,
            int choiceCount)
        {
            SkillId = skillId;
            TotalDamage = totalDamage;
            HitCount = hitCount;
            CriticalHitCount = criticalHitCount;
            ChoiceCount = choiceCount;
        }

        public int SkillId { get; }
        public float TotalDamage { get; }
        public int HitCount { get; }
        public int CriticalHitCount { get; }
        public int ChoiceCount { get; }
    }

    class SkillDamageRecord
    {
        public float TotalDamage { get; private set; }
        public int HitCount { get; private set; }
        public int CriticalHitCount { get; private set; }
        public int ChoiceCount { get; private set; }

        public void AddDamage(float damage, bool isCritical)
        {
            if (damage <= 0f)
            {
                return;
            }

            TotalDamage += damage;
            HitCount++;

            if (isCritical)
            {
                CriticalHitCount++;
            }
        }

        public void AddChoice()
        {
            ChoiceCount++;
        }
    }

    static SkillDamageRuntimeCache instance;

    readonly Dictionary<int, SkillDamageRecord> recordsBySkillId = new();

    public static SkillDamageRuntimeCache Instance => GetOrCreateInstance();
    public float TotalDamage { get; private set; }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            return;
        }

        instance = this;
    }

    public static void RecordDamage(DamageContext damageContext, float appliedDamage)
    {
        GetOrCreateInstance().AddDamage(
            damageContext.SkillId,
            appliedDamage,
            damageContext.IsCritical);
    }

    public static void RecordSkillChoice(int skillId)
    {
        GetOrCreateInstance().AddSkillChoice(skillId);
    }

    public static void ResetRuntimeData()
    {
        GetOrCreateInstance().Clear();
    }

    public float GetDamage(int skillId)
    {
        return TryGetRecord(skillId, out SkillDamageRecord record)
            ? record.TotalDamage
            : 0f;
    }

    public int GetHitCount(int skillId)
    {
        return TryGetRecord(skillId, out SkillDamageRecord record)
            ? record.HitCount
            : 0;
    }

    public int GetCriticalHitCount(int skillId)
    {
        return TryGetRecord(skillId, out SkillDamageRecord record)
            ? record.CriticalHitCount
            : 0;
    }

    public int GetChoiceCount(int skillId)
    {
        return TryGetRecord(skillId, out SkillDamageRecord record)
            ? record.ChoiceCount
            : 0;
    }

    public List<SkillDamageSnapshot> GetSnapshots()
    {
        List<SkillDamageSnapshot> snapshots = new(recordsBySkillId.Count);
        foreach (KeyValuePair<int, SkillDamageRecord> pair in recordsBySkillId)
        {
            SkillDamageRecord record = pair.Value;
            if (record == null)
            {
                continue;
            }

            snapshots.Add(new SkillDamageSnapshot(
                pair.Key,
                record.TotalDamage,
                record.HitCount,
                record.CriticalHitCount,
                record.ChoiceCount));
        }

        return snapshots;
    }

    public void Clear()
    {
        recordsBySkillId.Clear();
        TotalDamage = 0f;
    }

    void AddDamage(int skillId, float damage, bool isCritical)
    {
        if (skillId < 0 || damage <= 0f)
        {
            return;
        }

        GetOrAddRecord(skillId).AddDamage(damage, isCritical);
        TotalDamage += damage;
    }

    void AddSkillChoice(int skillId)
    {
        if (skillId < 0)
        {
            return;
        }

        GetOrAddRecord(skillId).AddChoice();
    }

    bool TryGetRecord(int skillId, out SkillDamageRecord record)
    {
        if (skillId < 0)
        {
            record = null;
            return false;
        }

        return recordsBySkillId.TryGetValue(skillId, out record);
    }

    SkillDamageRecord GetOrAddRecord(int skillId)
    {
        if (!recordsBySkillId.TryGetValue(skillId, out SkillDamageRecord record))
        {
            record = new SkillDamageRecord();
            recordsBySkillId.Add(skillId, record);
        }

        return record;
    }

    static SkillDamageRuntimeCache GetOrCreateInstance()
    {
        if (instance != null)
        {
            return instance;
        }

        instance = FindFirstObjectByType<SkillDamageRuntimeCache>();
        if (instance != null)
        {
            return instance;
        }

        GameObject cacheObject = new(nameof(SkillDamageRuntimeCache));
        instance = cacheObject.AddComponent<SkillDamageRuntimeCache>();
        return instance;
    }
}
