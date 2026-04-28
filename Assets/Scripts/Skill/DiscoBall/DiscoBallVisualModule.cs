using UnityEngine;

public class DiscoBallVisualModule : MonoBehaviour
{
    [SerializeField] private Transform rotationTarget;
    [SerializeField] private float rotationDegreesPerSecond = 360f;
    [SerializeField, Min(0.01f)] private float shrinkDuration = 0.25f;

    DiscoBall discoBall;
    Vector3 initialLocalScale;
    float shrinkTimer;
    bool isShrinking;

    void Awake()
    {
        CacheReferences();
        initialLocalScale = rotationTarget != null ? rotationTarget.localScale : transform.localScale;
    }

    void Update()
    {
        if (isShrinking)
        {
            UpdateShrink();
            return;
        }

        Rotate();
    }

    public void ResetVisual()
    {
        CacheReferences();
        isShrinking = false;
        shrinkTimer = 0f;
        SetScale(initialLocalScale);
    }

    public bool PlaySmallAnimation()
    {
        CacheReferences();

        isShrinking = true;
        shrinkTimer = 0f;
        SetScale(initialLocalScale);
        return true;
    }

    void Rotate()
    {
        if (rotationTarget == null)
        {
            return;
        }

        rotationTarget.Rotate(0f, 0f, rotationDegreesPerSecond * Time.deltaTime, Space.Self);
    }

    void UpdateShrink()
    {
        shrinkTimer += Time.deltaTime;

        float progress = Mathf.Clamp01(shrinkTimer / shrinkDuration);
        SetScale(Vector3.Lerp(initialLocalScale, Vector3.zero, progress));

        if (progress < 1f)
        {
            return;
        }

        isShrinking = false;

        if (discoBall != null)
        {
            discoBall.CompleteLifetimeVisual();
            return;
        }

        gameObject.SetActive(false);
    }

    void SetScale(Vector3 scale)
    {
        Transform target = rotationTarget != null ? rotationTarget : transform;
        target.localScale = scale;
    }

    void CacheReferences()
    {
        if (rotationTarget == null)
        {
            rotationTarget = transform;
        }

        if (discoBall == null)
        {
            discoBall = GetComponentInParent<DiscoBall>();
        }
    }

    void OnValidate()
    {
        rotationDegreesPerSecond = Mathf.Max(0f, rotationDegreesPerSecond);
        shrinkDuration = Mathf.Max(0.01f, shrinkDuration);
    }
}
