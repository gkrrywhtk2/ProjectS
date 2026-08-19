using System.Collections;
using UnityEngine;

public class PeriodicChanceSpeedBoostMonsterTraitRuntime : MonoBehaviour, IMonsterTraitRuntime
{
    private Monster_Health monsterHealth;
    private MonsterMovement monsterMovement;
    private float checkIntervalSeconds = 3f;
    private float triggerChance = 0.5f;
    private float boostDurationSeconds = 1f;
    private float speedMultiplier = 2f;
    private Coroutine boostRoutine;

    public void Initialize(
        Monster_Health health,
        MonsterMovement movement,
        float intervalSeconds,
        float chance,
        float durationSeconds,
        float multiplier)
    {
        monsterHealth = health;
        monsterMovement = movement;
        checkIntervalSeconds = Mathf.Max(0.01f, intervalSeconds);
        triggerChance = Mathf.Clamp01(chance);
        boostDurationSeconds = Mathf.Max(0.01f, durationSeconds);
        speedMultiplier = Mathf.Max(0f, multiplier);
        enabled = true;
        Restart();
    }

    public void ResetTraitRuntime()
    {
        Stop();
        monsterHealth = null;
        monsterMovement = null;
        enabled = false;
    }

    private void OnEnable()
    {
        Restart();
    }

    private void OnDisable()
    {
        Stop();
    }

    private void Restart()
    {
        Stop();
        if (isActiveAndEnabled && monsterMovement != null)
        {
            boostRoutine = StartCoroutine(BoostRoutine());
        }
    }

    private void Stop()
    {
        if (boostRoutine == null)
        {
            return;
        }

        StopCoroutine(boostRoutine);
        boostRoutine = null;
    }

    private IEnumerator BoostRoutine()
    {
        WaitForSeconds checkWait = new(checkIntervalSeconds);
        while (monsterMovement != null && (monsterHealth == null || !monsterHealth.IsDead))
        {
            yield return checkWait;

            if (monsterMovement == null || (monsterHealth != null && monsterHealth.IsDead))
            {
                yield break;
            }

            if (Random.value <= triggerChance)
            {
                monsterMovement.ApplyTraitSpeedBoost(speedMultiplier, boostDurationSeconds);
            }
        }
    }
}
