using UnityEngine;

/// <summary>Keeps a spawned monster's original capsule settings for pool reuse.</summary>
[DisallowMultipleComponent]
public sealed class MonsterColliderOverride : MonoBehaviour
{
    private CapsuleCollider2D targetCollider;
    private Vector2 originalSize;
    private Vector2 originalOffset;
    private bool hasOverride;

    public static bool TryApply(GameObject monster, Vector2 size, Vector2 offset)
    {
        if (monster == null || !IsFinite(size) || !IsFinite(offset) || size.x <= 0f || size.y <= 0f)
            return false;

        CapsuleCollider2D capsule = monster.GetComponent<CapsuleCollider2D>();
        if (capsule == null)
            capsule = monster.GetComponentInChildren<CapsuleCollider2D>(true);
        if (capsule == null)
            return false;

        MonsterColliderOverride settings = monster.GetComponent<MonsterColliderOverride>();
        if (settings == null)
            settings = monster.AddComponent<MonsterColliderOverride>();
        settings.Apply(capsule, size, offset);
        return true;
    }

    private void Apply(CapsuleCollider2D capsule, Vector2 size, Vector2 offset)
    {
        if (targetCollider != capsule)
        {
            RestoreDefaults();
            targetCollider = capsule;
            originalSize = capsule.size;
            originalOffset = capsule.offset;
        }

        hasOverride = true;
        targetCollider.size = size;
        targetCollider.offset = offset;
    }

    public void RestoreDefaults()
    {
        if (!hasOverride)
            return;

        if (targetCollider != null)
        {
            targetCollider.size = originalSize;
            targetCollider.offset = originalOffset;
        }
        hasOverride = false;
    }

    private void OnDisable()
    {
        RestoreDefaults();
    }

    private static bool IsFinite(Vector2 value) =>
        !float.IsNaN(value.x) && !float.IsInfinity(value.x)
        && !float.IsNaN(value.y) && !float.IsInfinity(value.y);
}
