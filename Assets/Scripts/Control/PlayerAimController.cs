using UnityEngine;

public class PlayerAimController : MonoBehaviour
{
    const string AutoAimPreferenceKey = "ProjectS.Control.v1.AutoAimOn";
    const float AimAngleEpsilon = 0.01f;

    [SerializeField] Camera aimCamera;
    [SerializeField] Transform rotationTarget;
    [SerializeField] float minAngle = -75f;
    [SerializeField] float maxAngle = 75f;
    [SerializeField] float rotateSpeed = 360f;
    [SerializeField] bool invertInput = true;

    [Header("Auto Aim")]
    [SerializeField] bool autoAimEnabled;
    [SerializeField] bool blockManualAimWhileAuto = true;
    [SerializeField] bool requireDamageableAutoAimTarget = true;
    [SerializeField, Min(0.01f)] float autoAimRefreshInterval = 0.1f;
    [SerializeField] MonsterSpawner monsterSpawner;

    float currentAngle;
    float targetAngle;
    float targetAimValue;
    float autoAimRefreshTimer;
    bool previousAutoAimEnabled;

    public bool AutoAimEnabled => autoAimEnabled;
    public bool UserAutoAimEnabled { get; private set; }
    public int UserAutoAimRevision { get; private set; }
    public event System.Action<float> ManualAimChanged;

    void Awake()
    {
        CacheReferences();

        UserAutoAimEnabled = PlayerPrefs.GetInt(AutoAimPreferenceKey, 0) != 0;
        autoAimEnabled = UserAutoAimEnabled;

        targetAimValue = Mathf.InverseLerp(minAngle, maxAngle, 0f);
        currentAngle = Mathf.Lerp(minAngle, maxAngle, targetAimValue);
        targetAngle = currentAngle;
        previousAutoAimEnabled = autoAimEnabled;
        ApplyRotation();
    }

    public void SetNormalizedAim(float value)
    {
        if (ShouldBlockManualAim())
        {
            return;
        }

        targetAimValue = Mathf.Clamp01(invertInput ? 1f - value : value);
        UpdateTargetAngle();
    }

    public void AddNormalizedAimDelta(float delta)
    {
        if (ShouldBlockManualAim())
        {
            return;
        }

        if (invertInput)
        {
            delta *= -1f;
        }

        targetAimValue = Mathf.Clamp01(targetAimValue + delta);
        UpdateTargetAngle();
    }

    public void SetAimFromScreenPosition(Vector2 screenPosition, Camera eventCamera = null)
    {
        if (ShouldBlockManualAim())
        {
            return;
        }

        Camera targetCamera = eventCamera != null ? eventCamera : (aimCamera != null ? aimCamera : Camera.main);
        if (targetCamera == null)
        {
            return;
        }

        Vector3 aimOrigin = rotationTarget != null ? rotationTarget.position : transform.position;
        Vector3 screenPoint = targetCamera.WorldToScreenPoint(aimOrigin);
        Vector3 worldPoint = targetCamera.ScreenToWorldPoint(new Vector3(screenPosition.x, screenPosition.y, screenPoint.z));

        SetAimFromWorldPositionInternal(worldPoint);
    }

    public void SetAimFromWorldPosition(Vector3 worldPosition)
    {
        if (ShouldBlockManualAim())
        {
            return;
        }

        SetAimFromWorldPositionInternal(worldPosition);
    }

    public void SetAutoAimEnabled(bool value)
    {
        autoAimEnabled = value;
        autoAimRefreshTimer = 0f;
    }

    public void SetUserAutoAimEnabled(bool value)
    {
        if (UserAutoAimEnabled != value)
        {
            UserAutoAimEnabled = value;
            UserAutoAimRevision++;
            PlayerPrefs.SetInt(AutoAimPreferenceKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }
        if (!CombatSessionContext.IsTutorial) SetAutoAimEnabled(value);
    }

    void Update()
    {
        RefreshAutoAimToggleState();

        if (autoAimEnabled)
        {
            UpdateAutoAim();
        }

        if (rotationTarget == null || Mathf.Abs(targetAngle - currentAngle) <= AimAngleEpsilon)
        {
            return;
        }

        currentAngle = Mathf.MoveTowards(currentAngle, targetAngle, rotateSpeed * Time.deltaTime);
        ApplyRotation();
    }

    void SetAimFromWorldPositionInternal(Vector3 worldPosition)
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

    void UpdateAutoAim()
    {
        autoAimRefreshTimer -= Time.deltaTime;
        if (autoAimRefreshTimer > 0f)
        {
            return;
        }

        autoAimRefreshTimer = autoAimRefreshInterval;
        CacheReferences();

        if (monsterSpawner == null)
        {
            return;
        }

        Vector3 aimOrigin = rotationTarget != null ? rotationTarget.position : transform.position;
        if (!monsterSpawner.TryGetNearestAliveMonster(
                aimOrigin,
                requireDamageableAutoAimTarget,
                out Transform nearestMonster))
        {
            return;
        }

        SetAimFromWorldPositionInternal(nearestMonster.position);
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
        if (!autoAimEnabled) ManualAimChanged?.Invoke(targetAngle);
    }

    void ApplyRotation()
    {
        if (rotationTarget == null)
        {
            return;
        }

        rotationTarget.localRotation = Quaternion.Euler(0f, 0f, currentAngle);
    }

    bool ShouldBlockManualAim()
    {
        return autoAimEnabled && blockManualAimWhileAuto;
    }

    void RefreshAutoAimToggleState()
    {
        if (previousAutoAimEnabled == autoAimEnabled)
        {
            return;
        }

        previousAutoAimEnabled = autoAimEnabled;
        if (autoAimEnabled)
        {
            autoAimRefreshTimer = 0f;
        }
    }

    void CacheReferences()
    {
        if (rotationTarget == null)
        {
            rotationTarget = transform;
        }

        if (monsterSpawner == null)
        {
            monsterSpawner = FindFirstObjectByType<MonsterSpawner>();
        }
    }

    void OnValidate()
    {
        autoAimRefreshInterval = Mathf.Max(0.01f, autoAimRefreshInterval);
    }
}
