using System;
using System.Collections.Generic;
using UnityEngine;

public class UserProfileManager : MonoBehaviour
{
    public GameObject userProfileRoot;
    const string DefaultExpTableResourcePath = "UserLevelExpTable";
    const int DefaultRequiredExp = 100;
    const string DefaultProfileIconId = "0";

    [SerializeField] private TextAsset userLevelExpTableCsv;
    [SerializeField, Min(1)] private int fallbackRequiredExp = DefaultRequiredExp;

    IUserProfileDataStore dataStore;
    UserProfileData cachedData;
    readonly Dictionary<int, int> requiredExpByLevel = new();
    bool isLoaded;
    bool hasLoadedExpTable;
    bool hasUnsavedChanges;

    public event Action<UserProfileData> ProfileChanged;

    public bool HasUnsavedChanges => hasUnsavedChanges;
    public UserProfileData CurrentProfile => EnsureLoaded();
    public int Level => EnsureLoaded().level;
    public int Exp => EnsureLoaded().exp;
    public string UserName => EnsureLoaded().userName;
    public string Uid => EnsureLoaded().uid;
    public string EquippedProfileIconId => EnsureLoaded().equippedProfileIconId;
    public int RequiredExpForCurrentLevel => GetRequiredExpForLevel(Level);
    public float ExpProgress01 => RequiredExpForCurrentLevel > 0
        ? Mathf.Clamp01((float)Exp / RequiredExpForCurrentLevel)
        : 0f;

    void Awake()
    {
        EnsureLoaded();
        InitializeProfileIconState();
    }

    public void OpenUserProfile()
    {
        EnsureLoaded();
        SetUserProfileRootActive(true);
        RefreshUserProfileUI();
    }

    public void CloseUserProfile()
    {
        SetUserProfileRootActive(false);
    }

    public void ToggleUserProfile()
    {
        bool shouldOpen = userProfileRoot == null || !userProfileRoot.activeSelf;
        if (shouldOpen)
        {
            OpenUserProfile();
            return;
        }

        CloseUserProfile();
    }

    public UserProfileData EnsureLoaded()
    {
        EnsureDataStore();

        if (!isLoaded)
        {
            cachedData = dataStore.Load();
            NormalizeProfileLevelExp(cachedData);
            isLoaded = true;
            hasUnsavedChanges = false;
        }

        return cachedData;
    }

    public UserProfileData Load()
    {
        EnsureDataStore();
        cachedData = dataStore.Load();
        NormalizeProfileLevelExp(cachedData);
        isLoaded = true;
        hasUnsavedChanges = false;
        NotifyProfileChanged();
        return cachedData;
    }

    public void Save()
    {
        EnsureDataStore();
        dataStore.Save(EnsureLoaded());
        hasUnsavedChanges = false;
    }

    public void SetUserName(string nextUserName)
    {
        UserProfileData data = EnsureLoaded();
        string normalizedName = string.IsNullOrWhiteSpace(nextUserName) ? "Player" : nextUserName.Trim();
        if (string.Equals(data.userName, normalizedName, StringComparison.Ordinal))
        {
            return;
        }

        data.userName = normalizedName;
        MarkDirty();
        Save();
        NotifyProfileChanged();
    }

    public void SetUid(string nextUid)
    {
        UserProfileData data = EnsureLoaded();
        if (string.IsNullOrWhiteSpace(nextUid) || string.Equals(data.uid, nextUid, StringComparison.Ordinal))
        {
            return;
        }

        data.uid = nextUid.Trim();
        MarkDirty();
        NotifyProfileChanged();
    }

    public void AddExp(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        UserProfileData data = EnsureLoaded();
        data.exp += amount;
        NormalizeProfileLevelExp(data);
        MarkDirty();
        NotifyProfileChanged();
    }

    public bool IsProfileIconUnlocked(string iconId)
    {
        if (string.IsNullOrWhiteSpace(iconId))
        {
            return false;
        }

        List<string> unlockedIconIds = EnsureLoaded().unlockedProfileIconIds;
        return unlockedIconIds != null && unlockedIconIds.Contains(iconId);
    }

    public bool UnlockProfileIcon(string iconId)
    {
        if (string.IsNullOrWhiteSpace(iconId) || IsProfileIconUnlocked(iconId))
        {
            return false;
        }

        UserProfileData data = EnsureLoaded();
        data.unlockedProfileIconIds ??= new List<string>();
        data.unlockedProfileIconIds.Add(iconId);
        SaveProfileIconChanges();
        return true;
    }

    public bool EquipProfileIcon(string iconId)
    {
        if (!IsProfileIconUnlocked(iconId))
        {
            return false;
        }

        UserProfileData data = EnsureLoaded();
        if (string.Equals(data.equippedProfileIconId, iconId, StringComparison.Ordinal))
        {
            return false;
        }

        data.equippedProfileIconId = iconId;
        SaveProfileIconChanges();
        return true;
    }

    public void EnsureProfileIconState(IEnumerable<ProfileIconDefinitionSO> definitions)
    {
        if (definitions == null)
        {
            return;
        }

        UserProfileData data = EnsureLoaded();
        data.unlockedProfileIconIds ??= new List<string>();

        HashSet<string> validIconIds = new(StringComparer.Ordinal);
        ProfileIconDefinitionSO firstDefinition = null;
        ProfileIconDefinitionSO zeroIdDefinition = null;
        ProfileIconDefinitionSO defaultDefinition = null;
        bool changed = false;

        foreach (ProfileIconDefinitionSO definition in definitions)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.IconId))
            {
                continue;
            }

            if (!validIconIds.Add(definition.IconId))
            {
                Debug.LogWarning($"[UserProfileManager] Duplicate profile icon ID: {definition.IconId}", definition);
                continue;
            }

            firstDefinition ??= definition;
            if (string.Equals(definition.IconId, DefaultProfileIconId, StringComparison.Ordinal))
            {
                zeroIdDefinition = definition;
            }

            if (definition.IsDefaultIcon && defaultDefinition == null)
            {
                defaultDefinition = definition;
            }

            if (IsProfileIconUnlockConditionMet(definition, data)
                && !data.unlockedProfileIconIds.Contains(definition.IconId))
            {
                data.unlockedProfileIconIds.Add(definition.IconId);
                changed = true;
            }
        }

        defaultDefinition = zeroIdDefinition ?? defaultDefinition ?? firstDefinition;
        if (defaultDefinition == null)
        {
            return;
        }

        if (!data.unlockedProfileIconIds.Contains(defaultDefinition.IconId))
        {
            data.unlockedProfileIconIds.Add(defaultDefinition.IconId);
            changed = true;
        }

        bool equippedIconIsValid = !string.IsNullOrWhiteSpace(data.equippedProfileIconId)
            && validIconIds.Contains(data.equippedProfileIconId)
            && data.unlockedProfileIconIds.Contains(data.equippedProfileIconId);
        if (!equippedIconIsValid)
        {
            data.equippedProfileIconId = defaultDefinition.IconId;
            changed = true;
        }

        if (changed)
        {
            SaveProfileIconChanges();
        }
    }

    static bool IsProfileIconUnlockConditionMet(
        ProfileIconDefinitionSO definition,
        UserProfileData profileData)
    {
        if (definition == null || profileData == null)
        {
            return false;
        }

        return definition.UnlockType switch
        {
            ProfileIconUnlockType.PlayerLevel => profileData.level >= definition.RequiredLevel,
            _ => false
        };
    }

    public int GetRequiredExpForLevel(int level)
    {
        EnsureExpTableLoaded();
        int safeLevel = Mathf.Max(1, level);

        if (requiredExpByLevel.TryGetValue(safeLevel, out int requiredExp))
        {
            return Mathf.Max(1, requiredExp);
        }

        int highestLevel = 0;
        int highestRequiredExp = Mathf.Max(1, fallbackRequiredExp);
        foreach (KeyValuePair<int, int> pair in requiredExpByLevel)
        {
            if (pair.Key > highestLevel)
            {
                highestLevel = pair.Key;
                highestRequiredExp = Mathf.Max(1, pair.Value);
            }
        }

        if (highestLevel <= 0 || safeLevel <= highestLevel)
        {
            return Mathf.Max(1, fallbackRequiredExp);
        }

        return highestRequiredExp + (safeLevel - highestLevel) * Mathf.Max(1, fallbackRequiredExp);
    }

    void NormalizeProfileLevelExp(UserProfileData data)
    {
        if (data == null)
        {
            return;
        }

        data.level = Mathf.Max(1, data.level);
        data.exp = Mathf.Max(0, data.exp);

        int guard = 0;
        int requiredExp = GetRequiredExpForLevel(data.level);
        while (data.exp >= requiredExp && guard < 1000)
        {
            data.exp -= requiredExp;
            data.level++;
            requiredExp = GetRequiredExpForLevel(data.level);
            guard++;
        }
    }

    void EnsureDataStore()
    {
        dataStore ??= new LocalUserProfileDataStore();
    }

    void InitializeProfileIconState()
    {
        ProfileIcon profileIcon = FindFirstObjectByType<ProfileIcon>(FindObjectsInactive.Include);
        profileIcon?.EnsureProfileIconData();
    }

    void EnsureExpTableLoaded()
    {
        if (hasLoadedExpTable)
        {
            return;
        }

        hasLoadedExpTable = true;
        if (userLevelExpTableCsv == null)
        {
            userLevelExpTableCsv = Resources.Load<TextAsset>(DefaultExpTableResourcePath);
        }

        requiredExpByLevel.Clear();
        if (userLevelExpTableCsv == null)
        {
            return;
        }

        ParseExpTable(userLevelExpTableCsv.text, requiredExpByLevel);
    }

    static void ParseExpTable(string csvText, Dictionary<int, int> table)
    {
        if (string.IsNullOrWhiteSpace(csvText) || table == null)
        {
            return;
        }

        string[] lines = csvText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string line in lines)
        {
            string trimmedLine = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmedLine) || trimmedLine.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            string[] columns = trimmedLine.Split(',');
            if (columns.Length < 2
                || !int.TryParse(columns[0].Trim(), out int level)
                || !int.TryParse(columns[1].Trim(), out int requiredExp))
            {
                continue;
            }

            if (level <= 0 || requiredExp <= 0)
            {
                continue;
            }

            table[level] = requiredExp;
        }
    }

    void MarkDirty()
    {
        hasUnsavedChanges = true;
    }

    void SaveProfileIconChanges()
    {
        MarkDirty();
        Save();
        NotifyProfileChanged();
    }

    void NotifyProfileChanged()
    {
        ProfileChanged?.Invoke(EnsureLoaded());
    }

    void SetUserProfileRootActive(bool isActive)
    {
        if (userProfileRoot != null && userProfileRoot.activeSelf != isActive)
        {
            userProfileRoot.SetActive(isActive);
        }
    }

    void RefreshUserProfileUI()
    {
        UserProfileUI userProfileUI = userProfileRoot != null
            ? userProfileRoot.GetComponentInChildren<UserProfileUI>(true)
            : FindFirstObjectByType<UserProfileUI>(FindObjectsInactive.Include);

        userProfileUI?.Refresh();
    }
}
