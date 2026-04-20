using UnityEngine;

public class FireBullet : NormalBullet
{
    [Header("Burn Settings")]
    [SerializeField] int burnDamage = 1;
    [SerializeField] float burnDuration = 2f;
    [SerializeField] float burnTickInterval = 0.5f;

    protected override void ApplyImpact(Collider2D other)
    {
        base.ApplyImpact(other);

        IFireStatusReceiver fireStatusReceiver = other.GetComponent<IFireStatusReceiver>();
        fireStatusReceiver?.ApplyBurn(
            burnDamage,
            burnDuration,
            burnTickInterval);
    }
}
