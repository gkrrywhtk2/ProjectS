using UnityEngine;

public class MonsterSortingOrder : MonoBehaviour
{
    [SerializeField] private int baseSortingOrder;
    [SerializeField] private Transform sortPivot;
    [SerializeField] private Camera sortingCamera;
    [SerializeField, Min(1f)] private float ySortScale = 1000f;
    [SerializeField, Min(1)] private int yBucketOrderStep = 10;
    [SerializeField, Min(1)] private int tieBreakerSlots = 10;
    [SerializeField, HideInInspector] private int spawnTieBreaker = -1;

    private static int nextSpawnTieBreaker;

    private SpriteRenderer[] spriteRenderers;
    private int[] relativeSortingOrders;
    private int[] originalRelativeSortingOrders;
    private int lastAppliedSortingOrder = int.MinValue;
    private Camera cachedSortingCamera;

    private void Awake()
    {
        CacheSpriteRenderers();
    }

    private void OnEnable()
    {
        NormalizeSettings();
        AssignTieBreaker();
        CacheSpriteRenderers();
        ApplySortingOrder(force: true);
    }

    private void OnDisable()
    {
        ReleaseTieBreaker();
        lastAppliedSortingOrder = int.MinValue;
    }

    private void LateUpdate()
    {
        ApplySortingOrder(force: false);
    }

    public void RefreshSortingOrder()
    {
        NormalizeSettings();
        CacheSpriteRenderers();
        ApplySortingOrder(force: true);
    }

    private void OnValidate()
    {
        NormalizeSettings();
    }

    private void NormalizeSettings()
    {
        ySortScale = Mathf.Max(1f, ySortScale);
        yBucketOrderStep = Mathf.Max(1, yBucketOrderStep);
        tieBreakerSlots = Mathf.Clamp(tieBreakerSlots, 1, yBucketOrderStep);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        nextSpawnTieBreaker = 0;
    }

    private void CacheSpriteRenderers()
    {
        SpriteRenderer[] cachedRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        if (cachedRenderers == null || cachedRenderers.Length == 0)
        {
            spriteRenderers = cachedRenderers;
            relativeSortingOrders = null;
            return;
        }

        if (IsSameRendererSet(cachedRenderers) && relativeSortingOrders != null)
        {
            return;
        }

        spriteRenderers = cachedRenderers;
        if (originalRelativeSortingOrders == null || originalRelativeSortingOrders.Length != spriteRenderers.Length)
        {
            originalRelativeSortingOrders = new int[spriteRenderers.Length];
            for (int index = 0; index < spriteRenderers.Length; index++)
            {
                originalRelativeSortingOrders[index] = spriteRenderers[index] != null
                    ? spriteRenderers[index].sortingOrder - baseSortingOrder
                    : 0;
            }
        }

        relativeSortingOrders = new int[originalRelativeSortingOrders.Length];
        for (int index = 0; index < spriteRenderers.Length; index++)
        {
            relativeSortingOrders[index] = originalRelativeSortingOrders[index];
        }
    }

    private void ApplySortingOrder(bool force)
    {
        if (spriteRenderers == null || spriteRenderers.Length == 0)
        {
            return;
        }

        int sortingOrder = CalculateSortingOrder();
        if (!force && sortingOrder == lastAppliedSortingOrder)
        {
            return;
        }

        for (int index = 0; index < spriteRenderers.Length; index++)
        {
            if (spriteRenderers[index] != null)
            {
                spriteRenderers[index].sortingOrder = sortingOrder + relativeSortingOrders[index];
            }
        }

        lastAppliedSortingOrder = sortingOrder;
    }

    private int CalculateSortingOrder()
    {
        int yOrder = Mathf.RoundToInt(GetSortDepth() * ySortScale);
        return baseSortingOrder + (yOrder * yBucketOrderStep) + spawnTieBreaker;
    }

    private Vector3 GetSortPosition()
    {
        return sortPivot != null ? sortPivot.position : transform.position;
    }

    private float GetSortDepth()
    {
        Vector3 sortPosition = GetSortPosition();
        Camera camera = CacheSortingCamera();
        if (camera == null)
        {
            return -sortPosition.y;
        }

        Vector3 viewportPosition = camera.WorldToViewportPoint(sortPosition);
        return 1f - viewportPosition.y;
    }

    private Camera CacheSortingCamera()
    {
        if (sortingCamera != null)
        {
            return sortingCamera;
        }

        if (cachedSortingCamera == null)
        {
            cachedSortingCamera = Camera.main;
        }

        return cachedSortingCamera;
    }

    private void AssignTieBreaker()
    {
        if (spawnTieBreaker >= 0 && spawnTieBreaker < tieBreakerSlots)
        {
            return;
        }

        spawnTieBreaker = GetNextTieBreaker(tieBreakerSlots);
    }

    private void ReleaseTieBreaker()
    {
        spawnTieBreaker = -1;
    }

    private static int GetNextTieBreaker(int tieBreakerSlots)
    {
        int tieBreaker = nextSpawnTieBreaker % tieBreakerSlots;
        nextSpawnTieBreaker = (nextSpawnTieBreaker + 1) % tieBreakerSlots;
        return tieBreaker;
    }

    private bool IsSameRendererSet(SpriteRenderer[] cachedRenderers)
    {
        if (spriteRenderers == null || cachedRenderers == null || spriteRenderers.Length != cachedRenderers.Length)
        {
            return false;
        }

        for (int index = 0; index < spriteRenderers.Length; index++)
        {
            if (spriteRenderers[index] != cachedRenderers[index])
            {
                return false;
            }
        }

        return true;
    }
}
