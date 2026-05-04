using System.Collections;
using UnityEngine;

public class MonsterManager : MonoBehaviour
{
    [SerializeField] private MonsterData[] monsterDatas;
    [SerializeField] private MonsterSpawner monsterSpawner;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private int defaultSpawnMonsterIndex;
    [SerializeField] private float autoSpawnInterval = 5f;

    private Coroutine autoSpawnCoroutine;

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

    public int SpawnConfiguredMonsters(int index)
    {
        MonsterData monsterData = GetMonsterData(index);
        if (monsterData == null || monsterSpawner == null)
        {
            return 0;
        }

        return monsterSpawner.SpawnConfiguredMonsters(monsterData);
    }

    public void StartSpawnFromButton()
    {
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
            SpawnConfiguredMonsters(defaultSpawnMonsterIndex);
            yield return new WaitForSeconds(autoSpawnInterval);
        }

        autoSpawnCoroutine = null;
    }

    private void OnDisable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }

        StopAutoSpawn();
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
