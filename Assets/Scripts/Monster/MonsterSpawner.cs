using UnityEngine;

public class MonsterSpawner : MonoBehaviour
{
    [Header("Shared Monster")]
    [SerializeField] private GameObject monsterPrefab;
    [SerializeField] private Transform monsterRoot;

    [Header("Spawn Settings")]
    [SerializeField] private Camera spawnCamera;
    [SerializeField, Range(0, 100)] private int spawnCount = 1;
    [SerializeField] private float spawnY = 5f;
    [SerializeField] private float spawnZ = 0f;
    [SerializeField, Range(0f, 0.5f)] private float horizontalViewportPadding = 0.05f;

    public GameObject Spawn(MonsterData monsterData, Vector3 position)
    {
        return Spawn(monsterData, position, Quaternion.identity);
    }

    public int SpawnConfiguredMonsters(MonsterData monsterData)
    {
        if (monsterData == null)
        {
            Debug.LogError("[MonsterSpawner] MonsterData is missing.");
            return 0;
        }

        int spawnedCount = 0;
        for (int index = 0; index < spawnCount; index++)
        {
            Vector3 spawnPosition = GetRandomScreenWidthSpawnPosition();
            if (Spawn(monsterData, spawnPosition) != null)
            {
                spawnedCount++;
            }
        }

        return spawnedCount;
    }

    public GameObject Spawn(MonsterData monsterData, Vector3 position, Quaternion rotation)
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
        GameObject spawnedMonster = Instantiate(monsterPrefab, position, rotation, parent);
        ApplyMonsterLayer(spawnedMonster);
        ApplyMonsterData(spawnedMonster, monsterData);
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
                Destroy(child.gameObject);
            }
        }
    }

    private void ApplyMonsterData(GameObject monsterObject, MonsterData monsterData)
    {
        if (monsterObject == null || monsterData == null)
        {
            return;
        }

        Monster_Health monsterHealth = monsterObject.GetComponentInChildren<Monster_Health>();
        if (monsterHealth != null)
        {
            monsterHealth.SetMonsterData(monsterData);
        }

        MonsterVisual monsterVisual = monsterObject.GetComponentInChildren<MonsterVisual>();
        if (monsterVisual != null)
        {
            monsterVisual.SetAnimatorController(monsterData.AnimatorController);
        }

        MonsterMovement monsterMovement = monsterObject.GetComponentInChildren<MonsterMovement>();
        if (monsterMovement != null)
        {
            monsterMovement.SetMonsterData(monsterData);
        }

        MonsterAttack monsterAttack = monsterObject.GetComponentInChildren<MonsterAttack>();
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

    private Vector3 GetRandomScreenWidthSpawnPosition()
    {
        Camera targetCamera = CacheCamera();
        if (targetCamera == null)
        {
            return new Vector3(0f, spawnY, spawnZ);
        }

        float viewportX = Random.Range(horizontalViewportPadding, 1f - horizontalViewportPadding);
        float viewportY = GetViewportY(targetCamera);
        float cameraDistance = GetCameraDistance(targetCamera, spawnZ);

        Vector3 viewportPosition = new Vector3(viewportX, viewportY, cameraDistance);
        Vector3 worldPosition = targetCamera.ViewportToWorldPoint(viewportPosition);
        worldPosition.y = spawnY;
        worldPosition.z = spawnZ;
        return worldPosition;
    }

    private float GetViewportY(Camera targetCamera)
    {
        if (targetCamera.orthographic)
        {
            return 0.5f;
        }

        Vector3 viewportReference = targetCamera.WorldToViewportPoint(new Vector3(0f, spawnY, spawnZ));
        return viewportReference.y;
    }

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
}
