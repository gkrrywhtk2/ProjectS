using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Layered, unscaled menu animation. Never changes the boss battle or its score.</summary>
[DisallowMultipleComponent]
public sealed class BossStageEntryMotion : MonoBehaviour
{
    [Header("Season Artwork")]
    [SerializeField] Image artwork;
    [SerializeField] Sprite cleanBackground;
    [SerializeField] Sprite bossSprite;
    [SerializeField] Sprite[] heroSprites;
    [SerializeField] Sprite glowSprite;
    [SerializeField] Sprite sparkSprite;
    [SerializeField] Sprite roundSprite;
    [Header("Entrance: title, timer, score, hero panel")]
    [SerializeField] RectTransform[] introTargets;

    const float ReferenceWidth = 887f;
    const float ReferenceHeight = 1774f;
    const float CycleSeconds = 6.6f;
    const int EmberCount = 18;
    const int TrailCount = 3;
    static readonly Vector2 BossPosition = new(0f, 150f);
    static readonly Vector2[] HeroPositions = { new(-230f, -117f), new(0f, -120f), new(220f, -119f) };
    static readonly Vector2[] HeroSizes = { new(190f, 166f), new(169f, 174f), new(175f, 188f) };
    static readonly Vector2[] MuzzleOffsets = { new(52f, 6f), new(-35f, 62f), new(-66f, 46f) };
    static readonly Vector2[] ImpactOffsets = { new(-84f, -62f), new(0f, -103f), new(82f, -64f) };
    static readonly float[] ShotTimes = { 0.95f, 2.8f, 4.65f };
    static readonly float[] FlightTimes = { 0.42f, 0.56f, 0.46f };
    static readonly Color[] ShotColors =
    {
        new(0.25f, 0.8f, 1f), new(1f, 0.72f, 0.16f), new(1f, 0.3f, 0.035f)
    };

    sealed class IntroState
    {
        public RectTransform target;
        public CanvasGroup group;
        public Vector2 position;
        public float alpha;
        public bool ownsGroup;
    }

    RectTransform motionRoot;
    Image backdrop;
    Image boss;
    Image bossShadow;
    Image lavaGlow;
    Image eruptionGlow;
    readonly Image[] heroes = new Image[3];
    readonly Image[] heroShadows = new Image[3];
    readonly Image[] projectiles = new Image[3];
    readonly Image[] projectileGlows = new Image[3];
    readonly Image[] muzzleFlashes = new Image[3];
    readonly Image[] impactFlashes = new Image[3];
    readonly Image[,] trails = new Image[3, TrailCount];
    readonly Image[] embers = new Image[EmberCount];
    IntroState[] introStates;
    CanvasGroup artworkGroup;
    bool ownsArtworkGroup;
    Sprite originalArtwork;
    float originalArtworkAlpha;
    Tween battleTween;
    Tween entranceTween;

    void OnEnable()
    {
        if (!EnsureVisuals()) return;
        KillTweens();
        CaptureEntranceState();
        artwork.sprite = cleanBackground;
        backdrop.gameObject.SetActive(true);
        motionRoot.gameObject.SetActive(true);
        RenderBattle(0f);
        RenderEntrance(0f);
        // The menu can be open while gameplay's timeScale is zero.
        battleTween = DOVirtual.Float(0f, CycleSeconds, CycleSeconds, RenderBattle)
            .SetEase(Ease.Linear).SetLoops(-1, LoopType.Restart).SetUpdate(true)
            .SetRecyclable(false)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable);
        entranceTween = DOVirtual.Float(0f, 1f, 0.65f, RenderEntrance)
            .SetEase(Ease.Linear).SetUpdate(true)
            .SetRecyclable(false)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable);
    }

    void OnDisable()
    {
        KillTweens();
        RestoreEntranceState();
        if (motionRoot != null) motionRoot.gameObject.SetActive(false);
        if (backdrop != null) backdrop.gameObject.SetActive(false);
        if (artwork != null && originalArtwork != null) artwork.sprite = originalArtwork;
    }

    void OnDestroy()
    {
        KillTweens();
        RestoreEntranceState();
        if (introStates != null)
            foreach (IntroState state in introStates)
                if (state.ownsGroup) DestroyOwned(state.group);
        if (ownsArtworkGroup) DestroyOwned(artworkGroup);
        if (motionRoot != null) DestroyOwned(motionRoot.gameObject);
        if (backdrop != null) DestroyOwned(backdrop.gameObject);
    }

    void KillTweens()
    {
        battleTween?.Kill();
        entranceTween?.Kill();
        battleTween = null;
        entranceTween = null;
    }

    bool EnsureVisuals()
    {
        if (motionRoot != null) return true;
        if (artwork == null || cleanBackground == null || bossSprite == null ||
            glowSprite == null || sparkSprite == null || roundSprite == null ||
            heroSprites == null || heroSprites.Length != 3 ||
            Array.Exists(heroSprites, sprite => sprite == null)) return false;

        originalArtwork = artwork.sprite;
        artworkGroup = artwork.GetComponent<CanvasGroup>();
        ownsArtworkGroup = artworkGroup == null;
        if (ownsArtworkGroup) artworkGroup = artwork.gameObject.AddComponent<CanvasGroup>();
        originalArtworkAlpha = artworkGroup.alpha;

        GameObject backing = new("BattleBackdrop", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        backing.layer = artwork.gameObject.layer;
        backdrop = backing.GetComponent<Image>();
        backdrop.raycastTarget = false;
        backdrop.color = new Color(0.1f, 0.055f, 0.17f, 1f);
        backdrop.rectTransform.SetParent(artwork.transform.parent, false);
        backdrop.rectTransform.anchorMin = Vector2.zero;
        backdrop.rectTransform.anchorMax = Vector2.one;
        backdrop.rectTransform.sizeDelta = Vector2.zero;
        backdrop.transform.SetSiblingIndex(artwork.transform.GetSiblingIndex());

        GameObject root = new("SeasonBattleMotion", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        root.layer = artwork.gameObject.layer;
        motionRoot = (RectTransform)root.transform;
        motionRoot.SetParent(artwork.transform, false);
        motionRoot.anchorMin = motionRoot.anchorMax = new Vector2(0.5f, 0.5f);
        motionRoot.sizeDelta = new Vector2(ReferenceWidth, ReferenceHeight);
        // A nested canvas contains the animated geometry; it needs no raycaster.
        root.GetComponent<Canvas>().overrideSorting = false;
        CanvasGroup effectsGroup = root.GetComponent<CanvasGroup>();
        effectsGroup.interactable = false;
        effectsGroup.blocksRaycasts = false;

        lavaGlow = CreateImage("LavaLight", glowSprite, new Vector2(770f, 310f));
        lavaGlow.rectTransform.anchoredPosition = new Vector2(0f, -255f);
        eruptionGlow = CreateImage("EruptionLight", glowSprite, new Vector2(600f, 390f));
        eruptionGlow.rectTransform.anchoredPosition = new Vector2(0f, 48f);
        bossShadow = CreateImage("BossShadow", glowSprite, new Vector2(190f, 46f));
        bossShadow.rectTransform.anchoredPosition = new Vector2(0f, 5f);
        for (int i = 0; i < 3; i++)
        {
            heroShadows[i] = CreateImage($"HeroShadow_{i}", glowSprite, new Vector2(122f, 28f));
            heroShadows[i].rectTransform.anchoredPosition = HeroPositions[i] + Vector2.down * (HeroSizes[i].y * 0.43f);
            heroShadows[i].color = new Color(0.08f, 0.025f, 0.1f, 0.5f);
        }
        boss = CreateImage("Boss", bossSprite, FitSprite(bossSprite, new Vector2(326f, 250f)));
        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < TrailCount; j++)
                trails[i, j] = CreateImage($"ShotTrail_{i}_{j}", glowSprite, new Vector2(27f, 16f));
            projectileGlows[i] = CreateImage($"ShotGlow_{i}", glowSprite, new Vector2(48f, 24f));
            projectiles[i] = CreateImage($"Projectile_{i}", roundSprite,
                i == 1 ? new Vector2(22f, 22f) : new Vector2(28f, 9f));
            impactFlashes[i] = CreateImage($"Impact_{i}", sparkSprite, new Vector2(68f, 68f));
        }
        for (int i = 0; i < 3; i++)
        {
            heroes[i] = CreateImage($"Hero_{i}", heroSprites[i], FitSprite(heroSprites[i], HeroSizes[i]));
            muzzleFlashes[i] = CreateImage($"Muzzle_{i}", sparkSprite, new Vector2(42f, 42f));
        }
        for (int i = 0; i < EmberCount; i++)
            embers[i] = CreateImage($"Ember_{i}", glowSprite, new Vector2(3f + i % 3, 7f + i % 5));

        int count = introTargets?.Length ?? 0;
        introStates = new IntroState[count];
        for (int i = 0; i < count; i++)
        {
            RectTransform target = introTargets[i];
            CanvasGroup group = target != null ? target.GetComponent<CanvasGroup>() : null;
            bool owns = target != null && group == null;
            if (owns) group = target.gameObject.AddComponent<CanvasGroup>();
            introStates[i] = new IntroState { target = target, group = group, ownsGroup = owns };
        }
        return true;
    }

    void CaptureEntranceState()
    {
        foreach (IntroState state in introStates)
        {
            if (state.target == null) continue;
            state.position = state.target.anchoredPosition;
            state.alpha = state.group.alpha;
        }
    }

    void RestoreEntranceState()
    {
        if (introStates != null)
            foreach (IntroState state in introStates)
            {
                if (state.target != null) state.target.anchoredPosition = state.position;
                if (state.group != null) state.group.alpha = state.alpha;
            }
        if (artworkGroup != null) artworkGroup.alpha = originalArtworkAlpha;
    }

    void RenderEntrance(float progress)
    {
        artworkGroup.alpha = originalArtworkAlpha * EaseOut(Mathf.Clamp01(progress * 2.7f));
        for (int i = 0; i < introStates.Length; i++)
        {
            IntroState state = introStates[i];
            if (state.target == null) continue;
            float amount = EaseOut(Mathf.Clamp01((progress - i * 0.11f) / 0.65f));
            float offset = i == introStates.Length - 1 ? -34f : -14f;
            state.target.anchoredPosition = state.position + Vector2.up * (offset * (1f - amount));
            state.group.alpha = state.alpha * amount;
        }
    }

    void RenderBattle(float time)
    {
        // The illustration's own fitted rect is the coordinate space for every layer.
        // This keeps characters, muzzle positions and effects aligned after resizing.
        Vector2 rect = artwork.rectTransform.rect.size;
        motionRoot.localScale = new Vector3(rect.x / ReferenceWidth, rect.y / ReferenceHeight, 1f);
        float phase = time / CycleSeconds * Mathf.PI * 2f;
        Vector2 floatingBoss = BossPosition + new Vector2(Mathf.Sin(phase) * 2f, Mathf.Sin(phase * 2f) * 10f);
        Vector2 hitOffset = Vector2.zero;
        float hitAmount = 0f;
        for (int i = 0; i < 3; i++)
        {
            float age = Mathf.Repeat(time - ShotTimes[i], CycleSeconds);
            float recoil = Pulse(age, 0.22f);
            Vector2 direction = (floatingBoss - HeroPositions[i]).normalized;
            Vector2 heroPosition = HeroPositions[i] - direction * (recoil * 7f);
            heroPosition.y += Mathf.Sin(phase * 2f + i * 1.7f) * 1.4f;
            heroes[i].rectTransform.anchoredPosition = heroPosition;
            heroes[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, recoil * (i == 0 ? -3f : 3f));
            heroes[i].rectTransform.localScale = new Vector3(1f + recoil * 0.015f, 1f - recoil * 0.025f, 1f);
            Vector2 muzzle = HeroMuzzle(i);
            Vector2 impact = floatingBoss + ImpactOffsets[i];
            RenderShot(i, age, muzzle, impact);
            float hit = Pulse(age - FlightTimes[i], 0.26f);
            hitAmount += hit;
            hitOffset += new Vector2((i - 1) * -2f, 4f) * hit;
        }
        boss.rectTransform.anchoredPosition = floatingBoss + hitOffset;
        boss.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(phase) * 1.25f);
        float breathe = Mathf.Sin(phase * 2f) * 0.012f;
        boss.rectTransform.localScale = new Vector3(1f + breathe + hitAmount * 0.018f, 1f - breathe - hitAmount * 0.022f, 1f);
        bossShadow.color = new Color(0.12f, 0.025f, 0.14f, 0.32f - Mathf.Sin(phase * 2f) * 0.035f);
        bossShadow.rectTransform.localScale = new Vector3(1f - breathe * 3f, 1f - breathe * 3f, 1f);
        float flicker = Mathf.Sin(phase * 3f) * 0.026f + Mathf.Sin(phase * 7f + 0.6f) * 0.012f;
        lavaGlow.color = new Color(1f, 0.22f, 0.025f, 0.11f + flicker);
        eruptionGlow.color = new Color(1f, 0.52f, 0.06f, 0.09f + flicker * 0.6f + hitAmount * 0.04f);
        for (int i = 0; i < EmberCount; i++)
        {
            float travel = Mathf.Repeat(time / CycleSeconds * (i % 3 == 0 ? 2f : 1f) + i * 0.173f, 1f);
            float x = -380f + Mathf.Repeat(i * 0.618034f, 1f) * 760f;
            embers[i].rectTransform.anchoredPosition = new Vector2(
                x + Mathf.Sin(travel * Mathf.PI * 2f + i) * 18f, -355f + travel * 590f);
            embers[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -18f + i % 5 * 9f);
            embers[i].color = new Color(1f, 0.48f + i % 3 * 0.13f, 0.08f,
                Mathf.Sin(travel * Mathf.PI) * (0.46f + i % 3 * 0.08f));
        }
    }

    Vector2 HeroMuzzle(int index)
    {
        RectTransform hero = heroes[index].rectTransform;
        Vector3 offset = hero.localRotation * Vector3.Scale(MuzzleOffsets[index], hero.localScale);
        return hero.anchoredPosition + (Vector2)offset;
    }

    void RenderShot(int index, float age, Vector2 source, Vector2 target)
    {
        float progress = age / FlightTimes[index];
        bool inFlight = progress >= 0f && progress < 1f;
        float visibility = inFlight ? Mathf.Clamp01(progress * 14f) : 0f;
        Vector2 control = (source + target) * 0.5f + Vector2.up * (index == 1 ? 80f : 15f);
        Vector2 point = Quadratic(source, control, target, Mathf.Clamp01(progress));
        Vector2 direction = Vector2.Lerp(control - source, target - control, Mathf.Clamp01(progress));
        Quaternion rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        projectiles[index].rectTransform.anchoredPosition = point;
        projectiles[index].rectTransform.localRotation = rotation;
        projectiles[index].color = WithAlpha(index == 1 ? new Color(0.12f, 0.065f, 0.08f) : Color.white, visibility);
        projectileGlows[index].rectTransform.anchoredPosition = point;
        projectileGlows[index].rectTransform.localRotation = rotation;
        projectileGlows[index].color = WithAlpha(ShotColors[index], visibility * 0.8f);
        for (int j = 0; j < TrailCount; j++)
        {
            float trailProgress = progress - (j + 1) * 0.075f;
            Image trail = trails[index, j];
            trail.rectTransform.anchoredPosition = Quadratic(source, control, target, Mathf.Clamp01(trailProgress));
            trail.rectTransform.localRotation = rotation;
            trail.rectTransform.localScale = Vector3.one * (1f - j * 0.18f);
            trail.color = WithAlpha(ShotColors[index], inFlight && trailProgress > 0f ? (0.5f - j * 0.12f) : 0f);
        }
        float muzzle = Pulse(age, 0.16f);
        muzzleFlashes[index].rectTransform.anchoredPosition = source;
        muzzleFlashes[index].rectTransform.localRotation = rotation;
        muzzleFlashes[index].rectTransform.localScale = Vector3.one * (0.65f + muzzle * 0.65f);
        muzzleFlashes[index].color = WithAlpha(ShotColors[index], muzzle * 0.85f);
        float hit = Pulse(age - FlightTimes[index], 0.23f);
        impactFlashes[index].rectTransform.anchoredPosition = target;
        impactFlashes[index].rectTransform.localRotation = Quaternion.Euler(0f, 0f, age * 50f);
        impactFlashes[index].rectTransform.localScale = Vector3.one * (0.55f + hit * 0.55f);
        impactFlashes[index].color = WithAlpha(Color.Lerp(ShotColors[index], Color.white, 0.65f), hit * 0.85f);
    }

    Image CreateImage(string objectName, Sprite sprite, Vector2 size)
    {
        GameObject target = new(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        target.layer = motionRoot.gameObject.layer;
        Image image = target.GetComponent<Image>();
        image.rectTransform.SetParent(motionRoot, false);
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        image.rectTransform.sizeDelta = size;
        image.sprite = sprite;
        image.raycastTarget = false;
        image.color = Color.white;
        return image;
    }

    static Vector2 FitSprite(Sprite sprite, Vector2 bounds)
    {
        Vector2 size = sprite.rect.size;
        return size * Mathf.Min(bounds.x / size.x, bounds.y / size.y);
    }

    static float Pulse(float time, float duration) => time >= 0f && time < duration
        ? Mathf.Sin(time / duration * Mathf.PI) : 0f;
    static float EaseOut(float amount) => 1f - Mathf.Pow(1f - amount, 3f);
    static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }
    static Vector2 Quadratic(Vector2 a, Vector2 b, Vector2 c, float t) =>
        (1f - t) * (1f - t) * a + 2f * (1f - t) * t * b + t * t * c;

    static void DestroyOwned(UnityEngine.Object target)
    {
        if (target == null) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
