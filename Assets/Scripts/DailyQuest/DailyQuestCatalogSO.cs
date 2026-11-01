using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Settings;

public enum DailyQuestObjectiveType
{
    NormalMonsterKills,
    StageClears,
    PlayTimeSeconds,
    BossKills,
    EliteKills
}

public enum DailyQuestDifficulty
{
    Easy,
    Normal,
    Hard
}

public enum DailyQuestButtonDestination
{
    StageSelect
}

[Serializable]
public sealed class DailyQuestDefinition
{
    [SerializeField] private string questId;
    [SerializeField] private string title;
    [SerializeField] private TraitLocalizationEntry localizedTitle;
    [SerializeField] private DailyQuestObjectiveType objectiveType;
    [SerializeField] private DailyQuestDifficulty difficulty;
    [SerializeField, Min(1)] private int targetCount = 1;
    [SerializeField] private string targetLabel;
    [SerializeField] private Sprite icon;
    [SerializeField] private RewardItemData rewardItem;
    [SerializeField, Min(1)] private int rewardCount = 1;
    [SerializeField] private DailyQuestButtonDestination buttonDestination = DailyQuestButtonDestination.StageSelect;
    [SerializeField] private bool enabled = true;

    public string QuestId => questId;
    public TraitLocalizationEntry LocalizedTitle => localizedTitle;
    public string Title
    {
        get
        {
            if (string.IsNullOrWhiteSpace(localizedTitle.TableKey) || string.IsNullOrWhiteSpace(localizedTitle.Key))
                return title;
            try
            {
                if (LocalizationSettings.SelectedLocale != null)
                {
                    var entry = LocalizationSettings.StringDatabase.GetTableEntry(localizedTitle.TableKey, localizedTitle.Key);
                    if (!string.IsNullOrWhiteSpace(entry.Entry?.LocalizedValue)) return entry.Entry.LocalizedValue;
                }
            }
            catch (Exception) { /* The authored title remains available before localization initializes. */ }
            return title;
        }
    }
    public DailyQuestObjectiveType ObjectiveType => objectiveType;
    public DailyQuestDifficulty Difficulty => difficulty;
    public int TargetCount => Mathf.Max(1, targetCount);
    public string TargetLabel => string.IsNullOrWhiteSpace(targetLabel)
        ? TargetCount.ToString()
        : targetLabel;
    public Sprite Icon => icon;
    public RewardItemData RewardItem => rewardItem;
    public int RewardCount => Mathf.Max(1, rewardCount);
    public DailyQuestButtonDestination ButtonDestination => buttonDestination;
    public bool HasReward => rewardItem != null && rewardCount > 0;
    public bool IsEnabled => enabled;
    public bool IsValid => enabled
        && !string.IsNullOrWhiteSpace(questId)
        && !string.IsNullOrWhiteSpace(title)
        && targetCount > 0;
}

[CreateAssetMenu(
    fileName = "DailyQuestCatalog",
    menuName = "ProjectS/Daily Quest/Quest Catalog")]
public sealed class DailyQuestCatalogSO : ScriptableObject
{
    public const int DailyQuestCount = 5;

    [SerializeField] private DailyQuestDefinition[] quests = Array.Empty<DailyQuestDefinition>();
    [SerializeField] private RewardItemData allQuestsRewardItem;
    [SerializeField, Min(1)] private int allQuestsRewardCount = 50;

    public IReadOnlyList<DailyQuestDefinition> Quests => quests ?? Array.Empty<DailyQuestDefinition>();
    public RewardItemData AllQuestsRewardItem => allQuestsRewardItem;
    public int AllQuestsRewardCount => Mathf.Max(1, allQuestsRewardCount);
    public bool HasAllQuestsReward => allQuestsRewardItem != null && allQuestsRewardCount > 0;

    public DailyQuestDefinition FindById(string questId)
    {
        if (string.IsNullOrWhiteSpace(questId) || quests == null)
        {
            return null;
        }

        for (int index = 0; index < quests.Length; index++)
        {
            DailyQuestDefinition quest = quests[index];
            if (quest != null
                && quest.IsValid
                && string.Equals(quest.QuestId, questId, StringComparison.Ordinal))
            {
                return quest;
            }
        }

        return null;
    }

    public List<DailyQuestDefinition> SelectRandomQuests(int count, int seed)
    {
        List<DailyQuestDefinition> candidates = BuildValidCandidates();
        System.Random random = new(seed);
        int selectedCount = Mathf.Min(Mathf.Max(0, count), candidates.Count);

        for (int index = candidates.Count - 1; index > 0; index--)
        {
            int swapIndex = random.Next(index + 1);
            (candidates[index], candidates[swapIndex]) = (candidates[swapIndex], candidates[index]);
        }

        if (candidates.Count > selectedCount)
        {
            candidates.RemoveRange(selectedCount, candidates.Count - selectedCount);
        }

        return candidates;
    }

    private List<DailyQuestDefinition> BuildValidCandidates()
    {
        List<DailyQuestDefinition> candidates = new();
        HashSet<string> questIds = new(StringComparer.Ordinal);
        if (quests == null)
        {
            return candidates;
        }

        for (int index = 0; index < quests.Length; index++)
        {
            DailyQuestDefinition quest = quests[index];
            if (quest != null && quest.IsValid && questIds.Add(quest.QuestId))
            {
                candidates.Add(quest);
            }
        }

        return candidates;
    }

    private void OnValidate()
    {
        if (quests == null)
        {
            quests = Array.Empty<DailyQuestDefinition>();
        }
    }
}
