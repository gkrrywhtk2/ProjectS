using UnityEngine;

public class MonsterDamageVisibilityGate : MonoBehaviour
{
    [SerializeField] private Monster_Health monsterHealth;
    [SerializeField] private Collider2D visibilityCollider;
    [SerializeField] private Camera targetCamera;
    [SerializeField, Min(0.01f)] private float checkInterval = 0.1f;
    [SerializeField] private float viewportTopThreshold = 1f;

    private double nextCheckTime;

    private void OnEnable()
    {
        BeginCheck();
    }

    public void Arm()
    {
        // Enabling an active component invokes OnEnable immediately. An inactive
        // instance will run it once the pool root and the instance are both active.
        if (!enabled)
            enabled = true;
        else if (gameObject.activeInHierarchy)
            BeginCheck();
    }

    private void BeginCheck()
    {
        CacheReferences();
        monsterHealth?.SetDamageable(false);
        CheckVisibility();
    }

    private void Update()
    {
        if (Time.timeAsDouble >= nextCheckTime)
            CheckVisibility();
    }

    private void CheckVisibility()
    {
        if (!IsVisibleEnough())
        {
            nextCheckTime = Time.timeAsDouble + Mathf.Max(0.01f, checkInterval);
            return;
        }

        monsterHealth?.SetDamageable(true);
        enabled = false;
    }

    private bool IsVisibleEnough()
    {
        Camera cameraToUse = CacheCamera();
        if (cameraToUse == null)
        {
            return true;
        }

        Vector3 referencePosition = GetVisibilityReferencePosition();
        Vector3 viewportPosition = cameraToUse.WorldToViewportPoint(referencePosition);
        return viewportPosition.z >= 0f && viewportPosition.y <= viewportTopThreshold;
    }

    private Vector3 GetVisibilityReferencePosition()
    {
        if (visibilityCollider != null)
        {
            Bounds bounds = visibilityCollider.bounds;
            return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }

        return transform.position;
    }

    private void CacheReferences()
    {
        if (monsterHealth == null)
        {
            monsterHealth = GetComponentInChildren<Monster_Health>();
        }

        if (visibilityCollider == null)
        {
            visibilityCollider = GetComponentInChildren<Collider2D>();
        }

        CacheCamera();
    }

    private Camera CacheCamera()
    {
        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        return targetCamera;
    }

    private void OnValidate()
    {
        checkInterval = Mathf.Max(0.01f, checkInterval);
    }
}
