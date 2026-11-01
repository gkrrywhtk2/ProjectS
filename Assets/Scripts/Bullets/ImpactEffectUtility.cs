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

        effect?.FollowSortingTarget(targetRoot, orderOffset);
    }

    public static void ApplySortingAboveTarget(PooledParticleEffect effect, Transform targetRoot, int orderOffset = 1)
    {
        effect?.ApplyTargetSorting(targetRoot, orderOffset);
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

    // Reused by an effect for its lifetime. Binding may inspect the hierarchy; frame updates only read cached renderers.
    internal sealed class TargetSortingBinding
    {
        private Transform target;
        private MonsterVisual visual;
        private Renderer[] renderers;

        internal void Bind(Transform root)
        {
            if (target == root) return;
            target = root;
            visual = root != null ? root.GetComponentInParent<MonsterVisual>() : null;
            renderers = root != null ? root.GetComponentsInChildren<Renderer>(true) : null;
        }

        internal void Clear()
        {
            target = null;
            visual = null;
            renderers = null;
        }

        internal bool TryRead(out int sortingLayerId, out int sortingOrder)
        {
            sortingLayerId = 0;
            sortingOrder = int.MinValue;
            if (target == null) return false;
            if (visual != null && visual.TryGetTargetSortingInfo(out sortingLayerId, out sortingOrder)) return true;
            sortingOrder = int.MinValue;
            if (renderers == null) return false;
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer == null || renderer.sortingOrder < sortingOrder) continue;
                sortingOrder = renderer.sortingOrder;
                sortingLayerId = renderer.sortingLayerID;
            }
            return sortingOrder != int.MinValue;
        }
    }
}
