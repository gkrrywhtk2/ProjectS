using System;
using System.IO;
using UnityEngine;

public class LocalStageProgressDataStore
{
    const string FileName = "stage_progress.json";

    public string FilePath => Path.Combine(GetSaveDirectoryPath(), FileName);
    public bool Exists => File.Exists(FilePath);

    public UserStageProgressData Load()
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
            return Normalize(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalStageProgressDataStore] Failed to load stage progress data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    public void Save(UserStageProgressData data)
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

        return data;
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
