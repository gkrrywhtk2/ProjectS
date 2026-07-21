using System;
using System.Collections.Generic;

[Serializable]
public class UserStageProgressData
{
    public int schemaVersion = 1;
    public List<StageLevelProgressData> stages = new();
}

[Serializable]
public class StageLevelProgressData
{
    public int stageNumber = 1;
    public int stageLevel = 1;
    public bool cleared;
    public List<StageRewardBoxProgressData> rewardBoxes = new();
}

[Serializable]
public class StageRewardBoxProgressData
{
    public int boxIndex = 1;
    public bool unlocked;
    public bool claimed;
}
