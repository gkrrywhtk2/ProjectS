using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "StageRewardBoxTable",
    menuName = "ProjectS/Stage/Reward Box Table")]
public class StageRewardBoxTable : ScriptableObject
{
    [SerializeField] private List<StageRewardBoxRewardEntry> rewards = new();

    public IReadOnlyList<StageRewardBoxRewardEntry> Rewards => rewards != null
        ? rewards
        : System.Array.Empty<StageRewardBoxRewardEntry>();

    public RewardItemStack[] GetRewards(int stageNumber, int stageLevel, int boxIndex)
    {
        if (rewards == null)
        {
            return Array.Empty<RewardItemStack>();
        }

        for (int index = 0; index < rewards.Count; index++)
        {
            StageRewardBoxRewardEntry entry = rewards[index];
            if (entry != null && entry.Matches(stageNumber, stageLevel, boxIndex))
            {
                return entry.Rewards;
            }
        }

        return Array.Empty<RewardItemStack>();
    }
}

[Serializable]
public class StageRewardBoxRewardEntry
{
    [SerializeField, Min(1)] private int stageNumber = 1;
    [SerializeField, Min(1)] private int stageLevel = 1;
    [SerializeField, Range(1, StageProgressManager.RewardBoxCount)] private int boxIndex = 1;
    [SerializeField] private RewardItemStack[] rewards = Array.Empty<RewardItemStack>();

    public int StageNumber => stageNumber;
    public int StageLevel => stageLevel;
    public int BoxIndex => boxIndex;
    public RewardItemStack[] Rewards => rewards ?? Array.Empty<RewardItemStack>();

    public bool Matches(int targetStageNumber, int targetStageLevel, int targetBoxIndex)
    {
        return stageNumber == targetStageNumber
            && stageLevel == targetStageLevel
            && boxIndex == targetBoxIndex;
    }
}
