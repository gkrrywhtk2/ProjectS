using System.Collections.Generic;
using UnityEngine;

public class ElectroShock : MonoBehaviour
{
    class TargetTickState
    {
        public Collider2D Collider { get; }
        public float Timer { get; set; }

        public TargetTickState(Collider2D targetCollider, float timer)
        {
            Collider = targetCollider;
            Timer = timer;
        }
    }

    readonly List<TargetTickState> overlappingTargets = new();

    Collider2D[] cachedColliders;
    Rigidbody2D cachedRigidbody;
    Transform ownerRoot;
    DamageContext damageContext;
    LayerMask targetLayers;
    float remainingDuration;
    float damageInterval = 1f;
    bool isInitialized;

    public bool IsRunning => isInitialized;

    void Awake()
    {
        cachedColliders = GetComponents<Collider2D>();
        cachedRigidbody = GetComponent<Rigidbody2D>();
        SetCollidersAsTriggers();

        if (cachedRigidbody != null)
        {
            cachedRigidbody.simulated = false;
        }
    }

    void OnEnable()
    {
        SetCollidersEnabled(true);
    }

    void OnDisable()
    {
        ClearRuntimeState();
    }

    public void Initialize(ElectroShockSpawnContext context)
    {
        ClearRuntimeState();

        damageContext = context.DamageContext;
        ownerRoot = context.OwnerRoot;
        targetLayers = context.RuntimeData.TargetLayers;
        remainingDuration = context.RuntimeData.ActiveDuration;
        damageInterval = context.RuntimeData.DamageInterval;
        isInitialized = true;

       // transform.localPosition = Vector3.zero;
        //transform.localRotation = Quaternion.identity;
        SetCollidersAsTriggers();
        SetCollidersEnabled(true);

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = true;
        }
    }

    void Update()
    {
        if (!isInitialized)
        {
            return;
        }

        remainingDuration -= Time.deltaTime;
        UpdateOverlappingTargetTicks();

        if (remainingDuration <= 0f)
        {
            Stop();
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!isInitialized || !CanDamage(other) || ContainsTarget(other))
        {
            return;
        }

        if (TryDamage(other))
        {
            overlappingTargets.Add(new TargetTickState(other, damageInterval));
        }
    }

    void OnTriggerExit2D(Collider2D other)
    {
        RemoveTarget(other);
    }

    public void Stop()
    {
        ClearRuntimeState();
        gameObject.SetActive(false);
    }

    void UpdateOverlappingTargetTicks()
    {
        for (int index = overlappingTargets.Count - 1; index >= 0; index--)
        {
            TargetTickState targetState = overlappingTargets[index];
            Collider2D targetCollider = targetState.Collider;
            if (!CanDamage(targetCollider))
            {
                overlappingTargets.RemoveAt(index);
                continue;
            }

            targetState.Timer -= Time.deltaTime;
            if (targetState.Timer > 0f)
            {
                continue;
            }

            if (!TryDamage(targetCollider))
            {
                overlappingTargets.RemoveAt(index);
                continue;
            }

            targetState.Timer += damageInterval;
        }
    }

    bool TryDamage(Collider2D targetCollider)
    {
        IDamageable damageable = targetCollider.GetComponentInParent<IDamageable>();
        if (damageable == null)
        {
            return false;
        }

        damageable.TakeDamage(damageContext);
        return true;
    }

    bool ContainsTarget(Collider2D targetCollider)
    {
        foreach (TargetTickState targetState in overlappingTargets)
        {
            if (targetState.Collider == targetCollider)
            {
                return true;
            }
        }

        return false;
    }

    void RemoveTarget(Collider2D targetCollider)
    {
        for (int index = overlappingTargets.Count - 1; index >= 0; index--)
        {
            if (overlappingTargets[index].Collider == targetCollider)
            {
                overlappingTargets.RemoveAt(index);
                return;
            }
        }
    }

    bool CanDamage(Collider2D other)
    {
        if (other == null || !other.isActiveAndEnabled)
        {
            return false;
        }

        if (ownerRoot != null && other.transform.root == ownerRoot)
        {
            return false;
        }

        int layerMask = 1 << other.gameObject.layer;
        return (targetLayers.value & layerMask) != 0;
    }

    void ClearRuntimeState()
    {
        overlappingTargets.Clear();
        ownerRoot = null;
        damageContext = default;
        targetLayers = 0;
        remainingDuration = 0f;
        isInitialized = false;

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }
    }

    void SetCollidersAsTriggers()
    {
        if (cachedColliders == null)
        {
            return;
        }

        foreach (Collider2D cachedCollider in cachedColliders)
        {
            if (cachedCollider != null)
            {
                cachedCollider.isTrigger = true;
            }
        }
    }

    void SetCollidersEnabled(bool isEnabled)
    {
        if (cachedColliders == null)
        {
            return;
        }

        foreach (Collider2D cachedCollider in cachedColliders)
        {
            if (cachedCollider != null)
            {
                cachedCollider.enabled = isEnabled;
            }
        }
    }
}
