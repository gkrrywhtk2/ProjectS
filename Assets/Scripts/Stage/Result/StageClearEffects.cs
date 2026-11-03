using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Canvas effects that keep playing while the cleared stage is paused.</summary>
public sealed class StageClearEffects : MonoBehaviour
{
    [SerializeField] private Sprite raysSprite;
    [SerializeField] private Sprite glowSprite;
    [SerializeField] private Sprite sparkleSprite;
    [SerializeField] private Sprite[] confettiSprites;
    [SerializeField, Min(2f)] private float durationSeconds = 3.2f;

    const int SparkleCount = 12;
    const int ConfettiCount = 28;
    const float BurstDelay = 0.35f;

    [SerializeField] RectTransform effectRoot;
    [SerializeField] Image rays;
    [SerializeField] Image glow;
    [SerializeField] Image[] sparkles = new Image[SparkleCount];
    [SerializeField] Image[] confetti = new Image[ConfettiCount];
    Coroutine playRoutine;
    bool createdAtRuntime;

    // Fixed tutorial visuals are prepared in the scene and reused on every entry.
    public void PrepareVisuals(RectTransform badge) => EnsureVisuals(badge);

    public void Configure(Sprite rays, Sprite glow, Sprite sparkle, Sprite[] confetti, float duration)
    {
        raysSprite = rays;
        glowSprite = glow;
        sparkleSprite = sparkle;
        confettiSprites = confetti;
        durationSeconds = Mathf.Max(0.5f, duration);
    }

    public void Play(RectTransform badge)
    {
        Stop();
        if (badge == null || !isActiveAndEnabled)
        {
            return;
        }

        EnsureVisuals(badge);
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
        if (createdAtRuntime && effectRoot != null)
        {
            Destroy(effectRoot.gameObject);
        }
    }

    void EnsureVisuals(RectTransform badge)
    {
        if (effectRoot != null)
        {
            return;
        }

        createdAtRuntime = Application.isPlaying;
        GameObject root = new("StageClearEffects", typeof(RectTransform), typeof(CanvasGroup));
        root.layer = badge.gameObject.layer;
        effectRoot = (RectTransform)root.transform;
        effectRoot.SetParent(badge.parent, false);
        effectRoot.SetAsFirstSibling();
        effectRoot.sizeDelta = Vector2.zero;
        CanvasGroup group = root.GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        rays = CreateImage("VictoryRays", raysSprite, new Vector2(940f, 940f));
        glow = CreateImage("VictoryGlow", glowSprite, new Vector2(720f, 620f));
        for (int i = 0; i < SparkleCount; i++)
        {
            sparkles[i] = CreateImage($"Sparkle_{i}", sparkleSprite, Vector2.one * (85f + i % 3 * 15f));
        }

        for (int i = 0; i < ConfettiCount; i++)
        {
            Sprite sprite = confettiSprites != null && confettiSprites.Length > 0
                ? confettiSprites[i % confettiSprites.Length]
                : null;
            confetti[i] = CreateImage($"Confetti_{i}", sprite, Vector2.one * (52f + i % 4 * 8f));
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

        effectRoot.gameObject.SetActive(false);
        playRoutine = null;
    }

    void UpdateVisuals(float elapsed)
    {
        float fadeIn = Mathf.SmoothStep(0f, 1f, elapsed / 0.4f);
        float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, (elapsed - durationSeconds + 1f));
        float visibility = fadeIn * fadeOut;
        rays.color = new Color(1f, 0.83f, 0.36f, visibility * 0.42f);
        rays.rectTransform.localRotation = Quaternion.Euler(0f, 0f, elapsed * 22f);
        rays.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.65f, 1.1f, fadeIn);
        glow.color = new Color(1f, 0.75f, 0.25f, visibility * 0.4f);
        glow.rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(elapsed * 4f) * 0.06f);

        for (int i = 0; i < SparkleCount; i++)
        {
            float age = elapsed - BurstDelay - i % 3 * 0.08f;
            float progress = Mathf.Clamp01(age / 1.4f);
            float angle = (i * 360f / SparkleCount + 15f) * Mathf.Deg2Rad;
            Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
            float radius = Mathf.Lerp(200f, 470f, 1f - Mathf.Pow(1f - progress, 3f));
            Image sparkle = sparkles[i];
            sparkle.rectTransform.anchoredPosition = direction * radius;
            sparkle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 23f + progress * 90f);
            sparkle.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.2f, progress);
            sparkle.color = new Color(1f, 1f, 1f, age > 0f ? Mathf.Sin(progress * Mathf.PI) * fadeOut : 0f);
        }

        for (int i = 0; i < ConfettiCount; i++)
        {
            float age = Mathf.Max(0f, elapsed - BurstDelay - i % 7 * 0.035f);
            float side = i % 2 == 0 ? -1f : 1f;
            Vector2 origin = new(side * 240f, -100f);
            Vector2 velocity = new(side * (80f + i % 5 * 38f), 380f + i % 7 * 42f);
            Vector2 position = origin + velocity * age + Vector2.down * (220f * age * age);
            Image piece = confetti[i];
            piece.rectTransform.anchoredPosition = position;
            piece.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 37f + age * side * 150f);
            piece.rectTransform.localScale = new Vector3(0.35f + Mathf.Abs(Mathf.Cos(age * 7f + i)) * 0.65f, 1f, 1f);
            piece.color = new Color(1f, 1f, 1f, Mathf.Clamp01(age / 0.1f) * fadeOut);
        }
    }
}
