using UnityEngine;

public class AttackBlockCountMonsterTraitRuntime : MonoBehaviour, IMonsterTraitRuntime
{
    private int remainingBlockCount;
    private bool blockedIncomingDamage;

    public int RemainingBlockCount => Mathf.Max(0, remainingBlockCount);

    public void Initialize(int blockCount)
    {
        remainingBlockCount = Mathf.Max(0, blockCount);
        blockedIncomingDamage = false;
        enabled = remainingBlockCount > 0;
    }

    public bool TryConsumeBlock()
    {
        if (remainingBlockCount <= 0)
        {
            return false;
        }

        remainingBlockCount--;
        blockedIncomingDamage = true;
        enabled = remainingBlockCount > 0;
        return true;
    }

    public void ClearBlockedIncomingDamage()
    {
        blockedIncomingDamage = false;
    }

    public bool ConsumeBlockedIncomingDamage()
    {
        if (!blockedIncomingDamage)
        {
            return false;
        }

        blockedIncomingDamage = false;
        return true;
    }

    public void ResetTraitRuntime()
    {
        remainingBlockCount = 0;
        blockedIncomingDamage = false;
        enabled = false;
    }
}
