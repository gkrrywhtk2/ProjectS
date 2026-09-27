using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class LocalStageProgressDataStore : IStageProgressDataStore
{
    const string FileName = "stage_progress.json";
    const int GoldDailyDungeonStageNumber = 101;
    const int GemDailyDungeonStageNumber = 102;
    const int DailyDungeonLevelCount = 9;
    readonly string saveDirectoryPath;

    public LocalStageProgressDataStore(string saveDirectoryPath = null)
    {
        this.saveDirectoryPath = saveDirectoryPath;
    }

    public string FilePath => Path.Combine(saveDirectoryPath ?? GetSaveDirectoryPath(), FileName);
    public bool Exists => File.Exists(FilePath);

    public Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Exists);
    }

    public Task<UserStageProgressData> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LoadLocal());
    }

    public Task SaveAsync(UserStageProgressData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveLocal(data);
        return Task.CompletedTask;
    }

    UserStageProgressData LoadLocal()
    {
        if (!File.Exists(FilePath))
        {
            return CreateDefaultData();
        }

        try
        {
            string json = File.ReadAllText(FilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return CreateDefaultData();
            }

            UserStageProgressData data = JsonUtility.FromJson<UserStageProgressData>(json);
            bool hasDailyDungeonSchema = HasDailyDungeonSchema(data);
            UserStageProgressData normalizedData = Normalize(data);

            if (!hasDailyDungeonSchema)
            {
                SaveLocal(normalizedData);
            }

            return normalizedData;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalStageProgressDataStore] Failed to load stage progress data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    void SaveLocal(UserStageProgressData data)
    {
        UserStageProgressData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        File.WriteAllText(FilePath, json);
    }

    static UserStageProgressData Normalize(UserStageProgressData data)
    {
        if (data == null)
        {
            data = CreateDefaultData();
        }

        if (data.schemaVersion <= 0)
        {
            data.schemaVersion = 1;
        }

        data.stages ??= new();
        foreach (StageLevelProgressData stage in data.stages)
        {
            if (stage == null)
            {
                continue;
            }

            stage.stageNumber = Math.Max(1, stage.stageNumber);
            stage.stageLevel = Math.Max(1, stage.stageLevel);
            EnsureRewardBoxes(stage);
        }

        EnsureDailyDungeonSchema(data);

        return data;
    }

    static void EnsureDailyDungeonSchema(UserStageProgressData data)
    {
        EnsureDailyDungeonStages(data, GoldDailyDungeonStageNumber);
        EnsureDailyDungeonStages(data, GemDailyDungeonStageNumber);
    }

    static void EnsureDailyDungeonStages(UserStageProgressData data, int stageNumber)
    {
        for (int stageLevel = 1; stageLevel <= DailyDungeonLevelCount; stageLevel++)
        {
            StageLevelProgressData stageProgress = FindStage(data, stageNumber, stageLevel);
            if (stageProgress == null)
            {
                stageProgress = new StageLevelProgressData
                {
                    stageNumber = stageNumber,
                    stageLevel = stageLevel
                };
                data.stages.Add(stageProgress);
            }

            EnsureRewardBoxes(stageProgress);
        }
    }

    static bool HasDailyDungeonSchema(UserStageProgressData data)
    {
        return HasDailyDungeonStages(data, GoldDailyDungeonStageNumber)
            && HasDailyDungeonStages(data, GemDailyDungeonStageNumber);
    }

    static bool HasDailyDungeonStages(UserStageProgressData data, int stageNumber)
    {
        if (data?.stages == null)
        {
            return false;
        }

        for (int stageLevel = 1; stageLevel <= DailyDungeonLevelCount; stageLevel++)
        {
            if (FindStage(data, stageNumber, stageLevel) == null)
            {
                return false;
            }
        }

        return true;
    }

    static StageLevelProgressData FindStage(UserStageProgressData data, int stageNumber, int stageLevel)
    {
        if (data?.stages == null)
        {
            return null;
        }

        for (int index = 0; index < data.stages.Count; index++)
        {
            StageLevelProgressData stage = data.stages[index];
            if (stage != null
                && stage.stageNumber == stageNumber
                && stage.stageLevel == stageLevel)
            {
                return stage;
            }
        }

        return null;
    }

    static void EnsureRewardBoxes(StageLevelProgressData stage)
    {
        stage.rewardBoxes ??= new();
        for (int boxIndex = 1; boxIndex <= StageProgressManager.RewardBoxCount; boxIndex++)
        {
            if (FindRewardBox(stage, boxIndex) == null)
            {
                stage.rewardBoxes.Add(new StageRewardBoxProgressData
                {
                    boxIndex = boxIndex
                });
            }
        }
    }

    static StageRewardBoxProgressData FindRewardBox(StageLevelProgressData stage, int boxIndex)
    {
        for (int index = 0; index < stage.rewardBoxes.Count; index++)
        {
            StageRewardBoxProgressData box = stage.rewardBoxes[index];
            if (box != null && box.boxIndex == boxIndex)
            {
                return box;
            }
        }

        return null;
    }

    static UserStageProgressData CreateDefaultData()
    {
        return new UserStageProgressData();
    }

    static string GetSaveDirectoryPath()
    {
#if UNITY_EDITOR
        return Path.Combine(Application.dataPath, "..", "Docs");
#else
        return Application.persistentDataPath;
#endif
    }
}
