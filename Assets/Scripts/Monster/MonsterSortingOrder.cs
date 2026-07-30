using UnityEngine;
using UnityEngine.Serialization;

public class MonsterSortingOrder : MonoBehaviour
{
    [SerializeField] private int baseSortingOrder;
    [SerializeField] private Transform sortPivot;
    [SerializeField] private Camera sortingCamera;
    [FormerlySerializedAs("yBucketOrderStep")]
    [SerializeField, Min(1)] private int orderStep = 10;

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
        CacheSpriteRenderers();
        MonsterSortingOrderManager.Register(this);
    }

    private void OnDisable()
    {
        MonsterSortingOrderManager.Unregister(this);
        lastAppliedSortingOrder = int.MinValue;
    }

    public void RefreshSortingOrder()
    {
        NormalizeSettings();
        CacheSpriteRenderers();
        MonsterSortingOrderManager.ApplyNow();
    }

    private void OnValidate()
    {
        NormalizeSettings();
    }

    private void NormalizeSettings()
    {
        orderStep = Mathf.Max(1, orderStep);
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

    internal int BaseSortingOrder => baseSortingOrder;
    internal int OrderStep => Mathf.Max(1, orderStep);
    internal int StableSortIndex { get; set; } = -1;
    internal float SortDepth => GetSortDepth();

    internal void ApplySortingOrder(int sortingOrder, bool force)
    {
        if (spriteRenderers == null || spriteRenderers.Length == 0)
        {
            return;
        }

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
