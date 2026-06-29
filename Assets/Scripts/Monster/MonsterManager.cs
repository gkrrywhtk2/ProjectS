using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MonsterManager : MonoBehaviour
{
    [SerializeField] private MonsterData[] monsterDatas;
    [SerializeField] private MonsterSpawner monsterSpawner;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private int defaultSpawnMonsterIndex;
    [SerializeField] private float autoSpawnInterval = 5f;
    [SerializeField, Min(0f)] private float minimumProfileSpawnInterval = 0.05f;

    private Coroutine autoSpawnCoroutine;
    private StageSpawnProfile currentSpawnProfile;
    private float currentProfileElapsedSeconds;

    public MonsterData[] MonsterDatas => monsterDatas;

    private void Awake()
    {
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }
    }

    private void OnEnable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged += HandleGameStateChanged;
        }
    }

    public void SpawnMonster(int index, Transform spawnPoint)
    {
        MonsterData monsterData = GetMonsterData(index);
        if (monsterData == null || monsterSpawner == null)
        {
            return;
        }

        Vector3 spawnPosition = spawnPoint != null ? spawnPoint.position : transform.position;
        monsterSpawner.Spawn(monsterData, spawnPosition);
    }

    public GameObject SpawnMonster(MonsterData monsterData, Transform spawnPoint)
    {
        if (monsterData == null || monsterSpawner == null)
        {
            return null;
        }

        Vector3 spawnPosition = spawnPoint != null ? spawnPoint.position : transform.position;
        return monsterSpawner.Spawn(monsterData, spawnPosition);
    }

    public void ApplyStageSpawnProfile(StageSpawnProfile profile)
    {
        currentSpawnProfile = profile;
        currentProfileElapsedSeconds = 0f;
    }

    public void StartSpawnFromButton()
    {
        ApplyStageSpawnProfile(null);

        if (gameStateManager != null && !gameStateManager.IsPlaying)
        {
            gameStateManager.StartGame();
        }

        StartAutoSpawn();
    }

    private void StartAutoSpawn()
    {
        if (autoSpawnCoroutine != null || (gameStateManager != null && !gameStateManager.IsPlaying))
        {
            return;
        }

        autoSpawnCoroutine = StartCoroutine(AutoSpawnRoutine());
    }

    private IEnumerator AutoSpawnRoutine()
    {
        while (gameStateManager == null || gameStateManager.IsPlaying)
        {
            if (HasUsableSpawnProfile())
            {
                StageSpawnProfile spawnProfile = currentSpawnProfile;
                float windowSeconds = spawnProfile.SpawnWindowSeconds;
                yield return SpawnProfileWindow(spawnProfile, windowSeconds, currentProfileElapsedSeconds);
                currentProfileElapsedSeconds += windowSeconds;
            }
            else
            {
                SpawnDefaultMonster();
                yield return new WaitForSeconds(autoSpawnInterval);
            }
        }

        autoSpawnCoroutine = null;
    }

    private IEnumerator SpawnProfileWindow(
        StageSpawnProfile spawnProfile,
        float windowSeconds,
        float windowStartElapsedSeconds)
    {
        int spawnCount = spawnProfile.GetRandomSpawnCount(windowStartElapsedSeconds);
        if (spawnCount <= 0)
        {
            yield return new WaitForSeconds(windowSeconds);
            yield break;
        }

        List<float> spawnDelays = CreateSortedSpawnDelays(spawnCount, windowSeconds);
        float previousDelay = 0f;
        for (int index = 0; index < spawnDelays.Count; index++)
        {
            float delay = spawnDelays[index];
            float waitSeconds = Mathf.Max(0f, delay - previousDelay);
            if (waitSeconds > 0f)
            {
                yield return new WaitForSeconds(waitSeconds);
            }

            float spawnElapsedSeconds = windowStartElapsedSeconds + delay;
            MonsterData monsterData = spawnProfile.GetRandomMonsterData(spawnElapsedSeconds);
            if (monsterData != null && monsterSpawner != null)
            {
                monsterSpawner.SpawnAtRandomScreenWidthPosition(
                    monsterData,
                    spawnProfile.GetMonsterHealthPlus(monsterData, spawnElapsedSeconds));
            }

            previousDelay = delay;
        }

        float remainingWindowSeconds = Mathf.Max(0f, windowSeconds - previousDelay);
        if (remainingWindowSeconds > 0f)
        {
            yield return new WaitForSeconds(remainingWindowSeconds);
        }
    }

    private List<float> CreateSortedSpawnDelays(int spawnCount, float windowSeconds)
    {
        List<float> spawnDelays = new(spawnCount);
        if (spawnCount <= 0)
        {
            return spawnDelays;
        }

        float clampedWindowSeconds = Mathf.Max(0f, windowSeconds);
        float minInterval = Mathf.Max(0f, minimumProfileSpawnInterval);
        if (spawnCount == 1)
        {
            spawnDelays.Add(Random.Range(0f, clampedWindowSeconds));
            return spawnDelays;
        }

        if (minInterval > 0f && minInterval * (spawnCount - 1) <= clampedWindowSeconds)
        {
            float randomWindowSeconds = clampedWindowSeconds - minInterval * (spawnCount - 1);
            for (int index = 0; index < spawnCount; index++)
            {
                spawnDelays.Add(Random.Range(0f, randomWindowSeconds));
            }

            spawnDelays.Sort();
            for (int index = 0; index < spawnDelays.Count; index++)
            {
                spawnDelays[index] += minInterval * index;
            }

            return spawnDelays;
        }

        for (int index = 0; index < spawnCount; index++)
        {
            spawnDelays.Add(clampedWindowSeconds * index / spawnCount);
        }

        return spawnDelays;
    }

    private bool HasUsableSpawnProfile()
    {
        return currentSpawnProfile != null
            && currentSpawnProfile.Monsters != null
            && currentSpawnProfile.Monsters.Count > 0;
    }

    private void SpawnDefaultMonster()
    {
        MonsterData monsterData = GetMonsterData(defaultSpawnMonsterIndex);
        if (monsterData == null || monsterSpawner == null)
        {
            return;
        }

        monsterSpawner.SpawnAtRandomScreenWidthPosition(monsterData);
    }

    private void OnDisable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }

        StopAutoSpawn();
    }

    private void OnValidate()
    {
        autoSpawnInterval = Mathf.Max(0f, autoSpawnInterval);
        minimumProfileSpawnInterval = Mathf.Max(0f, minimumProfileSpawnInterval);
    }

    private void OnDestroy()
    {
        StopAutoSpawn();
    }

    private void StopAutoSpawn()
    {
        if (autoSpawnCoroutine == null)
        {
            return;
        }

        StopCoroutine(autoSpawnCoroutine);
        autoSpawnCoroutine = null;
    }

    private void HandleGameStateChanged(GameState state)
    {
        if (state == GameState.Playing)
        {
            StartAutoSpawn();
            return;
        }

        StopAutoSpawn();
    }

    public MonsterData GetMonsterData(int index)
    {
        if (monsterDatas == null || index < 0 || index >= monsterDatas.Length)
        {
            Debug.LogWarning($"[MonsterManager] MonsterData index out of range: {index}");
            return null;
        }

        return monsterDatas[index];
    }

    public MonsterData GetRandomMonsterData()
    {
        if (monsterDatas == null || monsterDatas.Length == 0)
        {
            Debug.LogWarning("[MonsterManager] No MonsterData configured.");
            return null;
        }

        int randomIndex = Random.Range(0, monsterDatas.Length);
        return monsterDatas[randomIndex];
    }
}
