using UnityEngine;

public class MonsterVisual : MonoBehaviour
{
    [SerializeField] private Animator targetAnimator;
    [SerializeField] private SpriteRenderer targetSpriteRenderer;
    [SerializeField, Min(0f)] private float hitColorDuration = 0.08f;
    public GameObject flame;
    public GameObject poision;
    public Color hitColor = new(1f, 0.25f, 0.25f, 1f);

    private SpriteRenderer[] spriteRenderers;
    private Color[] originalSpriteColors;
    private Coroutine hitColorCoroutine;
    public Canvas SliderRoot;

    private void Awake()
    {
        CacheAnimator();
        CacheSpriteRenderers();
        StoreOriginalSpriteColors();
    }

    private void OnEnable()
    {
        RestoreOriginalSpriteColors();
        RandomizeAnimatorStartFrame();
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
        if (isActiveAndEnabled)
        {
            RandomizeAnimatorStartFrame();
        }
    }

    public bool TryGetTargetSortingInfo(out int sortingLayerId, out int sortingOrder)
    {
        SpriteRenderer renderer = CacheTargetSpriteRenderer();
        if (renderer == null)
        {
            sortingLayerId = 0;
            sortingOrder = 0;
            return false;
        }

        sortingLayerId = renderer.sortingLayerID;
        sortingOrder = renderer.sortingOrder;
        return true;
    }

    public bool TryGetVisualBounds(out Bounds bounds)
    {
        SpriteRenderer renderer = CacheTargetSpriteRenderer();
        if (renderer == null)
        {
            bounds = default;
            return false;
        }

        bounds = renderer.bounds;
        return true;
    }

    private Animator CacheAnimator()
    {
        if (targetAnimator == null)
        {
            targetAnimator = GetComponentInChildren<Animator>();
        }

        return targetAnimator;
    }

    private void RandomizeAnimatorStartFrame()
    {
        Animator animator = CacheAnimator();
        if (!isActiveAndEnabled
            || animator == null
            || animator.runtimeAnimatorController == null
            || animator.layerCount <= 0)
        {
            return;
        }

        animator.Update(0f);
        for (int layerIndex = 0; layerIndex < animator.layerCount; layerIndex++)
        {
            AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(layerIndex);
            if (stateInfo.fullPathHash == 0)
            {
                continue;
            }

            animator.Play(stateInfo.fullPathHash, layerIndex, Random.value);
        }

        animator.Update(0f);
    }

    private SpriteRenderer CacheTargetSpriteRenderer()
    {
        if (targetSpriteRenderer == null)
        {
            targetSpriteRenderer = GetComponent<SpriteRenderer>();
        }

        return targetSpriteRenderer;
    }

    private SpriteRenderer[] CacheSpriteRenderers()
    {
        if (spriteRenderers == null || spriteRenderers.Length == 0)
        {
            SpriteRenderer targetRenderer = CacheTargetSpriteRenderer();
            spriteRenderers = targetRenderer != null
                ? new[] { targetRenderer }
                : System.Array.Empty<SpriteRenderer>();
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
