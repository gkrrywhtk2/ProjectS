using UnityEngine;

public class PlayerAimController : MonoBehaviour
{
    const float AimAngleEpsilon = 0.01f;

    [SerializeField] Transform aimPivot;
    [SerializeField] float minAngle = -75f;
    [SerializeField] float maxAngle = 75f;
    [SerializeField] float rotateSpeed = 360f;
    [SerializeField] bool invertInput = true;

    float currentAngle;
    float targetAngle;
    float targetAimValue;

    void Awake()
    {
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

    void Update()
    {
        if (aimPivot == null || Mathf.Abs(targetAngle - currentAngle) <= AimAngleEpsilon)
        {
            return;
        }

        currentAngle = Mathf.MoveTowards(currentAngle, targetAngle, rotateSpeed * Time.deltaTime);
        ApplyRotation();
    }

    void UpdateTargetAngle()
    {
        float nextTargetAngle = Mathf.Lerp(minAngle, maxAngle, targetAimValue);
        if (Mathf.Abs(targetAngle - nextTargetAngle) <= AimAngleEpsilon)
        {
            return;
        }

        targetAngle = nextTargetAngle;
    }

    void ApplyRotation()
    {
        if (aimPivot == null)
        {
            return;
        }

        aimPivot.localRotation = Quaternion.Euler(0f, 0f, currentAngle);
    }
}
