using UnityEngine;

public class MonsterSortingOrder : MonoBehaviour
{
    [SerializeField] private int baseSortingOrder;
    [SerializeField, Min(1f)] private float ySortScale = 100f;
    [SerializeField] private int spawnTieBreaker;

    private static int nextSpawnTieBreaker;

    private SpriteRenderer[] spriteRenderers;
    private int[] relativeSortingOrders;
    private int lastAppliedSortingOrder = int.MinValue;

    private void Awake()
    {
        CacheSpriteRenderers();
    }

    private void OnEnable()
    {
        if (spawnTieBreaker == 0)
        {
            spawnTieBreaker = GetNextSpawnTieBreaker();
        }

        CacheSpriteRenderers();
        ApplySortingOrder(force: true);
    }

    private void LateUpdate()
    {
        ApplySortingOrder(force: false);
    }

    private void OnValidate()
    {
        ySortScale = Mathf.Max(1f, ySortScale);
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
        relativeSortingOrders = new int[spriteRenderers.Length];
        for (int index = 0; index < spriteRenderers.Length; index++)
        {
            relativeSortingOrders[index] = spriteRenderers[index] != null
                ? spriteRenderers[index].sortingOrder - baseSortingOrder
                : 0;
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
        int yOrder = Mathf.RoundToInt(-transform.position.y * ySortScale);
        return baseSortingOrder + (yOrder * 100) + spawnTieBreaker;
    }

    private static int GetNextSpawnTieBreaker()
    {
        nextSpawnTieBreaker = (nextSpawnTieBreaker + 1) % 100;
        return nextSpawnTieBreaker;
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
