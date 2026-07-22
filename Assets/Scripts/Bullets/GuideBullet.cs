using UnityEngine;

public class GuideBullet : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    [Header("Visual")]
    [SerializeField] private Transform visualRoot;

    Rigidbody2D cachedRigidbody;
    Vector3 initialScale;
    bool hasInitialScale;

    public GameObject BulletObject => gameObject;
    public Transform BulletTransform => transform;

    void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
    }

    public void Initialize(BulletsPolling pool, GuideBulletSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        SetPose(context.Position, context.Direction, context.LocalScale);
        DeactivatePhysics();
    }

    public void SetPose(Vector3 position, Vector2 direction, Vector3 localScale)
    {
        Transform shrinkTarget = visualRoot != null ? visualRoot : transform;
        if (!hasInitialScale)
        {
            initialScale = shrinkTarget.localScale;
            hasInitialScale = true;
        }

        transform.position = position;
        transform.up = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.up;
        shrinkTarget.localScale = localScale;
    }

    public void ResetVisual()
    {
        if (!hasInitialScale)
        {
            return;
        }

        Transform shrinkTarget = visualRoot != null ? visualRoot : transform;
        shrinkTarget.localScale = initialScale;
    }

    void DeactivatePhysics()
    {
        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }
    }
}

public readonly struct GuideBulletSpawnContext
{
    public GuideBulletSpawnContext(
        GameObject sourcePrefab,
        Vector3 position,
        Vector2 direction,
        Vector3 localScale)
    {
        SourcePrefab = sourcePrefab;
        Position = position;
        Direction = direction;
        LocalScale = localScale;
    }

    public GameObject SourcePrefab { get; }
    public Vector3 Position { get; }
    public Vector2 Direction { get; }
    public Vector3 LocalScale { get; }
}
