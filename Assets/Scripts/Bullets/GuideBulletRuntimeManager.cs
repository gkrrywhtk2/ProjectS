using System.Collections.Generic;
using UnityEngine;

public class GuideBulletRuntimeManager : MonoBehaviour
{
    const int DefaultMonsterLayerMask = 1 << 6;

    [Header("Guide")]
    [SerializeField] private bool guideEnabled = true;
    [SerializeField] private GameStateManager gameStateManager;

    [Header("Fire References")]
    [SerializeField] private GameObject guideBulletPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;

    [Header("Guide Stats")]
    [SerializeField] private int initialPoolSize = 8;
    [SerializeField] private float maxDistance = 12f;
    [SerializeField] private float startOffset = 0.5f;
    [SerializeField] private float guideSpacing = 0.45f;
    [SerializeField] private float guideScrollSpeed = 2f;
    [SerializeField] private Vector3 projectileScale = Vector3.one * 0.3f;
    [SerializeField] private LayerMask blockingLayers = DefaultMonsterLayerMask;

    readonly List<GuideBullet> activeGuideBullets = new();
    float guideScrollOffset;
    GameObject activeGuideBulletPrefab;

    void Awake()
    {
        CacheReferences();
    }

    void OnDisable()
    {
        ClearActiveGuideBullets();
    }

    void Update()
    {
        if (!CanRun())
        {
            ClearActiveGuideBullets();
            return;
        }

        AdvanceGuideScroll();
        RefreshGuide();
    }

    public void SetGuideEnabled(bool value)
    {
        guideEnabled = value;
        if (!guideEnabled)
        {
            guideScrollOffset = 0f;
            ClearActiveGuideBullets();
        }
    }

    public bool IsGuideEnabled()
    {
        return guideEnabled;
    }

    bool CanRun()
    {
        if (!guideEnabled || guideBulletPrefab == null || bulletsPolling == null)
        {
            return false;
        }

        return gameStateManager == null || gameStateManager.IsPlaying;
    }

    void RefreshGuide()
    {
        if (activeGuideBulletPrefab != null && activeGuideBulletPrefab != guideBulletPrefab)
        {
            ClearActiveGuideBullets();
        }

        Transform fireTransform = muzzle != null ? muzzle : transform;
        Vector2 origin = fireTransform.position;
        Vector2 direction = ((Vector2)fireTransform.up).normalized;
        float guideDistance = GetGuideDistance(origin, direction);

        if (guideDistance <= startOffset)
        {
            ReleaseActiveGuideBulletsFrom(0);
            return;
        }

        int guideIndex = 0;
        float firstDistance = startOffset + guideScrollOffset;
        for (float distance = firstDistance; distance <= guideDistance; distance += guideSpacing)
        {
            Vector3 guidePosition = origin + direction * distance;
            GuideBullet guideBullet = GetOrSpawnGuideBullet(guideIndex, guidePosition, direction);
            if (guideBullet != null)
            {
                guideBullet.SetPose(guidePosition, direction, projectileScale);
                guideIndex++;
            }
        }

        ReleaseActiveGuideBulletsFrom(guideIndex);
    }

    GuideBullet GetOrSpawnGuideBullet(int guideIndex, Vector3 position, Vector2 direction)
    {
        if (guideIndex < activeGuideBullets.Count)
        {
            GuideBullet existingGuideBullet = activeGuideBullets[guideIndex];
            if (existingGuideBullet != null)
            {
                return existingGuideBullet;
            }
        }

        GuideBulletSpawnContext spawnContext = new(
            guideBulletPrefab,
            position,
            direction,
            projectileScale);

        GuideBullet guideBullet = bulletsPolling.SpawnGuideBullet(initialPoolSize, spawnContext);
        if (guideBullet != null)
        {
            activeGuideBulletPrefab = guideBulletPrefab;
            if (guideIndex < activeGuideBullets.Count)
            {
                activeGuideBullets[guideIndex] = guideBullet;
            }
            else
            {
                activeGuideBullets.Add(guideBullet);
            }
        }

        return guideBullet;
    }

    void AdvanceGuideScroll()
    {
        if (guideSpacing <= 0f)
        {
            guideScrollOffset = 0f;
            return;
        }

        guideScrollOffset = Mathf.Repeat(
            guideScrollOffset + guideScrollSpeed * Time.deltaTime,
            guideSpacing);
    }

    float GetGuideDistance(Vector2 origin, Vector2 direction)
    {
        RaycastHit2D hit = Physics2D.Raycast(origin, direction, maxDistance, blockingLayers);
        return hit.collider != null ? hit.distance : maxDistance;
    }

    void ClearActiveGuideBullets()
    {
        ReleaseActiveGuideBulletsFrom(0);
    }

    void ReleaseActiveGuideBulletsFrom(int startIndex)
    {
        for (int index = 0; index < activeGuideBullets.Count; index++)
        {
            if (index < startIndex)
            {
                continue;
            }

            GuideBullet guideBullet = activeGuideBullets[index];
            if (guideBullet == null)
            {
                continue;
            }

            guideBullet.ResetVisual();
            if (bulletsPolling != null && activeGuideBulletPrefab != null)
            {
                bulletsPolling.ReleaseGuideBullet(guideBullet, activeGuideBulletPrefab);
            }
            else
            {
                guideBullet.BulletObject.SetActive(false);
            }
        }

        if (startIndex <= 0)
        {
            activeGuideBullets.Clear();
            activeGuideBulletPrefab = null;
            return;
        }

        if (startIndex < activeGuideBullets.Count)
        {
            activeGuideBullets.RemoveRange(startIndex, activeGuideBullets.Count - startIndex);
        }
    }

    void Reset()
    {
        CacheReferences();
    }

    void OnValidate()
    {
        initialPoolSize = Mathf.Max(0, initialPoolSize);
        maxDistance = Mathf.Max(0f, maxDistance);
        startOffset = Mathf.Max(0f, startOffset);
        guideSpacing = Mathf.Max(0.05f, guideSpacing);
        guideScrollSpeed = Mathf.Max(0f, guideScrollSpeed);
        projectileScale.x = Mathf.Max(0f, projectileScale.x);
        projectileScale.y = Mathf.Max(0f, projectileScale.y);
        projectileScale.z = Mathf.Max(0f, projectileScale.z);
    }

    void CacheReferences()
    {
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }

        if (bulletsPolling == null)
        {
            bulletsPolling = FindFirstObjectByType<BulletsPolling>();
        }
    }
}
