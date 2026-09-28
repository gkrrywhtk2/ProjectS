using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(ResultRewardGrantService))]
public class ResultManager : MonoBehaviour
{
    public Animator resultIconAnim;

    [Header("Reward")]
    [SerializeField] private ResultContentType contentType = ResultContentType.Survival;
    [SerializeField] private ResultRewardProfile rewardProfile;
    [SerializeField] private ResultRewardGrantService rewardGrantService;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameTimeManager gameTimeManager;
    [SerializeField] private Transform itemFrameRoot;
    [SerializeField] private ItemFrameData itemFramePrefab;
    [SerializeField] private ItemReward_Popup itemRewardPopup;
    [SerializeField] private bool grantRewardsOnShow;
    public GameObject rewardTextOjbect;

    [Header("Animation")]
    [SerializeField] private string resultIconPlayTrigger = "Play";
    [SerializeField] private string itemFrameShowTrigger = "Play";
    [SerializeField, Min(0f)] private float itemFrameRevealIntervalSeconds = 0.5f;
    [SerializeField] private bool useUnscaledAnimatorTime = true;

    readonly List<ItemFrameData> rewardFrames = new();
    readonly List<RewardItemStack> pendingRewards = new();
    Coroutine rewardRevealRoutine;
    bool pendingRewardsGranted;

    public IReadOnlyList<RewardItemStack> PendingRewards => pendingRewards;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        SubscribeGameState();

        if (gameStateManager != null && gameStateManager.IsGameOver)
        {
            ShowSurvivalDefeatResult();
        }
    }

    private void OnDisable()
    {
        StopRewardRevealRoutine();
        UnsubscribeGameState();
    }

    public void ShowResult()
    {
        ShowResult(ResultFinishReason.Defeat);
    }

    public void ShowResult(bool isClear)
    {
        ShowResult(isClear ? ResultFinishReason.Clear : ResultFinishReason.Defeat);
    }

    public void ShowResult(bool isClear, StageSpawnProfile stageProfile, float currentHealth, float maxHealth)
    {
        ShowResult(isClear ? ResultFinishReason.Clear : ResultFinishReason.Defeat, stageProfile, currentHealth, maxHealth);
    }

    public void ShowSurvivalDefeatResult()
    {
        ShowResult(ResultFinishReason.Defeat);
    }

    public void ShowSurvivalGiveUpResult()
    {
        StageSpawnProfile stageProfile = FindCurrentStageProfile();
        if (stageProfile != null)
        {
            ShowSurvivalGiveUpResult(stageProfile);
            return;
        }

        ShowResult(ResultFinishReason.GiveUp);
    }

    public void ShowSurvivalGiveUpResult(StageSpawnProfile stageProfile)
    {
        ShowResult(ResultFinishReason.GiveUp, stageProfile, 0f, 0f);
    }

    public void ShowClearResult(StageSpawnProfile stageProfile, float currentHealth, float maxHealth)
    {
        ShowResult(ResultFinishReason.Clear, stageProfile, currentHealth, maxHealth);
    }

    /// <summary>
    /// Shows the current content-versioned clear reward preview after the
    /// backend has already committed the matching reward transaction. The
    /// local reward grant path must stay disabled here: the refreshed wallet
    /// and skill caches are the only source of truth for this result.
    /// </summary>
    public void ShowServerConfirmedClearResult(
        StageSpawnProfile stageProfile,
        float currentHealth,
        float maxHealth)
    {
        CacheReferences();

        pendingRewards.Clear();
        pendingRewardsGranted = true;
        AddRewardStacks(GetStageRewards(
            ResultFinishReason.Clear,
            stageProfile,
            currentHealth,
            maxHealth));

        PrepareRewardFrames();
        PlayResultIconAnimation();
    }

    /// <summary>
    /// A remote stage run was abandoned. The current server contract grants no
    /// give-up reward, so showing local content rewards here would create a
    /// second, client-authoritative economic path.
    /// </summary>
    public void ShowRemoteGiveUpResultWithoutLocalRewards(StageSpawnProfile stageProfile)
    {
        CacheReferences();

        pendingRewards.Clear();
        pendingRewardsGranted = true;
        PrepareRewardFrames();
        PlayResultIconAnimation();
    }

    public void ShowResult(ResultFinishReason finishReason)
    {
        CacheReferences();

        pendingRewards.Clear();
        pendingRewardsGranted = false;

        ResultRewardContext context = BuildRewardContext(finishReason);
        if (rewardProfile != null)
        {
            pendingRewards.AddRange(rewardProfile.Calculate(context));
        }

        PrepareRewardFrames();
        PlayResultIconAnimation();

        if (grantRewardsOnShow)
        {
            GrantPendingRewards();
        }
    }

    public void ShowResult(ResultFinishReason finishReason, StageSpawnProfile stageProfile, float currentHealth, float maxHealth)
    {
        CacheReferences();

        pendingRewards.Clear();
        pendingRewardsGranted = false;

        AddRewardStacks(GetStageRewards(finishReason, stageProfile, currentHealth, maxHealth));

        PrepareRewardFrames();
        PlayResultIconAnimation();

        if (grantRewardsOnShow)
        {
            GrantPendingRewards();
        }
    }

    public void ShowRewardFramesFromAnimationEvent()
    {
        ShowRewardFrames();
    }

    public void ShowRewardFrames()
    {
        StopRewardRevealRoutine();
        rewardRevealRoutine = StartCoroutine(ShowRewardFramesRoutine());
    }

    public void GrantPendingRewards()
    {
        if (pendingRewardsGranted || pendingRewards.Count == 0)
        {
            return;
        }

        CacheReferences();

        if (rewardGrantService == null)
        {
            Debug.LogWarning("[ResultManager] ResultRewardGrantService reference is missing.", this);
            return;
        }

        if (rewardGrantService.TryGrant(pendingRewards))
        {
            pendingRewardsGranted = true;
        }
        else
        {
            Debug.LogWarning("[ResultManager] Pending rewards could not be granted.", this);
        }
    }

    private ResultRewardContext BuildRewardContext(ResultFinishReason finishReason)
    {
        int survivedSeconds = gameTimeManager != null ? gameTimeManager.ElapsedTotalSeconds : 0;
        return new ResultRewardContext(contentType, 0, survivedSeconds, finishReason);
    }

    private IReadOnlyList<RewardItemStack> GetStageRewards(
        ResultFinishReason finishReason,
        StageSpawnProfile stageProfile,
        float currentHealth,
        float maxHealth)
    {
        StageResultReward resultReward = stageProfile != null ? stageProfile.ResultReward : null;
        if (resultReward == null)
        {
            return System.Array.Empty<RewardItemStack>();
        }

        bool isPerfectClear = finishReason == ResultFinishReason.Clear && currentHealth == maxHealth;
        return resultReward.GetRewards(finishReason, isPerfectClear);
    }

    private void AddRewardStacks(IReadOnlyList<RewardItemStack> rewards)
    {
        if (rewards == null)
        {
            return;
        }

        for (int i = 0; i < rewards.Count; i++)
        {
            AddOrMergeReward(rewards[i]);
        }
    }

    private void AddOrMergeReward(RewardItemStack stack)
    {
        if (!stack.IsValid)
        {
            return;
        }

        for (int i = 0; i < pendingRewards.Count; i++)
        {
            RewardItemStack existing = pendingRewards[i];
            if (existing.Item != stack.Item)
            {
                continue;
            }

            pendingRewards[i] = new RewardItemStack(existing.Item, existing.Count + stack.Count);
            return;
        }

        pendingRewards.Add(stack);
    }

    private StageSpawnProfile FindCurrentStageProfile()
    {
        MonsterManager monsterManager = FindFirstObjectByType<MonsterManager>(FindObjectsInactive.Include);
        return monsterManager != null ? monsterManager.CurrentSpawnProfile : null;
    }

    private void HandleGameStateChanged(GameState state)
    {
        if (contentType != ResultContentType.Survival || state != GameState.GameOver)
        {
            return;
        }

        ShowSurvivalDefeatResult();
    }

    private void PrepareRewardFrames()
    {
        StopRewardRevealRoutine();
        ClearRewardFrameChildren();
        rewardFrames.Clear();

        if (pendingRewards.Count <= 0 || itemFramePrefab == null)
        {
            return;
        }

        Transform parent = GetItemFrameRoot();
        if (parent == null)
        {
            return;
        }

        for (int i = 0; i < pendingRewards.Count; i++)
        {
            ItemFrameData frame = Instantiate(itemFramePrefab, parent);
            frame.gameObject.SetActive(false);
            frame.SetItemRewardPopup(itemRewardPopup);
            frame.Bind(pendingRewards[i]);
            rewardFrames.Add(frame);
        }
          rewardTextOjbect.gameObject.SetActive(false);
    }
    public void ShowRewardText()
    {
         rewardTextOjbect.gameObject.SetActive(true);
    }
    [SerializeField, Min(0f)] private float firstItemFrameRevealDelaySeconds = 0.5f;

    private IEnumerator ShowRewardFramesRoutine()
    {
       
        if (firstItemFrameRevealDelaySeconds > 0f)
        {
            yield return new WaitForSecondsRealtime(firstItemFrameRevealDelaySeconds);
        }
        for (int i = 0; i < rewardFrames.Count; i++)
        {
            ItemFrameData frame = rewardFrames[i];
            if (frame == null)
            {
                continue;
            }

            frame.gameObject.SetActive(true);
            frame.PlayShowAnimation(itemFrameShowTrigger, useUnscaledAnimatorTime);

            if (itemFrameRevealIntervalSeconds > 0f && i < rewardFrames.Count - 1)
            {
                yield return new WaitForSecondsRealtime(itemFrameRevealIntervalSeconds);
            }
        }

        rewardRevealRoutine = null;
    }

    private void ClearRewardFrameChildren()
    {
        Transform parent = GetItemFrameRoot();
        if (parent == null)
        {
            return;
        }

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Destroy(parent.GetChild(i).gameObject);
        }
    }

    private void PlayResultIconAnimation()
    {
        if (resultIconAnim == null)
        {
            ShowRewardFrames();
            return;
        }

        if (useUnscaledAnimatorTime)
        {
            resultIconAnim.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        if (!string.IsNullOrWhiteSpace(resultIconPlayTrigger))
        {
            resultIconAnim.ResetTrigger(resultIconPlayTrigger);
            resultIconAnim.SetTrigger(resultIconPlayTrigger);
        }
        else
        {
            resultIconAnim.Play(0, 0, 0f);
        }
    }

    private Transform GetItemFrameRoot()
    {
        if (itemFrameRoot != null)
        {
            return itemFrameRoot;
        }

        Debug.LogWarning("[ResultManager] Item frame root reference is missing.", this);
        return null;
    }

    private void CacheReferences()
    {
        if (rewardGrantService == null)
        {
            rewardGrantService = GetComponent<ResultRewardGrantService>();
        }

        if (rewardGrantService == null)
        {
            rewardGrantService = FindFirstObjectByType<ResultRewardGrantService>();
        }

        if (gameTimeManager == null)
        {
            gameTimeManager = FindFirstObjectByType<GameTimeManager>();
        }

        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }
    }

    private void StopRewardRevealRoutine()
    {
        if (rewardRevealRoutine == null)
        {
            return;
        }

        StopCoroutine(rewardRevealRoutine);
        rewardRevealRoutine = null;
    }

    private void SubscribeGameState()
    {
        if (gameStateManager == null)
        {
            return;
        }

        gameStateManager.StateChanged -= HandleGameStateChanged;
        gameStateManager.StateChanged += HandleGameStateChanged;
    }

    private void UnsubscribeGameState()
    {
        if (gameStateManager == null)
        {
            return;
        }

        gameStateManager.StateChanged -= HandleGameStateChanged;
    }
}
