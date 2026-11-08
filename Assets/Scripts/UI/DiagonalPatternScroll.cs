using UnityEngine;
using UnityEngine.UI;

/// <summary>Repeats a texture in Canvas units and moves its visible pattern using unscaled time.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(RawImage))]
public sealed class DiagonalPatternScroll : MonoBehaviour
{
    [SerializeField] Vector2 tileSize = new(800f, 800f);
    [SerializeField, Min(0f)] float speed = 48f;
    [Tooltip("Visible travel direction: 45 degrees is up and right.")]
    [SerializeField] float angle = 45f;

    RawImage target;
    Vector2 offset;

    void Awake() => CacheTarget();
    void OnEnable() { CacheTarget(); RefreshSize(); }
    void OnRectTransformDimensionsChange() { CacheTarget(); RefreshSize(); }
    void OnValidate() { CacheTarget(); RefreshSize(); }
    void Update() => Advance(Time.unscaledDeltaTime);

    void CacheTarget()
    {
        if (target == null) target = GetComponent<RawImage>();
    }

    public void RefreshSize()
    {
        if (target == null) return;
        Vector2 size = target.rectTransform.rect.size;
        target.uvRect = new Rect(offset.x, offset.y,
            size.x / Mathf.Max(1f, tileSize.x), size.y / Mathf.Max(1f, tileSize.y));
    }

    // Public for deterministic previews; the normal player owner is Update.
    public void Advance(float unscaledSeconds)
    {
        if (target == null || !isActiveAndEnabled || unscaledSeconds <= 0f) return;
        float radians = angle * Mathf.Deg2Rad;
        // Sampling UVs travel opposite to the visible artwork.
        offset.x = Mathf.Repeat(offset.x - Mathf.Cos(radians) * speed * unscaledSeconds / Mathf.Max(1f, tileSize.x), 1f);
        offset.y = Mathf.Repeat(offset.y - Mathf.Sin(radians) * speed * unscaledSeconds / Mathf.Max(1f, tileSize.y), 1f);
        Rect uv = target.uvRect;
        uv.position = offset;
        target.uvRect = uv;
    }
}
