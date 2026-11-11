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

    [Header("Ranged Attack")]
    [SerializeField] private GameObject defaultMonsterBulletPrefab;
    [SerializeField, Min(0f)] private float monsterBulletSpeed = 5f;
    [SerializeField, Min(0.01f)] private float monsterBulletLifeTime = 3f;
    [SerializeField] private Vector2 monsterBulletSpawnOffset = Vector2.zero;
    // [SerializeField] private bool showAttackRayGizmo = true;
    // [SerializeField] private Color attackRayGizmoColor = Color.red;

    private MonsterMovement monsterMovement;
    private Box_Health attackTarget;
    private MonsterData.AttackType attackType = MonsterData.AttackType.Melee;
    private GameObject monsterBulletPrefab;
    private float attackTimer;
    private bool recordedBoxReach;
    private Monster_Health healthOwner;
    private bool attackWarningIssued;

    private void Awake()
    {
        monsterMovement = GetComponent<MonsterMovement>();
        CacheHealthOwner();
        SetDefaultAttackTargetLayerMask();
    }

    private void OnEnable()
    {
        if (healthOwner == null) CacheHealthOwner();
        monsterMovement?.SetAttackTargetInRange(false);
        attackTarget = null;
        attackTimer = GetAttackInterval();
        recordedBoxReach = false;
        attackWarningIssued = false;
    }

    private void Update()
    {
        UpdateAttackTargetInRange();

        if (!CanAttack())
        {
            return;
        }

        attackTimer -= Time.deltaTime;
        WarnBeforeBossAttack();
        if (attackTimer > 0f)
        {
            return;
        }

        Attack();
        attackTimer = GetAttackInterval();
        attackWarningIssued = false;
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
        attackType = monsterData.MonsterAttackType;
        monsterBulletPrefab = monsterData.MonsterBulletPrefab != null
            ? monsterData.MonsterBulletPrefab
            : defaultMonsterBulletPrefab;
        monsterBulletSpeed = monsterData.MonsterBulletSpeed;
        monsterBulletLifeTime = monsterData.MonsterBulletLifeTime;
        monsterBulletSpawnOffset = monsterData.MonsterBulletSpawnOffset;
    }

    public void SetRuntimeAttackPower(float value) { attackPower = Mathf.Max(0f, value); }

    private void CacheHealthOwner()
    {
        healthOwner = GetComponentInParent<Monster_Health>();
        if (healthOwner == null) healthOwner = GetComponentInChildren<Monster_Health>(true);
    }

    private void WarnBeforeBossAttack()
    {
        if (attackWarningIssued || attackTarget == null || attackTarget.IsDead || healthOwner == null || healthOwner.IsDead
            || !healthOwner.IsFixedBoss && healthOwner.DailyQuestKillObjectiveType != DailyQuestObjectiveType.BossKills
            || attackTimer <= 0f || attackTimer > Mathf.Min(.45f, GetAttackInterval() * .35f)) return;
        attackWarningIssued = true;
        UiAudioFeedback.Present(ProjectS.Audio.SoundId.BossAttackWarning, UiAudioFeedback.Begin());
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

        switch (attackType)
        {
            case MonsterData.AttackType.Ranged:
                FireMonsterBullet();
                break;

            default:
                attackTarget.TakeDamage(attackPower);
                break;
        }
    }

    private void FireMonsterBullet()
    {
        if (monsterBulletPrefab == null)
        {
            Debug.LogWarning($"[MonsterAttack] Ranged monster is missing a MonsterBullet prefab: {name}", this);
            return;
        }

        Vector2 spawnPosition = (Vector2)transform.position + attackRayOriginOffset + monsterBulletSpawnOffset;
        GameObject bulletObject = Instantiate(monsterBulletPrefab, spawnPosition, Quaternion.identity);
        MonsterBullet monsterBullet = bulletObject.GetComponent<MonsterBullet>();
        if (monsterBullet == null)
        {
            Debug.LogWarning($"[MonsterAttack] MonsterBullet prefab is missing a MonsterBullet component: {monsterBulletPrefab.name}", this);
            Destroy(bulletObject);
            return;
        }

        monsterBullet.Initialize(
            attackPower,
            Vector2.down,
            monsterBulletSpeed,
            monsterBulletLifeTime,
            attackTargetLayerMask,
            transform.root);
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
            attackWarningIssued = false;
        }

        if (!recordedBoxReach)
        {
            recordedBoxReach = true;
            attackTarget.NotifyMonsterReachedBox();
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
        monsterBulletSpeed = Mathf.Max(0f, monsterBulletSpeed);
        monsterBulletLifeTime = Mathf.Max(0.01f, monsterBulletLifeTime);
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
