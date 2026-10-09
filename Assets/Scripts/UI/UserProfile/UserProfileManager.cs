using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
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
    bool hasInitializedProfileIconState;
    RemoteUserProfileSyncService remoteProfileSyncService;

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

    async void Start()
    {
        if (!ShouldSynchronizeRemoteProfile())
        {
            return;
        }

        try
        {
            await InitializeRemoteProfileAsync();
        }
        catch (Exception exception)
        {
            // The startup gate has already proved that the backend is reachable.
            // A later profile command failure must leave the local cache intact
            // and retry through the persisted command outbox on the next save.
            Debug.LogWarning(
                "[RemoteUserProfile] Initial profile synchronization failed. " +
                "The local cache and pending command remain available for retry.\n" +
                exception,
                this);
        }
    }

    void OnEnable()
    {
        ProfileIconUnlockProgressNotifier.ProgressChanged += HandleProfileIconProgressChanged;
    }

    void OnDisable()
    {
        ProfileIconUnlockProgressNotifier.ProgressChanged -= HandleProfileIconProgressChanged;
    }

    void OnDestroy()
    {
        remoteProfileSyncService?.Dispose();
        remoteProfileSyncService = null;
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
        return EnsureLoadedAsync().GetAwaiter().GetResult();
    }

    public async Task<UserProfileData> EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return cachedData;
        }

        EnsureDataStore();
        if (!isLoaded)
        {
            cachedData = await dataStore.LoadAsync(cancellationToken);
            NormalizeProfileLevelExp(cachedData);
            isLoaded = true;
            hasUnsavedChanges = false;
        }

        return cachedData;
    }

    public UserProfileData Load()
    {
        return LoadAsync().GetAwaiter().GetResult();
    }

    public async Task<UserProfileData> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            NotifyProfileChanged();
            return cachedData;
        }

        EnsureDataStore();
        cachedData = await dataStore.LoadAsync(cancellationToken);
        NormalizeProfileLevelExp(cachedData);
        isLoaded = true;
        hasUnsavedChanges = false;
        hasInitializedProfileIconState = false;
        InitializeProfileIconState();

        if (ShouldSynchronizeRemoteProfile())
        {
            await InitializeRemoteProfileAsync(cancellationToken);
        }

        NotifyProfileChanged();
        return cachedData;
    }

    public void Save()
    {
        SaveAsync().GetAwaiter().GetResult();
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        EnsureDataStore();
        UserProfileData data = await EnsureLoadedAsync(cancellationToken);
        await dataStore.SaveAsync(data, cancellationToken);

        if (ShouldSynchronizeRemoteProfile())
        {
            RemoteUserProfileSyncResult result = await GetRemoteProfileSyncService()
                .SaveProjectionAsync(
                    data,
                    BackendSession.HandshakeResult?.Bootstrap?.state,
                    cancellationToken);
            await dataStore.SaveAsync(data, cancellationToken);

            if (result.Status == RemoteUserProfileSyncStatus.RevisionConflict)
            {
                Debug.LogWarning(
                    "[RemoteUserProfile] A newer server profile won a revision conflict. " +
                    "The local cache now mirrors the server-owned profile fields.",
                    this);
                NotifyProfileChanged();
            }
        }

        hasUnsavedChanges = false;
    }

    public void SetDataStore(IUserProfileDataStore nextDataStore)
    {
        dataStore = nextDataStore;
        if (dataStore == null && !BackendSession.UsesServerOnlyStorage)
        {
            dataStore = new LocalUserProfileDataStore();
        }

        cachedData = null;
        isLoaded = false;
        hasUnsavedChanges = false;
        hasInitializedProfileIconState = false;
        remoteProfileSyncService?.Dispose();
        remoteProfileSyncService = null;
    }

    /// <summary>
    /// Applies a server-confirmed profile projection without issuing the older
    /// standalone profile write. Connected sessions keep profile mutations in
    /// runtime memory until the configured full-snapshot save event.
    /// </summary>
    public void ApplyAuthoritativeProfile(RemotePlayerState state)
    {
        if (state == null)
        {
            throw new ArgumentNullException(nameof(state));
        }

        UserProfileData data;
        if (cachedData == null)
        {
            if (BackendSession.UsesServerOnlyStorage)
            {
                // Start from the code-level neutral profile rather than the
                // device JSON. The server state below then fills the fields it
                // owns (player ID, name, icon, tutorial flag).
                cachedData = new UserProfileData();
                isLoaded = true;
            }
            else
            {
                cachedData = EnsureLoaded();
            }
        }

        data = cachedData;
        RemoteUserProfileProjection.ApplyToLocalCache(data, state);
        NormalizeProfileLevelExp(data);
        hasUnsavedChanges = !BackendSession.UsesServerOnlyStorage;
        NotifyProfileChanged();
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
        RequestSave();
        NotifyProfileChanged();
    }

    public void SetLanguageCode(string code)
    {
        if (code != "en" && code != "ko" && code != "ja")
        {
            throw new ArgumentException("Unsupported language code.", nameof(code));
        }

        UserProfileData data = EnsureLoaded();
        if (string.Equals(data.languageCode, code, StringComparison.Ordinal))
        {
            return;
        }

        data.languageCode = code;
        MarkDirty();
        RequestSave();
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
        if (!EvaluateProfileIconUnlocks(ProfileIconUnlockType.PlayerLevel))
        {
            NotifyProfileChanged();
        }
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

        List<ProfileIconDefinitionSO> definitionSnapshot = new(definitions);
        UserProfileData data = EnsureLoaded();
        data.unlockedProfileIconIds ??= new List<string>();

        HashSet<string> validIconIds = new(StringComparer.Ordinal);
        ProfileIconDefinitionSO firstDefinition = null;
        ProfileIconDefinitionSO zeroIdDefinition = null;
        ProfileIconDefinitionSO defaultDefinition = null;
        bool changed = SyncHighestCombatPower(data, ProfileIconUnlockType.HighestCombatPower);

        foreach (ProfileIconDefinitionSO definition in definitionSnapshot)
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

            if (!hasInitializedProfileIconState
                && IsProfileIconUnlockConditionMet(definition, data)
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

        hasInitializedProfileIconState = true;
        if (changed)
        {
            SaveProfileIconChanges();
        }
    }

    public bool EvaluateProfileIconUnlocks(ProfileIconUnlockType unlockType, int changedSkillId = -1)
    {
        ProfileIcon profileIcon = FindFirstObjectByType<ProfileIcon>(FindObjectsInactive.Include);
        return profileIcon != null
            && profileIcon.EvaluateUnlockConditions(unlockType, changedSkillId);
    }

    public bool EvaluateProfileIconUnlocks(
        IEnumerable<ProfileIconDefinitionSO> definitions,
        ProfileIconUnlockType unlockType,
        int changedSkillId = -1)
    {
        if (definitions == null)
        {
            return false;
        }

        List<ProfileIconDefinitionSO> definitionSnapshot = new(definitions);
        if (!hasInitializedProfileIconState)
        {
            EnsureProfileIconState(definitionSnapshot);
            return false;
        }

        UserProfileData data = EnsureLoaded();
        data.unlockedProfileIconIds ??= new List<string>();
        bool changed = SyncHighestCombatPower(data, unlockType);

        foreach (ProfileIconDefinitionSO definition in definitionSnapshot)
        {
            if (definition == null
                || definition.UnlockType != unlockType
                || unlockType == ProfileIconUnlockType.SkillLevel
                    && definition.RequiredSkillId != changedSkillId
                || string.IsNullOrWhiteSpace(definition.IconId)
                || data.unlockedProfileIconIds.Contains(definition.IconId)
                || !IsProfileIconUnlockConditionMet(definition, data))
            {
                continue;
            }

            data.unlockedProfileIconIds.Add(definition.IconId);
            changed = true;
        }

        if (changed)
        {
            SaveProfileIconChanges();
        }

        return changed;
    }

    bool IsProfileIconUnlockConditionMet(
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
            ProfileIconUnlockType.HighestCombatPower => profileData.highestCombatPower >= definition.RequiredCombatPower,
            ProfileIconUnlockType.HighestStage => HasReachedStage(definition),
            ProfileIconUnlockType.SkillLevel => HasReachedSkillLevel(definition),
            _ => false
        };
    }

    bool SyncHighestCombatPower(UserProfileData data, ProfileIconUnlockType unlockType)
    {
        if (data == null || unlockType != ProfileIconUnlockType.HighestCombatPower)
        {
            return false;
        }

        CPManager cpManager = FindFirstObjectByType<CPManager>(FindObjectsInactive.Include);
        int currentCombatPower = cpManager != null ? cpManager.GetHighestCombatPowerValue() : 0;
        if (currentCombatPower <= data.highestCombatPower)
        {
            return false;
        }

        data.highestCombatPower = currentCombatPower;
        return true;
    }

    bool HasReachedStage(ProfileIconDefinitionSO definition)
    {
        StageProgressManager stageProgressManager = FindFirstObjectByType<StageProgressManager>(FindObjectsInactive.Include);
        return stageProgressManager != null
            && stageProgressManager.HasReachedStage(
                definition.RequiredStageNumber,
                definition.RequiredStageLevel);
    }

    bool HasReachedSkillLevel(ProfileIconDefinitionSO definition)
    {
        SkillManager skillManager = FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        SkillProgressManager skillProgressManager = FindFirstObjectByType<SkillProgressManager>(FindObjectsInactive.Include);
        if (skillManager == null || skillProgressManager == null)
        {
            return false;
        }

        SkillProgressData progressData = skillProgressManager.GetProgress(
            skillManager.GetSkillDefinitions(),
            definition.RequiredSkillId);
        return progressData != null
            && progressData.isOwned
            && progressData.level >= definition.RequiredSkillLevel;
    }

    void HandleProfileIconProgressChanged(ProfileIconUnlockType unlockType, int skillId)
    {
        EvaluateProfileIconUnlocks(unlockType, skillId);

        // Permanent skill levels are part of combat-power calculation, so one
        // skill-level event can also advance a combat-power icon condition.
        if (unlockType == ProfileIconUnlockType.SkillLevel)
        {
            EvaluateProfileIconUnlocks(ProfileIconUnlockType.HighestCombatPower);
        }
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

    void EnsureServerOnlySnapshotApplied()
    {
        if (!BackendSession.UsesServerOnlyStorage || isLoaded)
        {
            return;
        }

        RemotePlayerState state = BackendSession.GetServerOnlyEconomySnapshotOrThrow().profileState;
        if (state == null)
        {
            throw new InvalidOperationException(
                "The server-only startup snapshot is missing its profile state.");
        }

        cachedData = new UserProfileData();
        isLoaded = true;
        hasUnsavedChanges = false;
        hasInitializedProfileIconState = false;
        RemoteUserProfileProjection.ApplyToLocalCache(cachedData, state);
        NormalizeProfileLevelExp(cachedData);
        InitializeProfileIconState();
    }

    async Task InitializeRemoteProfileAsync(CancellationToken cancellationToken = default)
    {
        if (!ShouldSynchronizeRemoteProfile())
        {
            return;
        }

        UserProfileData data = await EnsureLoadedAsync(cancellationToken);
        RemoteUserProfileSyncResult result = await GetRemoteProfileSyncService()
            .InitializeAsync(
                data,
                BackendSession.HandshakeResult?.Bootstrap?.state,
                cancellationToken);
        await dataStore.SaveAsync(data, cancellationToken);
        hasUnsavedChanges = false;

        Debug.Log(
            $"[RemoteUserProfile] status={result.Status}, stateVersion={result.State?.version}, " +
            $"replayed={result.Replayed}.",
            this);
        NotifyProfileChanged();
    }

    bool ShouldSynchronizeRemoteProfile()
    {
        if (BackendSession.State != BackendSessionState.Ready)
        {
            return false;
        }

        // Connected players use their live profile cache and the configured
        // full-snapshot save boundary. Do not run profile-specific writes.
        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return false;
        }

        ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
        return settings != null && settings.IsRemoteUserProfileOwnershipEnabledForCurrentBuild;
    }

    RemoteUserProfileSyncService GetRemoteProfileSyncService()
    {
        if (remoteProfileSyncService != null)
        {
            return remoteProfileSyncService;
        }

        ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null || !settings.IsConfigured)
        {
            throw new InvalidOperationException("Configured backend settings are required for remote profile sync.");
        }

        remoteProfileSyncService = new RemoteUserProfileSyncService(settings);
        return remoteProfileSyncService;
    }

    void InitializeProfileIconState()
    {
        ProfileIcon profileIcon = FindFirstObjectByType<ProfileIcon>(FindObjectsInactive.Include);
        profileIcon?.InitializeIconVisuals();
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
        RequestSave();
        NotifyProfileChanged();
    }

    void RequestSave()
    {
        if (PlayerDataCoordinator.TryRequestExplicitServerSnapshotSave())
        {
            return;
        }

        if (!PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Profile))
        {
            if (ShouldSynchronizeRemoteProfile())
            {
                _ = SaveRemoteProfileWithLoggingAsync();
                return;
            }

            Save();
        }
    }

    async Task SaveRemoteProfileWithLoggingAsync()
    {
        try
        {
            await SaveAsync();
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                "[RemoteUserProfile] Profile save is pending server confirmation and will retry " +
                "with the same command ID.\n" + exception,
                this);
        }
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
