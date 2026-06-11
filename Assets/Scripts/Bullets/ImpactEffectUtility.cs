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
}
