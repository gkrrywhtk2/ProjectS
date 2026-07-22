using UnityEngine;

public class GuideBullet : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    [Header("Visual")]
    [SerializeField] private Transform visualRoot;

    Vector3 initialScale;
    bool hasInitialScale;

    public GameObject BulletObject => gameObject;
    public Transform BulletTransform => transform;

    public void Initialize(GuideBulletSpawnContext context)
    {
        SetPose(context.Position, context.Direction, context.LocalScale);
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
