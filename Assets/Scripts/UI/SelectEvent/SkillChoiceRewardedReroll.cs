using System;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>Shares the ad SDK and entitlement bridge; the choice owns its stage/run quota.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(ChoiceSkillManager))]
public sealed class SkillChoiceRewardedReroll : MonoBehaviour
{
    public const string PlacementId = "skill_choice_reroll";
    [SerializeField] ChoiceSkillManager choice;
    RewardedAdPlacement placement;
    ProjectSBackendSettings backendSettings;
    GameStateManager subscribedGameState;
    RemoteGuestBootstrapResult account;
    BackendSessionState accountState;
    int contextVersion = -1;
    int combatGeneration;

    public bool IsBusy { get; private set; }
    bool CanSkipAd => RewardedAdEntitlements.CanSkipAd(PlacementId);
    bool HasContext => this != null && isActiveAndEnabled && choice != null && choice.CanReroll
        && contextVersion == choice.RerollContextVersion && combatGeneration == CombatSessionContext.Generation
        && accountState == BackendSession.State && ReferenceEquals(account, BackendSession.HandshakeResult)
        && HasAccess;
    public bool CanInteract => Application.isPlaying && HasContext && !IsBusy
        && (CanSkipAd || (RewardedAdEntitlements.CanRequestRewardedAds
            && !string.IsNullOrWhiteSpace(Placement.AdUnitId)))
        && RewardedAdPipeline.GetAvailability(Placement) != RewardedAdAvailability.Showing
        && (CanSkipAd || RewardedAdPipeline.GetAvailability(Placement) != RewardedAdAvailability.Loading);

    bool HasAccess
    {
        get
        {
            if (PlayerAccountReset.IsBlocking || GuestLoginSession.BlocksRequests) return false;
#if UNITY_EDITOR
            if (BackendSession.State is BackendSessionState.Bypassed or BackendSessionState.NotStarted) return true;
#endif
            return backendSettings != null && (backendSettings.Environment == "dev" || backendSettings.Environment == "live")
                && backendSettings.IsEnabledForCurrentBuild && BackendSession.State == BackendSessionState.Ready;
        }
    }

    RewardedAdPlacement Placement
    {
        get
        {
            string unit = RewardedAdSettings.Load()?.ActiveAdUnitId;
            if (placement == null || placement.AdUnitId != unit) placement = new RewardedAdPlacement(PlacementId, unit);
            return placement;
        }
    }

    void Awake() { if (choice == null) choice = GetComponent<ChoiceSkillManager>(); }

    void OnEnable()
    {
        backendSettings = ProjectSBackendSettings.LoadFromResources();
        if (choice == null) choice = GetComponent<ChoiceSkillManager>();
        subscribedGameState = choice.GameState;
        if (subscribedGameState != null) subscribedGameState.StateChanged += OnGameStateChanged;
        RewardedAdPipeline.Changed += Refresh;
        RewardedAdEntitlements.Changed += OnAccessChanged;
        BackendSession.StateChanged += OnAccountChanged;
        Refresh();
    }

    void OnDisable()
    {
        if (subscribedGameState != null) subscribedGameState.StateChanged -= OnGameStateChanged;
        subscribedGameState = null;
        RewardedAdPipeline.Changed -= Refresh;
        RewardedAdEntitlements.Changed -= OnAccessChanged;
        BackendSession.StateChanged -= OnAccountChanged;
    }

    internal void BindChoiceContext(ChoiceSkillManager owner)
    {
        choice = owner;
        contextVersion = owner.RerollContextVersion;
        combatGeneration = CombatSessionContext.Generation;
        account = BackendSession.HandshakeResult;
        accountState = BackendSession.State;
    }

    public void PrepareAd()
    {
        if (!Application.isPlaying || !HasContext || IsBusy || CanSkipAd
            || !RewardedAdEntitlements.CanRequestRewardedAds || string.IsNullOrWhiteSpace(Placement.AdUnitId)) return;
        int version = contextVersion;
        StageSpawnProfile profile = choice.RerollProfile;
        RewardedAdPipeline.Prepare(Placement, () => !IsBusy && !CanSkipAd && IsCurrent(version, profile));
    }

    public async void WatchAd()
    {
        try { await WatchAdAsync(); }
        catch (Exception exception) { Debug.LogWarning($"[RewardedAd] Skill reroll could not finish: {exception.Message}", this); }
    }

    public async Task WatchAdAsync()
    {
        if (!CanInteract) return;
        if (!CanSkipAd && RewardedAdPipeline.GetAvailability(Placement) != RewardedAdAvailability.Ready)
        { PrepareAd(); return; }
        int version = contextVersion;
        StageSpawnProfile profile = choice.RerollProfile;
        IsBusy = true;
        Refresh();
        using var adPause = choice.GameState.AcquirePause();
        try
        {
            bool skipAd = CanSkipAd;
            bool earned = false;
            await RewardedAdPipeline.TryShowAsync(Placement, () =>
            {
                earned = true;
                return Task.CompletedTask;
            });
            if (earned && IsCurrent(version, profile) && (!skipAd || CanSkipAd))
                choice.TryRerollAfterAd(version, profile);
        }
        finally
        {
            IsBusy = false;
            if (this != null && isActiveAndEnabled) { Refresh(); PrepareAd(); }
        }
    }

    bool IsCurrent(int version, StageSpawnProfile profile) => HasContext && contextVersion == version && choice.RerollProfile == profile;
    void Refresh() { if (choice != null) choice.RefreshRerollAvailability(); }
    void OnAccessChanged() { Refresh(); PrepareAd(); }
    void OnAccountChanged(BackendSessionState _) => Refresh();
    void OnGameStateChanged(GameState _) => Refresh();
    void OnApplicationFocus(bool focused) { if (focused && isActiveAndEnabled) { Refresh(); PrepareAd(); } }
}
