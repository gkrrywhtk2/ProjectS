using System.Collections.Generic;
using UnityEngine;

public class MonsterSpawner : MonoBehaviour
{
    [Header("Shared Monster")]
    [SerializeField] private GameObject monsterPrefab;
    [SerializeField] private Transform monsterRoot;

    // The largest authored wave has 115 monsters. Reserve slots, not GameObjects.
    private const int InitialPoolCapacity = 128;
    private readonly Queue<(Monster_Health health, int returnId)> available = new(InitialPoolCapacity);
    private Transform indexedRoot;
    private bool checkForMissedReturns;

    [Header("Spawn Settings")]
    [SerializeField] private Camera spawnCamera;
    [SerializeField] private StageRuntimeBalanceSettings runtimeBalanceSettings;
    [SerializeField, HideInInspector] private float spawnZ = 0f;
    [SerializeField, HideInInspector, Min(0f)] private float spawnTopOffset = 0.5f;
    [SerializeField, HideInInspector, Range(0f, 0.5f)] private float horizontalViewportPadding = 0.1f;

    public GameObject Spawn(MonsterData monsterData, Vector3 position)
    {
        return Spawn(MonsterSpawnRuntimeStats.FromMonsterData(monsterData), position, Quaternion.identity);
    }

    public Vector3 GetViewportWorldPosition(float viewportX, float viewportY)
    {
        Camera targetCamera = CacheCamera();
        if (targetCamera == null)
            return new Vector3(0f, 3f, EffectiveSpawnZ);

        Vector3 position = targetCamera.ViewportToWorldPoint(new Vector3(
            Mathf.Clamp01(viewportX),
            Mathf.Clamp01(viewportY),
            GetCameraDistance(targetCamera, EffectiveSpawnZ)));
        position.z = EffectiveSpawnZ;
        return position;
    }

    public GameObject SpawnAtRandomScreenWidthPosition(MonsterData monsterData)
    {
        return SpawnAtRandomScreenWidthPosition(MonsterSpawnRuntimeStats.FromMonsterData(monsterData));
    }

    public GameObject SpawnAtRandomScreenWidthPosition(MonsterSpawnRuntimeStats runtimeStats)
    {
        return Spawn(runtimeStats, GetRandomScreenWidthSpawnPosition(), Quaternion.identity);
    }

    public GameObject SpawnAtRandomTopOffscreenPosition(MonsterSpawnRuntimeStats runtimeStats)
    {
        return Spawn(
            runtimeStats,
            GetRandomTopOffscreenSpawnPosition(),
            Quaternion.identity);
    }

    public GameObject Spawn(MonsterData monsterData, Vector3 position, Quaternion rotation)
    {
        return Spawn(MonsterSpawnRuntimeStats.FromMonsterData(monsterData), position, rotation);
    }

    public GameObject Spawn(MonsterSpawnRuntimeStats runtimeStats, Vector3 position, Quaternion rotation)
    {
        MonsterData monsterData = runtimeStats.MonsterData;
        if (monsterData == null)
        {
            Debug.LogError("[MonsterSpawner] MonsterData is missing.");
            return null;
        }

        if (monsterPrefab == null)
        {
            Debug.LogError("[MonsterSpawner] Shared monster prefab is missing.");
            return null;
        }

        Transform parent = monsterRoot != null ? monsterRoot : transform;
        GameObject spawnedMonster = GetOrCreateMonsterInstance(parent);
        spawnedMonster.GetComponent<MonsterColliderOverride>()?.RestoreDefaults();
        spawnedMonster.name = monsterPrefab.name;
        Transform spawnedTransform = spawnedMonster.transform;
        spawnedTransform.SetParent(parent, false);
        spawnedTransform.SetPositionAndRotation(position, rotation);
        ApplyMonsterLayer(spawnedMonster);
        ApplyMonsterData(spawnedMonster, runtimeStats);
        spawnedMonster.SetActive(true);
        ArmDamageVisibilityGate(spawnedMonster);
        if (runtimeStats.Training == null) BattleWaveProgress.RecordSpawn(spawnedMonster);
        return spawnedMonster;
    }

    public void DespawnAllSpawnedMonsters()
    {
        Transform parent = monsterRoot != null ? monsterRoot : transform;
        for (int index = parent.childCount - 1; index >= 0; index--)
        {
            Transform child = parent.GetChild(index);
            if (child != null)
            {
                child.gameObject.SetActive(false);
            }
        }
    }

    public int CountAliveSpawnedMonsters()
    {
        Transform parent = monsterRoot != null ? monsterRoot : transform;
        int aliveCount = 0;
        for (int index = 0; index < parent.childCount; index++)
        {
            Transform child = parent.GetChild(index);
            if (child == null || !child.gameObject.activeInHierarchy)
            {
                continue;
            }

            Monster_Health monsterHealth = child.GetComponentInChildren<Monster_Health>();
            if (monsterHealth != null && !monsterHealth.IsDead)
            {
                aliveCount++;
            }
        }

        return aliveCount;
    }

    public float SumAliveSpawnedMonsterHealth()
    {
        Transform parent = monsterRoot != null ? monsterRoot : transform;
        float totalHealth = 0f;
        for (int index = 0; index < parent.childCount; index++)
        {
            Transform child = parent.GetChild(index);
            if (child == null || !child.gameObject.activeInHierarchy)
            {
                continue;
            }

            Monster_Health monsterHealth = child.GetComponentInChildren<Monster_Health>();
            if (monsterHealth != null && !monsterHealth.IsDead)
            {
                totalHealth += monsterHealth.CurrentHealth;
            }
        }

        return totalHealth;
    }

    public bool TryGetNearestAliveMonster(
        Vector3 origin,
        bool requireDamageable,
        out Transform nearestMonster)
    {
        nearestMonster = null;
        Transform parent = monsterRoot != null ? monsterRoot : transform;
        float nearestSqrDistance = float.PositiveInfinity;

        for (int index = 0; index < parent.childCount; index++)
        {
            Transform child = parent.GetChild(index);
            if (child == null || !child.gameObject.activeInHierarchy)
            {
                continue;
            }

            Monster_Health monsterHealth = child.GetComponentInChildren<Monster_Health>();
            if (monsterHealth == null || monsterHealth.IsDead)
            {
                continue;
            }

            if (requireDamageable && !monsterHealth.CanTakeDamage)
            {
                continue;
            }

            Transform monsterTransform = monsterHealth.transform;
            float sqrDistance = (monsterTransform.position - origin).sqrMagnitude;
            if (sqrDistance >= nearestSqrDistance)
            {
                continue;
            }

            nearestSqrDistance = sqrDistance;
            nearestMonster = monsterTransform;
        }

        return nearestMonster != null;
    }

    private GameObject GetOrCreateMonsterInstance(Transform parent)
    {
        bool parentActive = parent.gameObject.activeInHierarchy;
        if (!parentActive)
            checkForMissedReturns = true;

        if (indexedRoot == parent && TryRent(parent, out GameObject pooled))
            return pooled;

        // Edit mode and inactive parents can suppress OnDisable. Only rescan after
        // missed callbacks or on first use of a root, never on ordinary exhaustion.
        if (indexedRoot != parent || checkForMissedReturns || !Application.isPlaying)
        {
            available.Clear();
            indexedRoot = parent;
            checkForMissedReturns = !parentActive;
            for (int index = 0; index < parent.childCount; index++)
            {
                GameObject instance = parent.GetChild(index).gameObject;
                Monster_Health health = BindToPool(instance);
                if (health != null && !instance.activeSelf)
                    available.Enqueue((health, ++health.PoolReturnId));
            }
            if (TryRent(parent, out pooled))
                return pooled;
        }

        GameObject created = Instantiate(monsterPrefab, parent);
        BindToPool(created);
        return created;
    }

    private bool TryRent(Transform parent, out GameObject instance)
    {
        while (available.Count > 0)
        {
            var (health, returnId) = available.Dequeue();
            if (health == null || health.PoolOwner != this || health.PoolReturnId != returnId)
                continue;

            instance = health.PoolInstance;
            if (instance != null && !instance.activeSelf && instance.transform.parent == parent)
                return true;
        }

        instance = null;
        return false;
    }

    private Monster_Health BindToPool(GameObject instance)
    {
        Monster_Health health = instance.GetComponentInChildren<Monster_Health>(true);
        if (health != null)
        {
            health.PoolOwner = this;
            health.PoolInstance = instance;
        }
        return health;
    }

    internal void OnMonsterDisabled(Monster_Health health)
    {
        GameObject instance = health.PoolInstance;
        if (instance == null || indexedRoot == null || instance.transform.parent != indexedRoot)
            return;

        if (instance.activeSelf)
        {
            // A parent was disabled. Children may now change state without callbacks.
            if (!instance.activeInHierarchy)
                checkForMissedReturns = true;
            return;
        }

        // A direct SetActive(true/false) cycle must invalidate the older FIFO slot.
        available.Enqueue((health, ++health.PoolReturnId));
    }

    private void ApplyMonsterData(GameObject monsterObject, MonsterSpawnRuntimeStats runtimeStats)
    {
        if (monsterObject == null || !runtimeStats.IsValid)
        {
            return;
        }

        MonsterData monsterData = runtimeStats.MonsterData;
        ResetTraitRuntimes(monsterObject);
        MonsterRuntime monsterRuntime = monsterObject.GetComponentInChildren<MonsterRuntime>(true);
        if (monsterRuntime != null)
        {
            monsterRuntime.Initialize(runtimeStats);
            return;
        }

        monsterObject.transform.localScale = monsterData.MonsterScale;

        Monster_Health monsterHealth = monsterObject.GetComponentInChildren<Monster_Health>(true);
        if (monsterHealth != null)
        {
            monsterHealth.Initialize(monsterData, runtimeStats.MaxHealth, true, runtimeStats.SplitDepth, runtimeStats.Training);
        }

        MonsterStatusEffectProfile statusEffectProfile = monsterObject.GetComponentInChildren<MonsterStatusEffectProfile>(true);
        if (statusEffectProfile != null)
        {
            statusEffectProfile.ApplyRulesFromMonsterData(monsterData);
        }

        MonsterVisual monsterVisual = monsterObject.GetComponentInChildren<MonsterVisual>(true);
        if (monsterVisual != null)
        {
            monsterVisual.SetAnimatorController(monsterData.AnimatorController);
        }

        MonsterMovement monsterMovement = monsterObject.GetComponentInChildren<MonsterMovement>(true);
        if (monsterMovement != null)
        {
            monsterMovement.SetMonsterData(monsterData);
            if (runtimeStats.Training != null) monsterMovement.SetRuntimeMoveSpeed(runtimeStats.Training.Speed);
        }

        MonsterAttack monsterAttack = monsterObject.GetComponentInChildren<MonsterAttack>(true);
        if (monsterAttack != null)
        {
            monsterAttack.SetMonsterData(monsterData);
            if (runtimeStats.Training != null) monsterAttack.SetRuntimeAttackPower(runtimeStats.Training.Attack);
        }

        ApplySpawnTraits(monsterObject, runtimeStats, monsterHealth, monsterMovement, monsterAttack);
    }

    private static void ApplySpawnTraits(
        GameObject monsterObject,
        MonsterSpawnRuntimeStats runtimeStats,
        Monster_Health monsterHealth,
        MonsterMovement monsterMovement,
        MonsterAttack monsterAttack)
    {
        MonsterData monsterData = runtimeStats.MonsterData;
        if (monsterObject == null || monsterData?.Traits == null || runtimeStats.Training != null)
        {
            return;
        }

        MonsterSpawnContext context = new(
            monsterObject,
            monsterData,
            monsterHealth,
            monsterMovement,
            monsterAttack,
            runtimeStats);
        foreach (MonsterTraitSO trait in monsterData.Traits)
        {
            if (trait == null)
            {
                continue;
            }

            trait.OnSpawn(context);
        }
    }

    private static void ResetTraitRuntimes(GameObject monsterObject)
    {
        if (monsterObject == null)
        {
            return;
        }

        MonoBehaviour[] behaviours = monsterObject.GetComponentsInChildren<MonoBehaviour>(true);
        foreach (MonoBehaviour behaviour in behaviours)
        {
            if (behaviour is IMonsterTraitRuntime traitRuntime)
            {
                traitRuntime.ResetTraitRuntime();
            }
        }
    }

    private static void ApplyMonsterLayer(GameObject monsterObject)
    {
        int monsterLayer = LayerMask.NameToLayer("Monster");
        if (monsterLayer < 0 || monsterObject == null)
        {
            return;
        }

        Transform[] childTransforms = monsterObject.GetComponentsInChildren<Transform>(true);
        foreach (Transform childTransform in childTransforms)
        {
            childTransform.gameObject.layer = monsterLayer;
        }
    }

    private static void ArmDamageVisibilityGate(GameObject monsterObject)
    {
        if (monsterObject == null)
        {
            return;
        }

        MonsterDamageVisibilityGate visibilityGate = monsterObject.GetComponentInChildren<MonsterDamageVisibilityGate>(true);
        if (visibilityGate != null)
        {
            // A rental under an inactive pool root must wait for OnEnable to start the coroutine.
            if (visibilityGate.gameObject.activeInHierarchy)
                visibilityGate.Arm();
            else
                visibilityGate.enabled = true;
        }
    }

    private Vector3 GetRandomScreenWidthSpawnPosition()
    {
        Camera targetCamera = CacheCamera();
        if (targetCamera == null)
        {
            return new Vector3(
                0f,
                transform.position.y + Random.Range(EffectiveTopOffsetMin, EffectiveTopOffsetMax),
                EffectiveSpawnZ);
        }

        float viewportX = Random.Range(EffectiveHorizontalViewportPadding, 1f - EffectiveHorizontalViewportPadding);
        float cameraDistance = GetCameraDistance(targetCamera, EffectiveSpawnZ);

        Vector3 viewportPosition = new Vector3(viewportX, 1f, cameraDistance);
        Vector3 worldPosition = targetCamera.ViewportToWorldPoint(viewportPosition);
        worldPosition.y += Random.Range(EffectiveTopOffsetMin, EffectiveTopOffsetMax);
        worldPosition.z = EffectiveSpawnZ;
        return worldPosition;
    }

    private Vector3 GetRandomTopOffscreenSpawnPosition()
    {
        Camera targetCamera = CacheCamera();
        if (targetCamera == null)
        {
            return new Vector3(
                0f,
                transform.position.y + Random.Range(EffectiveTopOffsetMin, EffectiveTopOffsetMax),
                EffectiveSpawnZ);
        }

        float viewportX = Random.Range(EffectiveHorizontalViewportPadding, 1f - EffectiveHorizontalViewportPadding);
        float cameraDistance = GetCameraDistance(targetCamera, EffectiveSpawnZ);

        Vector3 viewportPosition = new Vector3(viewportX, 1f, cameraDistance);
        Vector3 worldPosition = targetCamera.ViewportToWorldPoint(viewportPosition);
        worldPosition.y += Random.Range(EffectiveTopOffsetMin, EffectiveTopOffsetMax);
        worldPosition.z = EffectiveSpawnZ;
        return worldPosition;
    }

    private float EffectiveHorizontalViewportPadding => runtimeBalanceSettings != null
        ? runtimeBalanceSettings.HorizontalViewportPadding
        : Mathf.Clamp(horizontalViewportPadding, 0f, 0.5f);

    private float EffectiveTopOffsetMin => runtimeBalanceSettings != null
        ? runtimeBalanceSettings.TopOffsetMin
        : Mathf.Max(0f, spawnTopOffset);

    private float EffectiveTopOffsetMax => runtimeBalanceSettings != null
        ? runtimeBalanceSettings.TopOffsetMax
        : Mathf.Max(EffectiveTopOffsetMin, spawnTopOffset);

    private float EffectiveSpawnZ => runtimeBalanceSettings != null
        ? runtimeBalanceSettings.SpawnZ
        : spawnZ;

    private float GetCameraDistance(Camera targetCamera, float targetZ)
    {
        if (targetCamera.orthographic)
        {
            return Mathf.Abs(targetCamera.transform.position.z - targetZ);
        }

        return Mathf.Abs(targetZ - targetCamera.transform.position.z);
    }

    private Camera CacheCamera()
    {
        if (spawnCamera == null)
        {
            spawnCamera = Camera.main;
        }

        return spawnCamera;
    }

    private void OnValidate()
    {
        spawnTopOffset = Mathf.Max(0f, spawnTopOffset);
    }
}
