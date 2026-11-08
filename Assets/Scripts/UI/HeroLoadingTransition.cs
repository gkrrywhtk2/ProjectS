using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>Fades a reusable authored loading view while retaining its input and lifetime ownership.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-21000)]
public sealed class HeroLoadingTransition : MonoBehaviour
{
    [SerializeField] HeroLoadingView view;
    [SerializeField] StageEntrySilhouetteView stageEntrySilhouette;
    [SerializeField, Min(2f)] float minimumDisplaySeconds = 2f;
    [SerializeField, Min(0f)] float fadeInSeconds = .2f;
    [SerializeField, Min(0f)] float fadeOutSeconds = .25f;
    Session current;
    CanvasGroup opacity;
    bool originalIgnoreParentGroups;
    readonly CancellationTokenSource lifetime = new();
    static int visibleCount;

    public static bool IsAnyVisible => visibleCount > 0;
    public HeroLoadingView View => view;
    public bool IsVisible => current != null && view != null && view.IsVisible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => visibleCount = 0;

    public Session Begin(CancellationToken token = default, HeroData hero = null) => Begin(token, hero, false);

    /// <summary>Keep the original silhouette cover/reveal around the new hero loading screen.</summary>
    public Session BeginStageEntry(CancellationToken token = default, HeroData hero = null) => Begin(token, hero, true);

    Session Begin(CancellationToken token, HeroData hero, bool useSilhouette)
    {
        token.ThrowIfCancellationRequested();
        // A sibling title may call this during Awake before our OnEnable has run.
        if (view == null || !enabled || !gameObject.activeInHierarchy)
            throw new InvalidOperationException("Place and bind an active HeroLoadingTransition before starting a transition.");
        if (useSilhouette && stageEntrySilhouette == null)
            throw new InvalidOperationException("Bind the authored stage-entry silhouette before entering a stage.");
        if (opacity == null)
        {
            opacity = view.GetComponent<CanvasGroup>();
            originalIgnoreParentGroups = opacity.ignoreParentGroups;
        }
        float initialAlpha = !useSilhouette && IsVisible ? opacity.alpha : 0f;
        current?.Dispose();
        current = new Session(this, view.ShowFor(hero), Mathf.Max(2f, minimumDisplaySeconds), token, useSilhouette);
        // The title can be concealed underneath this cover without concealing the cover itself.
        opacity.ignoreParentGroups = true;
        opacity.alpha = initialAlpha;
        ++visibleCount;
        current.StartCover(initialAlpha);
        return current;
    }

    void Update()
    {
        if (current != null && (current.Token.IsCancellationRequested || !current.OwnsView)) current.Dispose();
    }

    void OnDisable() => current?.Dispose();
    void OnDestroy()
    {
        current?.Dispose();
        lifetime.Cancel();
        lifetime.Dispose();
    }
    public void Cancel() => current?.Dispose();

    void End(Session session, uint ticket)
    {
        if (current != session) return;
        current = null;
        visibleCount = Mathf.Max(0, visibleCount - 1);
        if (view != null) view.HideIfCurrent(ticket);
        if (stageEntrySilhouette != null) stageEntrySilhouette.Hide();
        if (opacity != null)
        {
            opacity.alpha = 1f;
            opacity.ignoreParentGroups = originalIgnoreParentGroups;
        }
    }

    public sealed class Session : IDisposable
    {
        readonly HeroLoadingTransition owner;
        readonly CancellationTokenSource lifetime;
        readonly uint ticket;
        readonly double minimumSeconds;
        double shownAt;
        readonly bool useSilhouette;
        readonly int shownFrame;
        Task covering;
        Task completion;
        int coveredFrame;
        bool disposed;
        public CancellationToken Token { get; }
        internal bool OwnsView => owner != null && owner.view != null && owner.view.IsCurrent(ticket);

        internal Session(HeroLoadingTransition owner, uint ticket, float minimumSeconds, CancellationToken token, bool useSilhouette)
        {
            this.owner = owner;
            this.ticket = ticket;
            this.minimumSeconds = minimumSeconds;
            this.useSilhouette = useSilhouette;
            shownAt = Time.realtimeSinceStartupAsDouble;
            shownFrame = Time.frameCount;
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, owner.lifetime.Token);
            Token = lifetime.Token;
        }

        internal void StartCover(float initialAlpha) => covering = CoverAsync(initialAlpha);

        async Task CoverAsync(float initialAlpha)
        {
            if (useSilhouette)
            {
                owner.stageEntrySilhouette.Prepare();
                await AnimateSilhouetteAsync(true, Token);
                owner.stageEntrySilhouette.Hold();
                // The preceding silhouette animation does not consume the hero screen's two seconds.
                shownAt = Time.realtimeSinceStartupAsDouble;
            }
            await FadeAsync(initialAlpha, 1f, owner.fadeInSeconds * (1f - initialAlpha), Token);
            coveredFrame = Time.frameCount;
        }

        public void ThrowIfCancelled()
        {
            Token.ThrowIfCancellationRequested();
            if (disposed || owner == null || owner.current != this || !OwnsView) throw new OperationCanceledException();
        }

        /// <summary>Wait until an opaque frame was drawn before changing the underlying screen.</summary>
        public async Task WaitForCoverAsync()
        {
            await covering;
            do { ThrowIfCancelled(); await Task.Yield(); }
            while (Time.frameCount <= coveredFrame);
            ThrowIfCancelled();
        }

        public Task WaitForFrameAsync() => WaitForCoverAsync();

        public Task CompleteAsync(CancellationToken token = default) => completion ??= FinishAsync(token);

        async Task FinishAsync(CancellationToken token)
        {
            try
            {
                await WaitForCoverAsync();
                while (Time.realtimeSinceStartupAsDouble - shownAt < minimumSeconds || Time.frameCount <= shownFrame)
                {
                    token.ThrowIfCancellationRequested();
                    ThrowIfCancelled();
                    await Task.Yield();
                }
                token.ThrowIfCancellationRequested();
                ThrowIfCancelled();
                await FadeAsync(1f, 0f, owner.fadeOutSeconds, token);
                if (useSilhouette)
                {
                    owner.stageEntrySilhouette.BeginReveal();
                    await AnimateSilhouetteAsync(false, token);
                }
            }
            finally { Dispose(); }
        }

        async Task FadeAsync(float from, float to, float seconds, CancellationToken token)
        {
            double began = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - began < Mathf.Max(0f, seconds))
            {
                token.ThrowIfCancellationRequested();
                ThrowIfCancelled();
                float t = (float)((Time.realtimeSinceStartupAsDouble - began) / seconds);
                owner.opacity.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                await Task.Yield();
            }
            token.ThrowIfCancellationRequested();
            ThrowIfCancelled();
            owner.opacity.alpha = to;
        }

        async Task AnimateSilhouetteAsync(bool coveringScreen, CancellationToken token)
        {
            var shadow = owner.stageEntrySilhouette;
            float seconds = coveringScreen ? shadow.CoverSeconds : shadow.RevealSeconds;
            double began = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - began < seconds)
            {
                token.ThrowIfCancellationRequested();
                ThrowIfCancelled();
                float progress = (float)((Time.realtimeSinceStartupAsDouble - began) / seconds);
                if (coveringScreen) shadow.RenderCover(progress);
                else shadow.RenderReveal(progress);
                await Task.Yield();
            }
            token.ThrowIfCancellationRequested();
            ThrowIfCancelled();
            if (coveringScreen) shadow.RenderCover(1f);
            else shadow.RenderReveal(1f);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            lifetime.Cancel();
            if (owner != null) owner.End(this, ticket);
            lifetime.Dispose();
        }
    }
}
