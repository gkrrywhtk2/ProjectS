using UnityEngine;

[CreateAssetMenu(fileName = "BulletData", menuName = "ProjectS/Bullets/Bullet Data")]
public class BulletData : ScriptableObject
{
    [field: SerializeField] public GameObject Prefab { get; private set; }
    [field: SerializeField] public float FireInterval { get; private set; } = 1f;
    [field: SerializeField] public float Speed { get; private set; } = 12f;
    [field: SerializeField] public int Damage { get; private set; } = 1;
    [field: SerializeField] public int Penetration { get; private set; } = 0;
    [field: SerializeField] public float LifeTime { get; private set; } = 3f;
    [field: SerializeField] public int InitialPoolSize { get; private set; } = 8;
    [field: SerializeField] public LayerMask TargetLayers { get; private set; } = ~0;
}
