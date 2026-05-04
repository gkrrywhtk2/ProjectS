using UnityEngine;

public class MonsterAttack : MonoBehaviour
{
    [Header("Monster Data")]
    [SerializeField] private MonsterData monsterData;

    [Header("Attack")]
    [SerializeField] private float attackPower = 1f;
    [SerializeField] private float attacksPerSecond = 0.75f;
    [SerializeField] private bool attackImmediatelyOnContact = true;

    private MonsterMovement monsterMovement;
    private Box_Health attackTarget;
    private float attackTimer;

    private void Awake()
    {
        monsterMovement = GetComponent<MonsterMovement>();
    }

    private void OnEnable()
    {
        attackTarget = null;
        attackTimer = attackImmediatelyOnContact ? 0f : GetAttackInterval();
    }

    private void Update()
    {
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
        attacksPerSecond = monsterData.AttackSpeedValue;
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
        return attacksPerSecond > 0f ? 1f / attacksPerSecond : float.PositiveInfinity;
    }

    private void OnTriggerEnter(Collider other)
    {
        TrySetAttackTarget(other.gameObject);
    }

    private void OnTriggerExit(Collider other)
    {
        TryClearAttackTarget(other.gameObject);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TrySetAttackTarget(other.gameObject);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        TryClearAttackTarget(other.gameObject);
    }

    private void TrySetAttackTarget(GameObject otherObject)
    {
        Box_Health boxHealth = FindBoxHealth(otherObject);
        if (boxHealth == null)
        {
            return;
        }

        attackTarget = boxHealth;
        attackTimer = attackImmediatelyOnContact ? 0f : GetAttackInterval();
    }

    private void TryClearAttackTarget(GameObject otherObject)
    {
        if (attackTarget == null)
        {
            return;
        }

        Box_Health boxHealth = FindBoxHealth(otherObject);
        if (boxHealth == attackTarget)
        {
            attackTarget = null;
        }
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

    private void OnValidate()
    {
        attackPower = Mathf.Max(0f, attackPower);
        attacksPerSecond = Mathf.Max(0f, attacksPerSecond);
    }
}
