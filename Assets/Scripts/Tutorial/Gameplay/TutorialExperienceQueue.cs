using System;
using System.Collections.Generic;

public sealed class TutorialExperienceQueue
{
    struct Reward { public int Spawn; public float Due, Remaining; }
    readonly List<Reward> rewards = new List<Reward>(16);
    readonly HashSet<int> seen = new HashSet<int>();
    float clock;
    public bool HasPending => rewards.Count > 0;
    public void Clear() { rewards.Clear(); seen.Clear(); clock = 0; }
    public void Enqueue(int spawnId, int experience)
    {
        if (!seen.Add(spawnId) || experience <= 0) return;
        rewards.Add(new Reward { Spawn = spawnId, Due = clock, Remaining = experience });
    }
    public void Tick(float playingSeconds, HeroInGameLevel level)
    {
        clock += playingSeconds;
        if (level.IsWaitingForLevelUpChoice) return;
        for (int i = 0; i < rewards.Count && !level.IsWaitingForLevelUpChoice;)
        {
            Reward reward = rewards[i];
            if (reward.Due > clock) { i++; continue; }
            float needed = level.RequiredExpForCurrentLevel - level.CurrentExp;
            if (needed <= 0) throw new InvalidOperationException("Tutorial EXP reached an unresolved threshold.");
            float delivered = Math.Min(reward.Remaining, needed);
            // Keep the unconsumed remainder before the synchronous choice callbacks run.
            reward.Remaining -= delivered;
            if (reward.Remaining <= 0) rewards.RemoveAt(i);
            else rewards[i] = reward;
            level.AddExp(delivered);
        }
    }
}
