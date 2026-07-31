using UnityEngine;

public class MonsterBullet : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    public Collider2D hitbox;

    private Rigidbody2D cachedRigidbody;
    private Vector2 moveDirection = Vector2.down;
    private LayerMask targetLayerMask;
    private Transform ownerRoot;
    private float damage;
    private float remainingLifeTime;
    private bool isInitialized;

    private void Awake()
    {
        CacheComponents();
    }

    private void Update()
    {
        if (!isInitialized)
        {
            return;
        }

        remainingLifeTime -= Time.deltaTime;
        if (remainingLifeTime <= 0f)
        {
            Destroy(gameObject);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryHit(other);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryHit(collision.collider);
    }

    public void Initialize(
        float damageValue,
        Vector2 direction,
        float speed,
        float lifeTime,
        LayerMask targetLayers,
        Transform sourceRoot)
    {
        CacheComponents();

        damage = Mathf.Max(0f, damageValue);
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.down;
        targetLayerMask = targetLayers;
        ownerRoot = sourceRoot;
        remainingLifeTime = Mathf.Max(0.01f, lifeTime);
        transform.up = moveDirection;
        isInitialized = true;

        if (hitbox != null)
        {
            hitbox.enabled = true;
        }

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = moveDirection * Mathf.Max(0f, speed);
        }
    }

    private void TryHit(Collider2D other)
    {
        if (!isInitialized || other == null || !CanHit(other))
        {
            return;
        }

        Box_Health targetHealth = FindBoxHealth(other.gameObject);
        if (targetHealth == null || targetHealth.IsDead)
        {
            return;
        }

        targetHealth.TakeDamage(damage);
        Destroy(gameObject);
    }

    private bool CanHit(Collider2D other)
    {
        if (ownerRoot != null && other.transform.root == ownerRoot)
        {
            return false;
        }

        int layerMask = 1 << other.gameObject.layer;
        return (targetLayerMask.value & layerMask) != 0;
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

    private void CacheComponents()
    {
        if (hitbox == null)
        {
            hitbox = GetComponentInChildren<Collider2D>();
        }

        if (hitbox != null)
        {
            hitbox.isTrigger = true;
        }

        if (cachedRigidbody == null)
        {
            cachedRigidbody = GetComponent<Rigidbody2D>();
        }

        if (cachedRigidbody == null)
        {
            cachedRigidbody = gameObject.AddComponent<Rigidbody2D>();
        }

        cachedRigidbody.bodyType = RigidbodyType2D.Kinematic;
        cachedRigidbody.gravityScale = 0f;
        cachedRigidbody.freezeRotation = true;
    }
}
