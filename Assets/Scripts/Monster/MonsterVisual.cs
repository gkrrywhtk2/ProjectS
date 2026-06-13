using UnityEngine;

public class MonsterVisual : MonoBehaviour
{
    [SerializeField] private Animator targetAnimator;
    [SerializeField, Min(0f)] private float hitColorDuration = 0.08f;
    public GameObject flame;
    public GameObject poision;
    public Color hitColor = new(1f, 0.25f, 0.25f, 1f);

    private SpriteRenderer[] spriteRenderers;
    private Color[] originalSpriteColors;
    private Coroutine hitColorCoroutine;

    private void Awake()
    {
        CacheAnimator();
        CacheSpriteRenderers();
        StoreOriginalSpriteColors();
    }

    private void OnEnable()
    {
        RestoreOriginalSpriteColors();
    }

    private void OnDisable()
    {
        if (hitColorCoroutine != null)
        {
            StopCoroutine(hitColorCoroutine);
            hitColorCoroutine = null;
        }

        RestoreOriginalSpriteColors();
    }

    public void PlayHitFlash()
    {
        CacheSpriteRenderers();
        if (spriteRenderers == null || spriteRenderers.Length == 0 || hitColorDuration <= 0f)
        {
            return;
        }

        if (hitColorCoroutine != null)
        {
            StopCoroutine(hitColorCoroutine);
        }

        hitColorCoroutine = StartCoroutine(HitFlashRoutine());
    }

    public void SetAnimatorController(RuntimeAnimatorController controller)
    {
        Animator animator = CacheAnimator();
        if (animator == null)
        {
            Debug.LogWarning($"[MonsterVisual] Animator is missing on {name}.");
            return;
        }

        if (controller == null)
        {
            Debug.LogWarning($"[MonsterVisual] Animator controller is missing on {name}.");
            return;
        }

        animator.runtimeAnimatorController = controller;
    }

    private Animator CacheAnimator()
    {
        if (targetAnimator == null)
        {
            targetAnimator = GetComponentInChildren<Animator>();
        }

        return targetAnimator;
    }

    private SpriteRenderer[] CacheSpriteRenderers()
    {
        if (spriteRenderers == null || spriteRenderers.Length == 0)
        {
            spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
            StoreOriginalSpriteColors();
        }

        return spriteRenderers;
    }

    private void StoreOriginalSpriteColors()
    {
        if (spriteRenderers == null)
        {
            return;
        }

        originalSpriteColors = new Color[spriteRenderers.Length];
        for (int index = 0; index < spriteRenderers.Length; index++)
        {
            originalSpriteColors[index] = spriteRenderers[index] != null
                ? spriteRenderers[index].color
                : Color.white;
        }
    }

    private System.Collections.IEnumerator HitFlashRoutine()
    {
        SetSpriteColors(hitColor);
        yield return new WaitForSeconds(hitColorDuration);
        RestoreOriginalSpriteColors();
        hitColorCoroutine = null;
    }

    private void SetSpriteColors(Color color)
    {
        for (int index = 0; index < spriteRenderers.Length; index++)
        {
            if (spriteRenderers[index] != null)
            {
                spriteRenderers[index].color = color;
            }
        }
    }

    private void RestoreOriginalSpriteColors()
    {
        if (spriteRenderers == null || originalSpriteColors == null)
        {
            return;
        }

        int count = Mathf.Min(spriteRenderers.Length, originalSpriteColors.Length);
        for (int index = 0; index < count; index++)
        {
            if (spriteRenderers[index] != null)
            {
                spriteRenderers[index].color = originalSpriteColors[index];
            }
        }
    }
}
