using UnityEngine;

public class DiscoBall : MonoBehaviour
{
    Rigidbody2D cachedRigidbody;
    BulletEffectPooling effectPool;
    GameObject sourcePrefab;
    Vector2 moveDirection = Vector2.up;
    DamageContext damageContext;
    float remainingLifetime;
    int remainingPenetration;
    float runtimeSpeed;
    bool isInitialized;
     protected virtual void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
    }
}
