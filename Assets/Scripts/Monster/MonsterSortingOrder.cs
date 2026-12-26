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
    private int sampledBaseOrder;
    private int sampledStep;
    private Vector3 sampledPosition;
    private Camera pendingProjection;
    private float viewportDepth;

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
    internal Camera SortingCamera => sortingCamera;
    internal int StableSortIndex { get; set; } = -1;
    internal float SortDepth { get; private set; }

    // A base or spacing edit can change assigned orders even when ranks stay fixed.
    internal bool SampleSortDepth(Camera defaultCamera, Vector2? clipY)
    {
        sampledPosition = GetSortPosition(clipY.HasValue);
        if (clipY.HasValue)
        {
            Vector2 projection = clipY.Value;
            float y = projection.x * sampledPosition.y + projection.y;
            SortDepth = 1f - (y * .5f + .5f);
            pendingProjection = defaultCamera;
        }
        else
        {
            Camera camera = sortingCamera != null ? sortingCamera : defaultCamera;
            pendingProjection = null;
            viewportDepth = camera != null ? 1f - camera.WorldToViewportPoint(sampledPosition).y : -sampledPosition.y;
            SortDepth = viewportDepth;
        }

        if (sampledBaseOrder == baseSortingOrder && sampledStep == orderStep) return false;
        sampledBaseOrder = baseSortingOrder;
        sampledStep = orderStep;
        return true;
    }

    // Preserve the engine's rounding for nearly coincident feet. Resolve once
    // for this sample and never mutate the broad comparison key during a sort.
    internal float GetViewportDepth()
    {
        if (!ReferenceEquals(pendingProjection, null))
        {
            viewportDepth = 1f - pendingProjection.WorldToViewportPoint(sampledPosition).y;
            pendingProjection = null;
        }
        return viewportDepth;
    }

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

    private Vector3 GetSortPosition(bool yOnly)
    {
        if (sortPivot != null)
        {
            return sortPivot.position;
        }

        CacheSortRenderer();
        if (sortRenderer == null)
        {
            return transform.position;
        }

        Bounds bounds = sortRenderer.bounds;
        return new Vector3(bounds.center.x, bounds.min.y, yOnly ? 0f : transform.position.z);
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
