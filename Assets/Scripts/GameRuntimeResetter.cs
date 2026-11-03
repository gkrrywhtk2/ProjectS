using System;
using UnityEngine;

public class GameRuntimeResetter : MonoBehaviour
{
    [Header("Runtime Objects")]
    [SerializeField] private MonsterSpawner monsterSpawner;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Box_Health boxHealth;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillTraitUpgradeManager skillTraitUpgradeManager;
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameTimeManager gameTimeManager;
    [SerializeField] private HeroInGameLevel heroInGameLevel;
    [SerializeField] private GlobalStat globalStat;
    [SerializeField] private ChoiceSkillManager choiceSkillManager;

    [Header("UI")]
    [SerializeField] private GameObject[] lobbyRoots;
    [SerializeField] private GameObject[] playRoots;
    [SerializeField] private GameObject[] closeOnLobbyRoots;
    [SerializeField] private BottomFlushMenuControl bottomFlushMenuControl;
    [SerializeField] private int lobbyTabIndex = 2;

    public int RuntimeResetVersion { get; private set; }
    public event Action RuntimeResetting;

    private void Awake()
    {
        CacheReferences();
    }

    public void ResetForNewGame()
    {
        CacheReferences();
        RuntimeResetVersion++;
        RuntimeResetting?.Invoke();
        boxHealth?.ResetHealth();
        gameTimeManager?.ResetElapsedTime();
        heroInGameLevel?.ResetRuntimeState();
        globalStat?.ResetRuntimeStatsToBase();
        choiceSkillManager?.ResetRerollRuntimeState();
        SkillDamageRuntimeCache.ResetRuntimeData();
    }

    public void EnterPlayMode()
    {
        CacheReferences();
        EnsureDefaultLobbyRoot();
        gameTimeManager?.ResetElapsedTime();
        SetObjectsActive(lobbyRoots, false);
        SetObjectsActive(playRoots, true);
        SetObjectsActive(closeOnLobbyRoots, false);
    }

    public void ResetForBossPreparation() => ResetCombatRuntime();

    public void ResetCombatRuntime()
    {
        CacheReferences();
        gameStateManager?.ReadyGame();
        ClearRuntimeObjects();
        ResetForNewGame();
        ResetSkillState();
    }

    public void ResetToLobby()
    {
        CacheReferences();
        gameStateManager?.ReadyGame();
        ClearRuntimeObjects();
        ResetForNewGame();
        ResetSkillState();
        PlayLoading.PrepareForNextLoading();
        EnterLobbyMode();
    }

    public void EnterLobbyMode()
    {
        if (CombatSessionContext.SuppressLobbyPresentation) return;
        CacheReferences();
        EnsureDefaultLobbyRoot();
        SetObjectsActive(lobbyRoots, true);
        SetObjectsActive(playRoots, false);
        SetObjectsActive(closeOnLobbyRoots, false);
        bottomFlushMenuControl?.FocusIcon(lobbyTabIndex);
    }

    private void ClearRuntimeObjects()
    {
        monsterSpawner?.DespawnAllSpawnedMonsters();
        bulletsPolling?.ClearAllProjectiles();
    }

    private void ResetSkillState()
    {
        skillTraitUpgradeManager?.ResetRuntimeState();
        skillManager?.ResetToBaseUnlockedInactiveState();
        heroManager?.ApplySelectedHeroData();
        ResetSkillRuntimeValues();
    }

    private void ResetSkillRuntimeValues()
    {
        if (skillManager == null)
        {
            return;
        }

        foreach (SkillManager.RuntimeSkillSlot slot in skillManager.RuntimeSkillSlots)
        {
            if (slot == null || slot.RuntimeManagerComponent == null)
            {
                continue;
            }

            slot.RuntimeManagerComponent.SendMessage(
                "ResetRuntimeValues",
                SendMessageOptions.DontRequireReceiver);
        }
    }

    private static void SetObjectsActive(GameObject[] targets, bool isActive)
    {
        if (targets == null)
        {
            return;
        }

        foreach (GameObject target in targets)
        {
            if (target != null && target.activeSelf != isActive)
            {
                target.SetActive(isActive);
            }
        }
    }

    private void CacheReferences()
    {
        if (monsterSpawner == null)
        {
            monsterSpawner = FindFirstObjectByType<MonsterSpawner>();
        }

        if (bulletsPolling == null)
        {
            bulletsPolling = FindFirstObjectByType<BulletsPolling>();
        }

        if (boxHealth == null)
        {
            boxHealth = FindFirstObjectByType<Box_Health>();
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillTraitUpgradeManager == null)
        {
            skillTraitUpgradeManager = FindFirstObjectByType<SkillTraitUpgradeManager>();
        }

        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }

        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }

        if (gameTimeManager == null)
        {
            gameTimeManager = FindFirstObjectByType<GameTimeManager>();
        }

        if (heroInGameLevel == null)
        {
            heroInGameLevel = FindFirstObjectByType<HeroInGameLevel>();
        }

        if (globalStat == null)
        {
            globalStat = FindFirstObjectByType<GlobalStat>();
        }

        if (choiceSkillManager == null)
        {
            choiceSkillManager = FindFirstObjectByType<ChoiceSkillManager>(FindObjectsInactive.Include);
        }

        if (bottomFlushMenuControl == null)
        {
            bottomFlushMenuControl = FindFirstObjectByType<BottomFlushMenuControl>(FindObjectsInactive.Include);
        }
    }

    private void EnsureDefaultLobbyRoot()
    {
        if (lobbyRoots != null && lobbyRoots.Length > 0)
        {
            return;
        }

        GameObject lobby = FindSceneObjectByName("Lobby");
        if (lobby != null)
        {
            lobbyRoots = new[] { lobby };
        }
    }

    private static GameObject FindSceneObjectByName(string objectName)
    {
        Transform[] transforms = Resources.FindObjectsOfTypeAll<Transform>();
        foreach (Transform targetTransform in transforms)
        {
            if (targetTransform == null)
            {
                continue;
            }

            GameObject targetObject = targetTransform.gameObject;
            if (targetObject.scene.IsValid() && targetObject.name == objectName)
            {
                return targetObject;
            }
        }

        return null;
    }
}
