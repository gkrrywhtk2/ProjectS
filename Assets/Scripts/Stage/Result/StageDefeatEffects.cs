using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Plays a brief impact and falling fragments behind the defeat badge.</summary>
public sealed class StageDefeatEffects : MonoBehaviour
{
    [SerializeField] private Sprite glowSprite;
    [SerializeField] private Sprite shadowSprite;
    [SerializeField] private Sprite fragmentSprite;
    [SerializeField, Min(1.5f)] private float durationSeconds = 2.4f;

    const int FragmentCount = 18;
    const float ImpactDelay = 0.3f;
    const float ShakeDuration = 0.35f;

    RectTransform effectRoot;
    RectTransform animatedBadge;
    Vector2 badgeRestPosition;
    Image impact;
    Image shadow;
    readonly Image[] fragments = new Image[FragmentCount];
    Coroutine playRoutine;

    public void Play(RectTransform badge)
    {
        Stop();
        if (badge == null || !isActiveAndEnabled)
        {
            return;
        }

        EnsureVisuals(badge);
        animatedBadge = badge;
        badgeRestPosition = badge.anchoredPosition;
        effectRoot.localPosition = badge.localPosition;
        effectRoot.gameObject.SetActive(true);
        playRoutine = StartCoroutine(PlayRoutine());
    }

    public void Stop()
    {
        if (playRoutine != null)
        {
            StopCoroutine(playRoutine);
            playRoutine = null;
        }

        RestoreBadgePosition();
        if (effectRoot != null)
        {
            effectRoot.gameObject.SetActive(false);
        }
    }

    void OnDisable()
    {
        Stop();
    }

    void OnDestroy()
    {
        RestoreBadgePosition();
        if (effectRoot != null)
        {
            Destroy(effectRoot.gameObject);
        }
    }

    void RestoreBadgePosition()
    {
        if (animatedBadge != null)
        {
            animatedBadge.anchoredPosition = badgeRestPosition;
            animatedBadge = null;
        }
    }

    void EnsureVisuals(RectTransform badge)
    {
        if (effectRoot != null)
        {
            return;
        }

        GameObject root = new("StageDefeatEffects", typeof(RectTransform), typeof(CanvasGroup));
        root.layer = badge.gameObject.layer;
        effectRoot = (RectTransform)root.transform;
        effectRoot.SetParent(badge.parent, false);
        effectRoot.SetAsFirstSibling();
        effectRoot.sizeDelta = Vector2.zero;
        CanvasGroup group = root.GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        shadow = CreateImage("DefeatShadow", shadowSprite, new Vector2(790f, 530f));
        impact = CreateImage("DefeatImpact", glowSprite, new Vector2(800f, 570f));
        for (int i = 0; i < FragmentCount; i++)
        {
            fragments[i] = CreateImage($"FallingFragment_{i}", fragmentSprite, Vector2.one * (42f + i % 4 * 10f));
        }
    }

    Image CreateImage(string objectName, Sprite sprite, Vector2 size)
    {
        GameObject imageObject = new(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.layer = effectRoot.gameObject.layer;
        Image image = imageObject.GetComponent<Image>();
        image.rectTransform.SetParent(effectRoot, false);
        image.rectTransform.sizeDelta = size;
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.enabled = sprite != null;
        image.color = Color.clear;
        return image;
    }

    IEnumerator PlayRoutine()
    {
        float elapsed = 0f;
        while (elapsed < durationSeconds)
        {
            UpdateVisuals(elapsed);
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }

        RestoreBadgePosition();
        effectRoot.gameObject.SetActive(false);
        playRoutine = null;
    }

    void UpdateVisuals(float elapsed)
    {
        float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, (elapsed - durationSeconds + 0.8f) / 0.8f);
        float shadowAlpha = Mathf.SmoothStep(0f, 1f, elapsed / 0.35f) * fadeOut;
        shadow.color = new Color(0.16f, 0.025f, 0.055f, shadowAlpha * 0.7f);
        shadow.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.8f, 1.1f, elapsed / durationSeconds);

        float impactAge = elapsed - ImpactDelay;
        float impactProgress = Mathf.Clamp01(impactAge / 0.7f);
        float impactAlpha = impactAge > 0f ? Mathf.Sin(impactProgress * Mathf.PI) : 0f;
        impact.color = new Color(0.95f, 0.09f, 0.06f, impactAlpha * 0.65f * fadeOut);
        impact.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.65f, 1.2f, impactProgress);

        if (animatedBadge != null)
        {
            float shakeProgress = Mathf.Clamp01(impactAge / ShakeDuration);
            float shake = impactAge > 0f
                ? Mathf.Sin(shakeProgress * Mathf.PI * 6f) * (1f - shakeProgress) * 10f
                : 0f;
            animatedBadge.anchoredPosition = badgeRestPosition + Vector2.right * shake;
        }

        for (int i = 0; i < FragmentCount; i++)
        {
            float age = Mathf.Max(0f, elapsed - ImpactDelay - i % 3 * 0.055f);
            float side = i % 2 == 0 ? -1f : 1f;
            Vector2 origin = new(side * (150f + i % 5 * 25f), 130f - i % 4 * 55f);
            Vector2 velocity = new(side * (45f + i % 4 * 20f), -35f - i % 5 * 12f);
            Image fragment = fragments[i];
            fragment.rectTransform.anchoredPosition = origin + velocity * age + Vector2.down * (110f * age * age);
            fragment.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 29f + side * age * 65f);
            fragment.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.35f, age / durationSeconds);
            float alpha = Mathf.Clamp01(age / 0.12f) * fadeOut * 0.8f;
            fragment.color = i % 3 == 0
                ? new Color(0.45f, 0.3f, 0.32f, alpha)
                : new Color(0.9f, 0.16f, 0.08f, alpha);
        }
    }
}
