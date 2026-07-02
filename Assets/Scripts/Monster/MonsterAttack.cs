using UnityEngine;
using UnityEngine.Serialization;

public class MonsterAttack : MonoBehaviour
{
    [Header("Monster Data")]
    [SerializeField] private MonsterData monsterData;

    [Header("Attack")]
    [SerializeField] private float attackPower = 1f;
    [FormerlySerializedAs("attacksPerSecond")]
    [SerializeField] private float attackIntervalSeconds = 1f;
    [SerializeField, Min(0f)] private float attackRangeDistance = 1f;
    [SerializeField] private Vector2 attackRayOriginOffset = Vector2.zero;
    [SerializeField] private LayerMask attackTargetLayerMask;
    // [SerializeField] private bool showAttackRayGizmo = true;
    // [SerializeField] private Color attackRayGizmoColor = Color.red;

    private MonsterMovement monsterMovement;
    private Box_Health attackTarget;
    private float attackTimer;

    private void Awake()
    {
        monsterMovement = GetComponent<MonsterMovement>();
        SetDefaultAttackTargetLayerMask();
    }

    private void OnEnable()
    {
        monsterMovement?.SetAttackTargetInRange(false);
        attackTarget = null;
        attackTimer = GetAttackInterval();
    }

    private void Update()
    {
        UpdateAttackTargetInRange();

        if (!CanAttack())
        {
            return;
        }

        attackTimer -= Time.deltaTime;
        if (attackTimer > 0f)
        {
            return;
        }

        Attack();
        attackTimer = GetAttackInterval();
    }

    public void SetMonsterData(MonsterData data)
    {
        monsterData = data;
        if (monsterData == null)
        {
            return;
        }

        attackPower = monsterData.AttackPowerValue;
        attackIntervalSeconds = monsterData.AttackIntervalSeconds;
        attackRangeDistance = monsterData.AttackRangeDistance;
    }

    private bool CanAttack()
    {
        if (attackTarget == null || attackTarget.IsDead)
        {
            return false;
        }

        return monsterMovement == null
            || monsterMovement.CurrentState == MonsterMovement.MonsterState.Attacking;
    }

    private void Attack()
    {
        if (attackTarget == null)
        {
            return;
        }

        attackTarget.TakeDamage(attackPower);
    }

    private float GetAttackInterval()
    {
        return attackIntervalSeconds > 0f ? attackIntervalSeconds : float.PositiveInfinity;
    }

    private void UpdateAttackTargetInRange()
    {
        Box_Health detectedTarget = FindAttackTargetInRange();
        bool hasTargetInRange = detectedTarget != null && !detectedTarget.IsDead;

        if (!hasTargetInRange)
        {
            attackTarget = null;
            monsterMovement?.SetAttackTargetInRange(false);
            return;
        }

        if (detectedTarget != attackTarget)
        {
            attackTarget = detectedTarget;
            attackTimer = GetAttackInterval();
        }

        monsterMovement?.SetAttackTargetInRange(true);
    }

    private Box_Health FindAttackTargetInRange()
    {
        Vector2 rayOrigin = (Vector2)transform.position + attackRayOriginOffset;
        RaycastHit2D hit = Physics2D.Raycast(
            rayOrigin,
            Vector2.down,
            attackRangeDistance,
            attackTargetLayerMask
        );

        return hit.collider != null ? FindBoxHealth(hit.collider.gameObject) : null;
    }

    private static Box_Health FindBoxHealth(GameObject otherObject)
    {
        if (otherObject == null)
        {
            return null;
        }

        Box_Health boxHealth = otherObject.GetComponentInParent<Box_Health>();
        if (boxHealth != null)
        {
            return boxHealth;
        }

        return otherObject.GetComponentInChildren<Box_Health>();
    }

    private void SetDefaultAttackTargetLayerMask()
    {
        if (attackTargetLayerMask.value != 0)
        {
            return;
        }

        int wallLayer = LayerMask.NameToLayer("Wall");
        if (wallLayer >= 0)
        {
            attackTargetLayerMask = 1 << wallLayer;
        }
    }

    private void OnValidate()
    {
        attackPower = Mathf.Max(0f, attackPower);
        attackIntervalSeconds = Mathf.Max(0f, attackIntervalSeconds);
        attackRangeDistance = Mathf.Max(0f, attackRangeDistance);
        SetDefaultAttackTargetLayerMask();
    }

    // private void OnDrawGizmos()
    // {
    //     DrawAttackRayGizmo();
    // }
    //
    // private void DrawAttackRayGizmo()
    // {
    //     if (!showAttackRayGizmo)
    //     {
    //         return;
    //     }
    //
    //     Vector3 rayOrigin = transform.position + (Vector3)attackRayOriginOffset;
    //     Vector3 rayEnd = rayOrigin + Vector3.down * attackRangeDistance;
    //
    //     Color previousColor = Gizmos.color;
    //     Gizmos.color = attackRayGizmoColor;
    //     Gizmos.DrawLine(rayOrigin, rayEnd);
    //     Gizmos.DrawWireSphere(rayOrigin, 0.04f);
    //     Gizmos.DrawWireSphere(rayEnd, 0.04f);
    //     Gizmos.color = previousColor;
    // }
}
