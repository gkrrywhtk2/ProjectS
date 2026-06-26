using System.Collections;
using UnityEngine;

public class MonsterDamageVisibilityGate : MonoBehaviour
{
    [SerializeField] private Monster_Health monsterHealth;
    [SerializeField] private Collider2D visibilityCollider;
    [SerializeField] private Camera targetCamera;
    [SerializeField, Min(0.01f)] private float checkInterval = 0.1f;
    [SerializeField] private float viewportTopThreshold = 1f;

    private Coroutine waitUntilVisibleCoroutine;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        Arm();
    }

    private void OnDisable()
    {
        StopWaiting();
    }

    public void Arm()
    {
        enabled = true;
        CacheReferences();
        monsterHealth?.SetDamageable(false);

        StopWaiting();
        waitUntilVisibleCoroutine = StartCoroutine(WaitUntilVisibleRoutine());
    }

    private IEnumerator WaitUntilVisibleRoutine()
    {
        WaitForSeconds wait = new(Mathf.Max(0.01f, checkInterval));
        while (!IsVisibleEnough())
        {
            yield return wait;
        }

        monsterHealth?.SetDamageable(true);
        waitUntilVisibleCoroutine = null;
        enabled = false;
    }

    private void StopWaiting()
    {
        if (waitUntilVisibleCoroutine != null)
        {
            StopCoroutine(waitUntilVisibleCoroutine);
            waitUntilVisibleCoroutine = null;
        }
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
