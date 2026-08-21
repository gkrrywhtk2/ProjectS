#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

public static class BoxBalanceReportRuntimeCache
{
    public readonly struct Snapshot
    {
        public Snapshot(
            float boxDamageTaken,
            int firstBoxDamageWave,
            float firstBoxDamageTime,
            int monsterReachBoxCount,
            int boxHitCount)
        {
            BoxDamageTaken = boxDamageTaken;
            FirstBoxDamageWave = firstBoxDamageWave;
            FirstBoxDamageTime = firstBoxDamageTime;
            MonsterReachBoxCount = monsterReachBoxCount;
            BoxHitCount = boxHitCount;
        }

        public float BoxDamageTaken { get; }
        public int FirstBoxDamageWave { get; }
        public float FirstBoxDamageTime { get; }
        public int MonsterReachBoxCount { get; }
        public int BoxHitCount { get; }
    }

    private static float trackingStartedTime;
    private static float boxDamageTaken;
    private static float firstBoxDamageTime = -1f;
    private static int firstBoxDamageWave;
    private static int monsterReachBoxCount;
    private static int boxHitCount;

    public static void ResetRuntimeData()
    {
        trackingStartedTime = Time.time;
        boxDamageTaken = 0f;
        firstBoxDamageTime = -1f;
        firstBoxDamageWave = 0;
        monsterReachBoxCount = 0;
        boxHitCount = 0;
    }

    public static void RecordBoxDamage(float appliedDamage, int currentWave)
    {
        if (appliedDamage <= 0f)
        {
            return;
        }

        boxDamageTaken += appliedDamage;
        boxHitCount++;

        if (firstBoxDamageTime >= 0f)
        {
            return;
        }

        firstBoxDamageTime = Mathf.Max(0f, Time.time - trackingStartedTime);
        firstBoxDamageWave = Mathf.Max(0, currentWave);
    }

    public static void RecordMonsterReachBox()
    {
        monsterReachBoxCount++;
    }

    public static Snapshot GetSnapshot()
    {
        return new Snapshot(
            boxDamageTaken,
            firstBoxDamageWave,
            firstBoxDamageTime,
            monsterReachBoxCount,
            boxHitCount);
    }
}
#endif
