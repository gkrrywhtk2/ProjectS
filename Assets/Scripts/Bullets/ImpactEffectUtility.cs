using UnityEngine;

public static class ImpactEffectUtility
{
    public static GameObject SelectRandomPrefab(GameObject[] effectPrefabs)
    {
        if (effectPrefabs == null || effectPrefabs.Length == 0)
        {
            return null;
        }

        int startIndex = Random.Range(0, effectPrefabs.Length);
        for (int offset = 0; offset < effectPrefabs.Length; offset++)
        {
            GameObject effectPrefab = effectPrefabs[(startIndex + offset) % effectPrefabs.Length];
            if (effectPrefab != null)
            {
                return effectPrefab;
            }
        }

        return null;
    }

    public static Vector3 GetTargetPosition(IDamageable damageable, Collider2D targetCollider, Vector3 fallbackPosition)
    {
        if (damageable is Component damageableComponent)
        {
            return damageableComponent.transform.position;
        }

        if (targetCollider == null)
        {
            return fallbackPosition;
        }

        return targetCollider.transform.position;
    }

    public static void ApplySortingAboveTarget(
        PooledParticleEffect effect,
        IDamageable damageable,
        Collider2D targetCollider,
        int orderOffset = 1)
    {
        Transform targetRoot = GetSortingTargetRoot(damageable, targetCollider);
        if (targetRoot == null)
        {
            return;
        }

        ApplySortingAboveTarget(effect, targetRoot, orderOffset);
        effect?.FollowSortingTarget(targetRoot, orderOffset);
    }

    public static void ApplySortingAboveTarget(PooledParticleEffect effect, Transform targetRoot, int orderOffset = 1)
    {
        if (effect == null || !TryGetHighestTargetSortingOrder(targetRoot, out int sortingLayerId, out int targetSortingOrder))
        {
            return;
        }

        Renderer[] effectRenderers = effect.GetComponentsInChildren<Renderer>(true);
        if (effectRenderers == null || effectRenderers.Length == 0)
        {
            return;
        }

        int lowestEffectOrder = int.MaxValue;
        for (int index = 0; index < effectRenderers.Length; index++)
        {
            Renderer effectRenderer = effectRenderers[index];
            if (effectRenderer != null)
            {
                lowestEffectOrder = Mathf.Min(lowestEffectOrder, effectRenderer.sortingOrder);
            }
        }

        if (lowestEffectOrder == int.MaxValue)
        {
            return;
        }

        int orderDelta = targetSortingOrder + orderOffset - lowestEffectOrder;
        for (int index = 0; index < effectRenderers.Length; index++)
        {
            Renderer effectRenderer = effectRenderers[index];
            if (effectRenderer == null)
            {
                continue;
            }

            effectRenderer.sortingLayerID = sortingLayerId;
            effectRenderer.sortingOrder += orderDelta;
        }
    }

    private static Transform GetSortingTargetRoot(IDamageable damageable, Collider2D targetCollider)
    {
        if (damageable is Component damageableComponent)
        {
            return damageableComponent.transform;
        }

        if (targetCollider != null)
        {
            return targetCollider.transform;
        }

        return null;
    }

    private static bool TryGetHighestTargetSortingOrder(
        Transform targetRoot,
        out int sortingLayerId,
        out int sortingOrder)
    {
        sortingLayerId = 0;
        sortingOrder = int.MinValue;

        if (targetRoot == null)
        {
            return false;
        }

        MonsterSortingOrder monsterSortingOrder = targetRoot.GetComponentInParent<MonsterSortingOrder>();
        if (monsterSortingOrder != null)
        {
            monsterSortingOrder.RefreshSortingOrder();
        }

        MonsterVisual monsterVisual = targetRoot.GetComponentInParent<MonsterVisual>();
        if (monsterVisual != null && monsterVisual.TryGetTargetSortingInfo(out sortingLayerId, out sortingOrder))
        {
            return true;
        }

        Renderer[] targetRenderers = targetRoot.GetComponentsInChildren<Renderer>(true);
        if (targetRenderers == null || targetRenderers.Length == 0)
        {
            return false;
        }

        for (int index = 0; index < targetRenderers.Length; index++)
        {
            Renderer targetRenderer = targetRenderers[index];
            if (targetRenderer == null || targetRenderer.sortingOrder < sortingOrder)
            {
                continue;
            }

            sortingOrder = targetRenderer.sortingOrder;
            sortingLayerId = targetRenderer.sortingLayerID;
        }

        return sortingOrder != int.MinValue;
    }
}
