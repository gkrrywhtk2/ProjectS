using System.Collections.Generic;
using UnityEngine;

public class MonsterMovement : MonoBehaviour
{
    public enum MovementType
    {
        Straight,
        Zigzag,
        Random
    }

    public enum MonsterState
    {
        Moving,
        Attacking,
        Knockback
    }

    public enum StatusEffectType
    {
        Freeze = 0,
        Paralysis = 1,
        Slow = 2,
        Sticky = 3,
        PlazmaSlow = 5,
        TraitSpeedBoost = 6
    }

    class StatusEffectInstance
    {
        public StatusEffectType Type { get; }
        public float Value { get; }
        public float RemainingDuration { get; set; }

        public StatusEffectInstance(StatusEffectType type, float value, float duration)
        {
            Type = type;
            Value = value;
            RemainingDuration = duration;
        }
    }

    [Header("Common")]
    [SerializeField] private MovementType movementType = MovementType.Straight;
    [SerializeField] private float moveSpeed = 3f;
    [SerializeField] private Vector3 moveDirection = Vector3.down;
    [SerializeField] private Camera movementCamera;
    [SerializeField, Range(0f, 0.5f)] private float horizontalViewportPadding = 0.05f;

    [Header("Wall Detection")]
    [SerializeField] private string wallTag = "Wall";
    [SerializeField] private LayerMask wallLayerMask;

    [Header("Knockback")]
    [SerializeField] private float defaultKnockbackDuration = 0.25f;
    [SerializeField] private float knockbackDamping = 20f;
    [SerializeField] private float minimumKnockbackSpeed = 0.05f;

    [Header("Runtime Debug")]
    [SerializeField] private float currentMoveSpeedMultiplierDebug = 1f;

    [Header("Zigzag")]
    [SerializeField] private float zigzagAmplitude = 1.5f;
    [SerializeField] private float zigzagFrequency = 3f;

    [Header("Random")]
    [SerializeField] private float randomOffsetRange = 2f;
    [SerializeField] private float randomChangeInterval = 0.5f;
    [SerializeField] private float randomOffsetLerpSpeed = 6f;

    private float movementTime;
    private float currentRandomOffset;
    private float targetRandomOffset;
    private float nextRandomChangeTime;
    private Vector3 previousPatternOffset;
    private Vector3 knockbackVelocity;
    private float knockbackRemainingTime;
    private int wallContactCount;
    private bool hasAttackTargetInRange;
    private Animator cachedAnimator;
    private MonsterStatusEffectController statusEffectController;
    private float animatorSpeedBeforeFreeze = 1f;
    private bool isAnimatorFrozen;
    private bool isFixedPosition;

    private readonly List<StatusEffectInstance> activeStatusEffects = new();

    public MonsterState CurrentState { get; private set; } = MonsterState.Moving;
    public float CurrentMoveSpeedMultiplier { get; private set; } = 1f;
    public bool IsTouchingWall => wallContactCount > 0;
    public bool HasAttackTargetInRange => hasAttackTargetInRange;
    public bool CanMove => CurrentState == MonsterState.Moving && !HasMovementBlockingEffect();

    private void OnEnable()
    {
        CacheCamera();
        CacheAnimator();
        CacheStatusEffectController();
        ResetMovement();
    }

    private void Update()
    {
        if (isFixedPosition)
            return;

        float deltaTime = Time.deltaTime;
        bool processedKnockback = false;

        UpdateStatusEffects(deltaTime);
        UpdateAnimatorFreezeState();
        RefreshMoveSpeedMultiplier();

        if (IsKnockbackActive())
        {
            ProcessKnockback(deltaTime);
            processedKnockback = true;
        }

        UpdateState();

        if (CurrentState == MonsterState.Moving && !processedKnockback)
        {
            Move(deltaTime);
        }
    }

    public void ResetMovement()
    {
        movementTime = 0f;
        currentRandomOffset = 0f;
        targetRandomOffset = 0f;
        nextRandomChangeTime = 0f;
        previousPatternOffset = Vector3.zero;
        knockbackVelocity = Vector3.zero;
        knockbackRemainingTime = 0f;
        wallContactCount = 0;
        hasAttackTargetInRange = false;
        activeStatusEffects.Clear();
        CurrentState = MonsterState.Moving;
        RefreshMoveSpeedMultiplier();
        RestoreAnimatorSpeed();
    }

    public void SetMonsterData(MonsterData data)
    {
        isFixedPosition = false;
        if (data == null)
        {
            return;
        }

        moveSpeed = data.MoveSpeedValue;
        movementType = data.MovementType;
        zigzagAmplitude = data.ZigzagAmplitude;
        zigzagFrequency = data.ZigzagFrequency;
    }

    public void SetFixedPosition(bool value)
    {
        isFixedPosition = value;
        if (value)
            ResetMovement();
    }

    public void SetRuntimeMoveSpeed(float value) { moveSpeed = Mathf.Max(0f, value); }

    public void ApplyFreeze(float duration)
    {
        AddStatusEffect(StatusEffectType.Freeze, 1f, duration);
        UpdateAnimatorFreezeState();
    }

    public void ApplyParalysis(float duration)
    {
        AddStatusEffect(StatusEffectType.Paralysis, 1f, duration);
        UpdateAnimatorFreezeState();
    }

    public void ApplySlow(float speedMultiplier, float duration)
    {
        float clampedMultiplier = Mathf.Clamp01(speedMultiplier);
        AddStatusEffect(StatusEffectType.Slow, clampedMultiplier, duration);
    }

    public void ApplySticky(float speedMultiplier, float duration)
    {
        float clampedMultiplier = Mathf.Clamp01(speedMultiplier);
        AddOrReplaceStatusEffect(StatusEffectType.Sticky, clampedMultiplier, duration);
    }

    public void RemoveSticky()
    {
        RemoveStatusEffect(StatusEffectType.Sticky);
    }

    public void ApplyPlazmaSlow(float speedMultiplier, float duration)
    {
        float clampedMultiplier = Mathf.Clamp01(speedMultiplier);
        AddOrReplaceStatusEffect(StatusEffectType.PlazmaSlow, clampedMultiplier, duration);
    }

    public void RemovePlazmaSlow()
    {
        RemoveStatusEffect(StatusEffectType.PlazmaSlow);
    }

    public void ApplyTraitSpeedBoost(float speedMultiplier, float duration)
    {
        float safeMultiplier = Mathf.Max(0f, speedMultiplier);
        AddOrReplaceStatusEffect(StatusEffectType.TraitSpeedBoost, safeMultiplier, duration);
    }

    public void ClearStatusEffects()
    {
        activeStatusEffects.Clear();
        RestoreAnimatorSpeed();
    }

    public bool HasStatusEffect(StatusEffectType effectType)
    {
        for (int i = 0; i < activeStatusEffects.Count; i++)
        {
            if (activeStatusEffects[i].Type == effectType)
            {
                return true;
            }
        }

        return false;
    }

    public void CollectStatusEffectSnapshots(List<MonsterStatusEffectSnapshot> results)
    {
        if (results == null)
        {
            return;
        }

        for (int i = 0; i < activeStatusEffects.Count; i++)
        {
            StatusEffectInstance effect = activeStatusEffects[i];
            if (effect.Type == StatusEffectType.Sticky)
            {
                continue;
            }

            results.Add(new MonsterStatusEffectSnapshot(
                ToMonsterStatusEffectType(effect.Type),
                effect.RemainingDuration,
                value: effect.Value));
        }
    }

    public void ApplyKnockback(Vector3 force, float duration = -1f)
    {
        if (isFixedPosition)
            return;

        knockbackVelocity = force;
        knockbackRemainingTime = duration > 0f ? duration : defaultKnockbackDuration;
        UpdateState();
    }

    public void SetAttackTargetInRange(bool isInRange)
    {
        hasAttackTargetInRange = isInRange;
        UpdateState();
    }

    private void Move(float deltaTime)
    {
        if (!CanMove)
        {
            return;
        }

        float effectiveDeltaTime = deltaTime * CurrentMoveSpeedMultiplier;
        if (effectiveDeltaTime <= 0f)
        {
            return;
        }

        movementTime += effectiveDeltaTime;

        Vector3 normalizedMoveDirection = GetMoveDirection();
        Vector3 baseMovement = normalizedMoveDirection * moveSpeed * effectiveDeltaTime;
        Vector3 currentPatternOffset = GetPatternOffset(normalizedMoveDirection, effectiveDeltaTime);
        Vector3 offsetDelta = currentPatternOffset - previousPatternOffset;

        Vector3 nextPosition = transform.position + baseMovement + offsetDelta;
        transform.position = ClampToHorizontalScreenBounds(nextPosition);
        previousPatternOffset = currentPatternOffset;
    }

    private void ProcessKnockback(float deltaTime)
    {
        Vector3 nextPosition = transform.position + (knockbackVelocity * deltaTime);
        transform.position = ClampToHorizontalScreenBounds(nextPosition);

        knockbackVelocity = Vector3.MoveTowards(
            knockbackVelocity,
            Vector3.zero,
            knockbackDamping * deltaTime
        );

        knockbackRemainingTime -= deltaTime;
        if (knockbackRemainingTime <= 0f || knockbackVelocity.sqrMagnitude <= minimumKnockbackSpeed * minimumKnockbackSpeed)
        {
            knockbackVelocity = Vector3.zero;
            knockbackRemainingTime = 0f;
        }
    }

    private void UpdateState()
    {
        if (IsKnockbackActive())
        {
            CurrentState = MonsterState.Knockback;
        }
        else if (HasAttackTargetInRange)
        {
            CurrentState = MonsterState.Attacking;
        }
        else
        {
            CurrentState = MonsterState.Moving;
        }
    }

    private Vector3 ClampToHorizontalScreenBounds(Vector3 worldPosition)
    {
        Camera targetCamera = CacheCamera();
        if (targetCamera == null)
        {
            return worldPosition;
        }

        Vector3 viewportPosition = targetCamera.WorldToViewportPoint(worldPosition);
        viewportPosition.x = Mathf.Clamp(
            viewportPosition.x,
            horizontalViewportPadding,
            1f - horizontalViewportPadding
        );

        Vector3 clampedWorldPosition = targetCamera.ViewportToWorldPoint(viewportPosition);
        clampedWorldPosition.z = worldPosition.z;
        return clampedWorldPosition;
    }

    private Vector3 GetPatternOffset(Vector3 normalizedMoveDirection, float deltaTime)
    {
        Vector3 lateralDirection = GetLateralDirection(normalizedMoveDirection);

        switch (movementType)
        {
            case MovementType.Zigzag:
                float zigzagOffset = Mathf.Sin(movementTime * zigzagFrequency) * zigzagAmplitude;
                return lateralDirection * zigzagOffset;

            case MovementType.Random:
                UpdateRandomOffset(deltaTime);
                return lateralDirection * currentRandomOffset;

            default:
                return Vector3.zero;
        }
    }

    private void UpdateRandomOffset(float deltaTime)
    {
        if (movementTime >= nextRandomChangeTime)
        {
            targetRandomOffset = Random.Range(-randomOffsetRange, randomOffsetRange);
            nextRandomChangeTime = movementTime + randomChangeInterval;
        }

        currentRandomOffset = Mathf.MoveTowards(
            currentRandomOffset,
            targetRandomOffset,
            randomOffsetLerpSpeed * deltaTime
        );
    }

    private Vector3 GetMoveDirection()
    {
        if (moveDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            return Vector3.down;
        }

        return moveDirection.normalized;
    }

    private Vector3 GetLateralDirection(Vector3 normalizedMoveDirection)
    {
        Vector3 lateralDirection = Vector3.Cross(normalizedMoveDirection, Vector3.forward);

        if (lateralDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            lateralDirection = Vector3.Cross(normalizedMoveDirection, Vector3.up);
        }

        return lateralDirection.normalized;
    }

    private void UpdateStatusEffects(float deltaTime)
    {
        for (int i = activeStatusEffects.Count - 1; i >= 0; i--)
        {
            StatusEffectInstance effect = activeStatusEffects[i];
            effect.RemainingDuration -= deltaTime;
            if (effect.RemainingDuration <= 0f)
            {
                activeStatusEffects.RemoveAt(i);
            }
        }
    }

    private void UpdateAnimatorFreezeState()
    {
        if (HasMovementBlockingEffect())
        {
            FreezeAnimator();
        }
        else
        {
            RestoreAnimatorSpeed();
        }
    }

    private void FreezeAnimator()
    {
        Animator animator = CacheAnimator();
        if (animator == null || isAnimatorFrozen)
        {
            return;
        }

        animatorSpeedBeforeFreeze = animator.speed;
        animator.speed = 0f;
        isAnimatorFrozen = true;
    }

    private void RestoreAnimatorSpeed()
    {
        Animator animator = CacheAnimator();
        if (animator == null || !isAnimatorFrozen)
        {
            return;
        }

        animator.speed = animatorSpeedBeforeFreeze;
        isAnimatorFrozen = false;
    }

    private void AddStatusEffect(StatusEffectType effectType, float value, float duration)
    {
        if (duration <= 0f)
        {
            return;
        }

        activeStatusEffects.Add(new StatusEffectInstance(effectType, value, duration));
    }

    private void AddOrReplaceStatusEffect(StatusEffectType effectType, float value, float duration)
    {
        if (duration <= 0f)
        {
            return;
        }

        for (int i = 0; i < activeStatusEffects.Count; i++)
        {
            StatusEffectInstance effect = activeStatusEffects[i];
            if (effect.Type != effectType)
            {
                continue;
            }

            activeStatusEffects[i] = new StatusEffectInstance(effectType, value, duration);
            return;
        }

        activeStatusEffects.Add(new StatusEffectInstance(effectType, value, duration));
    }

    private void RemoveStatusEffect(StatusEffectType effectType)
    {
        for (int i = activeStatusEffects.Count - 1; i >= 0; i--)
        {
            if (activeStatusEffects[i].Type == effectType)
            {
                activeStatusEffects.RemoveAt(i);
            }
        }
    }

    private static MonsterStatusEffectType ToMonsterStatusEffectType(StatusEffectType effectType)
    {
        switch (effectType)
        {
            case StatusEffectType.Freeze:
                return MonsterStatusEffectType.Freeze;

            case StatusEffectType.Paralysis:
                return MonsterStatusEffectType.Paralysis;

            case StatusEffectType.Slow:
                return MonsterStatusEffectType.Slow;

            case StatusEffectType.Sticky:
                return MonsterStatusEffectType.Sticky;

            case StatusEffectType.PlazmaSlow:
                return MonsterStatusEffectType.PlazmaSlow;

            case StatusEffectType.TraitSpeedBoost:
                return MonsterStatusEffectType.TraitSpeedBoost;

            default:
                return MonsterStatusEffectType.Slow;
        }
    }

    private bool HasMovementBlockingEffect()
    {
        return HasStatusEffect(StatusEffectType.Freeze) ||
            HasStatusEffect(StatusEffectType.Paralysis);
    }

    private void RefreshMoveSpeedMultiplier()
    {
        CurrentMoveSpeedMultiplier = CalculateMoveSpeedMultiplier();
        currentMoveSpeedMultiplierDebug = CurrentMoveSpeedMultiplier;
    }

    private float CalculateMoveSpeedMultiplier()
    {
        float multiplier = 1f;

        for (int i = 0; i < activeStatusEffects.Count; i++)
        {
            StatusEffectInstance effect = activeStatusEffects[i];
            if (effect.Type != StatusEffectType.Slow &&
                effect.Type != StatusEffectType.Sticky &&
                effect.Type != StatusEffectType.PlazmaSlow &&
                effect.Type != StatusEffectType.TraitSpeedBoost)
            {
                continue;
            }

            multiplier *= effect.Value;
        }

        MonsterStatusEffectController controller = CacheStatusEffectController();
        if (controller != null)
        {
            multiplier *= controller.GetMoveSpeedMultiplier();
        }

        return Mathf.Max(0f, multiplier);
    }

    private MonsterStatusEffectController CacheStatusEffectController()
    {
        if (statusEffectController == null)
        {
            statusEffectController = GetComponent<MonsterStatusEffectController>();
            if (statusEffectController == null)
            {
                statusEffectController = GetComponentInParent<MonsterStatusEffectController>();
            }
        }

        return statusEffectController;
    }

    private bool IsKnockbackActive()
    {
        return knockbackRemainingTime > 0f && knockbackVelocity.sqrMagnitude > minimumKnockbackSpeed * minimumKnockbackSpeed;
    }

    private void OnTriggerEnter(Collider other)
    {
        UpdateWallContact(other.gameObject, 1);
    }

    private void OnTriggerExit(Collider other)
    {
        UpdateWallContact(other.gameObject, -1);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        UpdateWallContact(other.gameObject, 1);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        UpdateWallContact(other.gameObject, -1);
    }

    private void UpdateWallContact(GameObject otherObject, int delta)
    {
        if (!IsWallObject(otherObject))
        {
            return;
        }

        wallContactCount = Mathf.Max(0, wallContactCount + delta);
        UpdateState();
    }

    private bool IsWallObject(GameObject otherObject)
    {
        if (otherObject == null)
        {
            return false;
        }

        bool matchesTag = !string.IsNullOrWhiteSpace(wallTag) && otherObject.tag == wallTag;
        bool matchesLayer = (wallLayerMask.value & (1 << otherObject.layer)) != 0;
        return matchesTag || matchesLayer;
    }

    private Camera CacheCamera()
    {
        if (movementCamera == null)
        {
            movementCamera = Camera.main;
        }

        return movementCamera;
    }

    private Animator CacheAnimator()
    {
        if (cachedAnimator == null)
        {
            cachedAnimator = GetComponentInChildren<Animator>();
        }

        return cachedAnimator;
    }
}
