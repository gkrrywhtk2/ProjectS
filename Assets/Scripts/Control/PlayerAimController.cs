using UnityEngine;

public class PlayerAimController : MonoBehaviour
{
    const float AimAngleEpsilon = 0.01f;

    [SerializeField] Camera aimCamera;
    [SerializeField] Transform rotationTarget;
    [SerializeField] float minAngle = -75f;
    [SerializeField] float maxAngle = 75f;
    [SerializeField] float rotateSpeed = 360f;
    [SerializeField] bool invertInput = true;

    float currentAngle;
    float targetAngle;
    float targetAimValue;

    void Awake()
    {
        if (rotationTarget == null)
        {
            rotationTarget = transform;
        }

        targetAimValue = Mathf.InverseLerp(minAngle, maxAngle, 0f);
        currentAngle = Mathf.Lerp(minAngle, maxAngle, targetAimValue);
        targetAngle = currentAngle;
        ApplyRotation();
    }

    public void SetNormalizedAim(float value)
    {
        targetAimValue = Mathf.Clamp01(invertInput ? 1f - value : value);
        UpdateTargetAngle();
    }

    public void AddNormalizedAimDelta(float delta)
    {
        if (invertInput)
        {
            delta *= -1f;
        }

        targetAimValue = Mathf.Clamp01(targetAimValue + delta);
        UpdateTargetAngle();
    }

    public void SetAimFromScreenPosition(Vector2 screenPosition, Camera eventCamera = null)
    {
        Camera targetCamera = eventCamera != null ? eventCamera : (aimCamera != null ? aimCamera : Camera.main);
        if (targetCamera == null)
        {
            return;
        }

        Vector3 aimOrigin = rotationTarget != null ? rotationTarget.position : transform.position;
        Vector3 screenPoint = targetCamera.WorldToScreenPoint(aimOrigin);
        Vector3 worldPoint = targetCamera.ScreenToWorldPoint(new Vector3(screenPosition.x, screenPosition.y, screenPoint.z));

        SetAimFromWorldPosition(worldPoint);
    }

    public void SetAimFromWorldPosition(Vector3 worldPosition)
    {
        Vector2 aimOrigin = rotationTarget != null ? rotationTarget.position : transform.position;
        Vector2 aimDirection = (Vector2)(worldPosition - (Vector3)aimOrigin);
        if (aimDirection.sqrMagnitude <= AimAngleEpsilon * AimAngleEpsilon)
        {
            return;
        }

        float nextTargetAngle = Vector2.SignedAngle(Vector2.up, aimDirection);
        SetTargetAngle(nextTargetAngle);
    }

    void Update()
    {
        if (rotationTarget == null || Mathf.Abs(targetAngle - currentAngle) <= AimAngleEpsilon)
        {
            return;
        }

        currentAngle = Mathf.MoveTowards(currentAngle, targetAngle, rotateSpeed * Time.deltaTime);
        ApplyRotation();
    }

    void UpdateTargetAngle()
    {
        SetTargetAngle(Mathf.Lerp(minAngle, maxAngle, targetAimValue));
    }

    void SetTargetAngle(float angle)
    {
        float clampedAngle = Mathf.Clamp(angle, minAngle, maxAngle);
        targetAimValue = Mathf.InverseLerp(minAngle, maxAngle, clampedAngle);
        if (Mathf.Abs(targetAngle - clampedAngle) <= AimAngleEpsilon)
        {
            return;
        }

        targetAngle = clampedAngle;
    }

    void ApplyRotation()
    {
        if (rotationTarget == null)
        {
            return;
        }

        rotationTarget.localRotation = Quaternion.Euler(0f, 0f, currentAngle);
    }
}
