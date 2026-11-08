using System;
using Spine.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Reusable presentation only. Place under a Canvas, bind a hero source, then Show/Hide.
/// It never starts a load, changes timeScale, saves player data, or owns scene transitions.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasGroup))]
public sealed class HeroLoadingView : MonoBehaviour
{
    public const string LoadingKey = "system.loading";

    [Serializable]
    public sealed class HeroVisual
    {
        public HeroData hero;
        public SkeletonDataAsset skeleton;
        [SpineAnimation(dataField: "skeleton")] public string animation = "Run";
        [SpineSkin(dataField: "skeleton")] public string skin;
        [Min(.001f)] public float scale = .4f;
        public Vector2 offset;
    }

    [Header("Selection")]
    [SerializeField] HeroManager heroSource;
    [Tooltip("One lookup when shown or a scene loads. BindHeroSource avoids even that lookup.")]
    [SerializeField] bool autoFindHeroSource = true;
    [SerializeField] HeroData defaultHero;
    [SerializeField] HeroVisual[] heroes = Array.Empty<HeroVisual>();

    [Header("Authored UI")]
    [SerializeField] SkeletonGraphic heroGraphic;
    [SerializeField] Image fallbackPortrait;
    [SerializeField] SystemUiLocalizedLabel loadingLabel;
    [SerializeField, Min(.01f)] float animationSpeed = 1f;

    HeroData explicitHero;
    HeroData displayedHero;
    uint revision;
    CanvasGroup opacity;

    public bool IsVisible => isActiveAndEnabled && gameObject.activeInHierarchy;
    public HeroData DisplayedHero => displayedHero;
    public SkeletonGraphic HeroGraphic => heroGraphic;

    public HeroData RememberedHero()
    {
        string id = LoadingHeroMemory.LastHeroId;
        HeroData firstHero = null;
        foreach (HeroVisual visual in heroes)
        {
            if (visual?.hero == null) continue;
            if (visual.hero.HeroId == id) return visual.hero;
            if (visual.hero.HeroId == NewPlayerBaselineV2.DefaultSelectedHeroId) firstHero = visual.hero;
        }
        return firstHero != null ? firstHero : defaultHero;
    }

    void OnEnable()
    {
        ++revision;
        SceneManager.sceneLoaded += SceneLoaded;
        ResolveHeroSource();
        RefreshSelectedHero();
        loadingLabel.Refresh();
    }

    void OnDisable()
    {
        ++revision; // Invalidate completions from a cancelled/recycled presentation.
        SceneManager.sceneLoaded -= SceneLoaded;
    }

    void Update()
    {
        // Read current selection, never cached account/permission values. No scene search in this path.
        HeroData selected = ResolveHero();
        if (selected != displayedHero) Display(selected);
    }

    void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (heroSource == null) ResolveHeroSource();
        RefreshSelectedHero();
    }

    void ResolveHeroSource()
    {
        if (heroSource == null && autoFindHeroSource)
            heroSource = FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
    }

    public void BindHeroSource(HeroManager source)
    {
        heroSource = source;
        explicitHero = null;
        if (IsVisible) RefreshSelectedHero();
    }

    HeroData ResolveHero()
    {
        if (explicitHero != null) return explicitHero;
        // Unity's destroyed-object null check also drops an old account's owner.
        HeroData selected = heroSource != null ? heroSource.GetSelectedHeroData() : null;
        return selected != null ? selected : defaultHero;
    }

    /// <summary>UnityEvent-friendly entry point using the currently selected hero.</summary>
    public void Show() => ShowFor();
    public void ShowHero(HeroData hero) => ShowFor(hero);

    /// <summary>Return a ticket so an earlier asynchronous completion cannot close a newer show.</summary>
    public uint ShowFor(HeroData hero = null)
    {
        ++revision;
        explicitHero = hero;
        bool wasVisible = IsVisible;
        if (opacity == null) opacity = GetComponent<CanvasGroup>();
        opacity.alpha = 1f; // Direct/manual reuse never inherits a cancelled transition's partial opacity.
        gameObject.SetActive(true);
        if (wasVisible)
        {
            ResolveHeroSource();
            RefreshSelectedHero();
            loadingLabel.Refresh();
        }
        return revision;
    }

    public void Hide()
    {
        ++revision;
        gameObject.SetActive(false);
        explicitHero = null;
    }

    public bool HideIfCurrent(uint ticket)
    {
        if (!IsCurrent(ticket)) return false;
        Hide();
        return true;
    }

    public bool IsCurrent(uint ticket) => ticket == revision && IsVisible;

    public void RefreshSelectedHero() => Display(ResolveHero());

    void Display(HeroData hero)
    {
        displayedHero = hero;
        HeroVisual visual = null;
        foreach (HeroVisual candidate in heroes)
        {
            if (candidate != null && candidate.hero == hero && hero != null)
            { visual = candidate; break; }
        }

        if (visual == null || visual.skeleton == null)
        {
            // A newly added hero without a catalog entry keeps its own portrait, not another hero's identity.
            heroGraphic.gameObject.SetActive(false);
            fallbackPortrait.sprite = hero != null ? hero.CardImage : null;
            fallbackPortrait.gameObject.SetActive(fallbackPortrait.sprite != null);
            return;
        }

        fallbackPortrait.gameObject.SetActive(false);
        bool needsRebuild = heroGraphic.skeletonDataAsset != visual.skeleton
            || heroGraphic.initialSkinName != visual.skin || !heroGraphic.IsValid;
        heroGraphic.skeletonDataAsset = visual.skeleton;
        heroGraphic.initialSkinName = visual.skin;
        heroGraphic.startingAnimation = visual.animation;
        heroGraphic.startingLoop = true;
        heroGraphic.UnscaledTime = true;
        heroGraphic.timeScale = animationSpeed;
        heroGraphic.rectTransform.localScale = Vector3.one * visual.scale;
        heroGraphic.rectTransform.anchoredPosition = visual.offset;
        if (needsRebuild) heroGraphic.Initialize(true);
        heroGraphic.gameObject.SetActive(true);
        // Reopening the same hero retains its skeleton/mesh buffers and continues the run cycle.
        var track = heroGraphic.AnimationState.GetCurrent(0);
        if (track == null || track.Animation.Name != visual.animation)
            heroGraphic.AnimationState.SetAnimation(0, visual.animation, true);
        heroGraphic.Update(0f);
    }
}
