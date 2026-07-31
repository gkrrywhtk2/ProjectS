using UnityEngine;

public class MonsterSpawner : MonoBehaviour
{
    [Header("Shared Monster")]
    [SerializeField] private GameObject monsterPrefab;
    [SerializeField] private Transform monsterRoot;

    [Header("Spawn Settings")]
    [SerializeField] private Camera spawnCamera;
    [SerializeField] private StageRuntimeBalanceSettings runtimeBalanceSettings;
    [SerializeField, HideInInspector] private float spawnZ = 0f;
    [SerializeField, HideInInspector, Min(0f)] private float spawnTopOffset = 0.5f;
    [SerializeField, HideInInspector, Range(0f, 0.5f)] private float horizontalViewportPadding = 0.1f;

    public GameObject Spawn(MonsterData monsterData, Vector3 position)
    {
        return Spawn(monsterData, position, Quaternion.identity, 0f);
    }

    public GameObject SpawnAtRandomScreenWidthPosition(MonsterData monsterData)
    {
        return SpawnAtRandomScreenWidthPosition(monsterData, 0f);
    }

    public GameObject SpawnAtRandomScreenWidthPosition(MonsterData monsterData, float baseHealthPlus)
    {
        return Spawn(monsterData, GetRandomScreenWidthSpawnPosition(), Quaternion.identity, baseHealthPlus);
    }

    public GameObject SpawnAtRandomTopOffscreenPosition(MonsterData monsterData, float baseHealthPlus)
    {
        return Spawn(
            monsterData,
            GetRandomTopOffscreenSpawnPosition(),
            Quaternion.identity,
            baseHealthPlus);
    }

    public GameObject Spawn(MonsterData monsterData, Vector3 position, Quaternion rotation)
    {
        return Spawn(monsterData, position, rotation, 0f);
    }

    public GameObject Spawn(MonsterData monsterData, Vector3 position, Quaternion rotation, float baseHealthPlus)
    {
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
        Transform spawnedTransform = spawnedMonster.transform;
        spawnedTransform.SetParent(parent, false);
        spawnedTransform.SetPositionAndRotation(position, rotation);
        ApplyMonsterLayer(spawnedMonster);
        ApplyMonsterData(spawnedMonster, monsterData, baseHealthPlus);
        spawnedMonster.SetActive(true);
        ArmDamageVisibilityGate(spawnedMonster);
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
        for (int index = 0; index < parent.childCount; index++)
        {
            Transform child = parent.GetChild(index);
            if (child != null
                && !child.gameObject.activeSelf
                && child.GetComponentInChildren<Monster_Health>(true) != null)
            {
                return child.gameObject;
            }
        }

        return Instantiate(monsterPrefab, parent);
    }

    private void ApplyMonsterData(GameObject monsterObject, MonsterData monsterData, float baseHealthPlus)
    {
        if (monsterObject == null || monsterData == null)
        {
            return;
        }

        MonsterRuntime monsterRuntime = monsterObject.GetComponentInChildren<MonsterRuntime>(true);
        if (monsterRuntime != null)
        {
            monsterRuntime.Initialize(monsterData, baseHealthPlus);
            return;
        }

        monsterObject.transform.localScale = monsterData.MonsterScale;

        Monster_Health monsterHealth = monsterObject.GetComponentInChildren<Monster_Health>(true);
        if (monsterHealth != null)
        {
            monsterHealth.SetMonsterData(monsterData, true, baseHealthPlus);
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
        }

        MonsterAttack monsterAttack = monsterObject.GetComponentInChildren<MonsterAttack>(true);
        if (monsterAttack != null)
        {
            monsterAttack.SetMonsterData(monsterData);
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
            visibilityGate.Arm();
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
