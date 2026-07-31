using System.Collections;
using UnityEngine;

public class EnhancementCircle : MonoBehaviour
{
    [SerializeField] private ParticleSystem visual;

    ParticleSystem[] particleSystems;
    Vector3 baseLocalScale;
    bool hasBaseLocalScale;
    Coroutine scaleRoutine;

    void Awake()
    {
        CacheBaseLocalScale();
        CacheParticles();
    }

    public void InitializeAt(Vector3 worldPosition, Quaternion worldRotation, Transform worldParent, float scaleMultiplier)
    {
        CacheBaseLocalScale();

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        StopScaleRoutine();

        if (worldParent != null)
        {
            transform.SetParent(worldParent, true);
        }

        transform.SetPositionAndRotation(worldPosition, worldRotation);
        transform.localScale = baseLocalScale * Mathf.Max(0.1f, scaleMultiplier);

        Play();
    }

    public void Play()
    {
        CacheParticles();

        if (particleSystems == null)
        {
            return;
        }

        foreach (ParticleSystem particleSystem in particleSystems)
        {
            if (particleSystem == null)
            {
                continue;
            }

            particleSystem.Clear(true);
            particleSystem.Play(true);
        }
    }

    public void Stop()
    {
        CacheParticles();

        if (particleSystems == null)
        {
            return;
        }

        foreach (ParticleSystem particleSystem in particleSystems)
        {
            if (particleSystem != null)
            {
                particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }

    public void StopAndDeactivate()
    {
        StopScaleRoutine();
        Stop();
        gameObject.SetActive(false);
    }

    public void ShrinkAndDeactivate(float shrinkDuration)
    {
        CacheBaseLocalScale();

        if (shrinkDuration <= 0f || !gameObject.activeInHierarchy)
        {
            StopAndDeactivate();
            return;
        }

        StopScaleRoutine();
        scaleRoutine = StartCoroutine(ShrinkAndDeactivateRoutine(shrinkDuration));
    }

    IEnumerator ShrinkAndDeactivateRoutine(float shrinkDuration)
    {
        CacheParticles();

        if (particleSystems != null)
        {
            foreach (ParticleSystem particleSystem in particleSystems)
            {
                if (particleSystem != null)
                {
                    particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        Vector3 startScale = transform.localScale;
        float elapsed = 0f;

        while (elapsed < shrinkDuration)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(elapsed / shrinkDuration);
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, progress);
            yield return null;
        }

        transform.localScale = Vector3.zero;
        Stop();
        gameObject.SetActive(false);
        transform.localScale = startScale;
        scaleRoutine = null;
    }

    void StopScaleRoutine()
    {
        if (scaleRoutine == null)
        {
            return;
        }

        StopCoroutine(scaleRoutine);
        scaleRoutine = null;
    }

    void OnDisable()
    {
        scaleRoutine = null;
    }

    void CacheBaseLocalScale()
    {
        if (hasBaseLocalScale)
        {
            return;
        }

        baseLocalScale = transform.localScale;
        hasBaseLocalScale = true;
    }

    void CacheParticles()
    {
        if (particleSystems != null)
        {
            return;
        }

        if (visual == null)
        {
            visual = GetComponentInChildren<ParticleSystem>(true);
        }

        particleSystems = GetComponentsInChildren<ParticleSystem>(true);
    }
}
