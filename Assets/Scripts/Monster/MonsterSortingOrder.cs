using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Serialization;

public class MonsterSortingOrder : MonoBehaviour
{
    [SerializeField] private int baseSortingOrder;
    [SerializeField] private Transform sortPivot;
    [SerializeField] private SpriteRenderer sortRenderer;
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
        CacheSortRenderer();
        CacheSpriteRenderers();
    }

    private void OnEnable()
    {
        NormalizeSettings();
        CacheSortRenderer();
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
        CacheSortRenderer();
    }

    private void NormalizeSettings()
    {
        orderStep = Mathf.Max(1, orderStep);
    }

    private void CacheSpriteRenderers()
    {
        using var lease = ListPool<SpriteRenderer>.Get(out var cachedRenderers);
        GetComponentsInChildren(true, cachedRenderers);
        if (cachedRenderers.Count == 0)
        {
            spriteRenderers = System.Array.Empty<SpriteRenderer>();
            relativeSortingOrders = null;
            return;
        }

        if (IsSameRendererSet(cachedRenderers) && relativeSortingOrders != null)
        {
            return;
        }

        spriteRenderers = cachedRenderers.ToArray();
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

    private void CacheSortRenderer()
    {
        if (sortRenderer != null)
        {
            return;
        }

        sortRenderer = GetComponent<SpriteRenderer>();
        if (sortRenderer == null)
        {
            sortRenderer = GetComponentInChildren<SpriteRenderer>(true);
        }
    }

    internal int BaseSortingOrder => baseSortingOrder;
    internal int OrderStep => Mathf.Max(1, orderStep);
    internal int StableSortIndex { get; set; } = -1;
    internal float SortDepth { get; private set; }

    internal void SampleSortDepth() => SortDepth = GetSortDepth();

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
        if (sortPivot != null)
        {
            return sortPivot.position;
        }

        SpriteRenderer renderer = CacheAndGetSortRenderer();
        if (renderer == null)
        {
            return transform.position;
        }

        Bounds bounds = renderer.bounds;
        return new Vector3(bounds.center.x, bounds.min.y, transform.position.z);
    }

    private SpriteRenderer CacheAndGetSortRenderer()
    {
        CacheSortRenderer();
        return sortRenderer;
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

    private bool IsSameRendererSet(List<SpriteRenderer> cachedRenderers)
    {
        if (spriteRenderers == null || spriteRenderers.Length != cachedRenderers.Count)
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
