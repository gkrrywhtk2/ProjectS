using UnityEngine;

public interface IPoolableBullet
{
    BulletData Data { get; }
    GameObject BulletObject { get; }
    Transform BulletTransform { get; }

    void ConfigurePool(BulletsPolling pool, BulletData bulletData);
    void Initialize(
        BulletData bulletData,
        DamageContext damageContext,
        BulletRuntimeData runtimeData,
        Vector3 position,
        Vector2 direction,
        BulletsPolling pool,
        Transform spawnOwnerRoot);
}
