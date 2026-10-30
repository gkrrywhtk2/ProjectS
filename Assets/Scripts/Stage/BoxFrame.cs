using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

public class BoxFrame : MonoBehaviour
{
   public Image boxImage;
   public Image check;
   public Image redDot;
   public Sprite closedBox;
   public Sprite openedBox;
   [SerializeField] private Button button;

   int stageNumber;
   int stageLevel;
   int boxIndex;
   StageRewardBoxProgressData boxProgress;
   RewardItemStack[] rewards = System.Array.Empty<RewardItemStack>();
   StageProgressManager stageProgressManager;
   ShopBoxManager rewardPagePresenter;
   [SerializeField] ResultRewardGrantService rewardGrantService;
   bool remoteClaimInFlight;

   private void Awake()
    {
        BindButton();
    }

    private void OnEnable()
    {
        BindButton();
    }

   public void Refresh(
        int stageNumber,
        int stageLevel,
        int boxIndex,
        StageRewardBoxProgressData boxProgress,
        RewardItemStack[] rewards,
        StageProgressManager stageProgressManager)
    {
        this.stageNumber = Mathf.Max(1, stageNumber);
        this.stageLevel = Mathf.Max(1, stageLevel);
        this.boxIndex = Mathf.Max(1, boxIndex);
        this.boxProgress = boxProgress;
        this.rewards = rewards ?? System.Array.Empty<RewardItemStack>();
        this.stageProgressManager = stageProgressManager;

        bool unlocked = IsUnlocked;
        bool claimed = IsClaimed;

        if (boxImage != null)
        {
            boxImage.sprite = claimed ? openedBox : closedBox;
        }

        SetActive(check, claimed);
        SetActive(redDot, false);
        RewardRedDot.Bind(transform, () => IsUnlocked && !IsClaimed
            && RewardAvailability.CanReceive(this.rewards), 50);
        Debug.Log($"[BoxFrame] Stage {this.stageNumber}-{this.stageLevel} Box {this.boxIndex}: {(unlocked ? "Unlocked" : "Locked")}, Claimed: {claimed}, RewardCount: {this.rewards.Length}", this);
    }

    public void Refresh(int boxIndex, StageRewardBoxProgressData boxProgress)
    {
        Refresh(1, 1, boxIndex, boxProgress, System.Array.Empty<RewardItemStack>(), null);
    }

    public void Refresh()
    {
        Refresh(1, null);
    }

    public void OnClickBox()
    {
        if (!IsUnlocked)
        {
            Debug.Log($"[BoxFrame] Locked. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return;
        }

        if (IsClaimed)
        {
            Debug.Log($"[BoxFrame] Already claimed. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return;
        }

        Debug.Log($"[BoxFrame] Claim reward. Stage {stageNumber}-{stageLevel} Box {boxIndex}. Rewards: {BuildRewardLogText()}", this);
        if (stageProgressManager == null)
        {
            Debug.LogWarning($"[BoxFrame] StageProgressManager reference is missing. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return;
        }

        if (RemoteEconomyCoordinator.IsStageProgressEnabledForCurrentBuild)
        {
            if (remoteClaimInFlight)
            {
                Debug.LogWarning($"[BoxFrame] A server reward-box claim is already in flight. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
                return;
            }

            _ = ClaimStageRewardRemotelyAsync();
            return;
        }

        if (rewardGrantService == null)
        {
            rewardGrantService = FindFirstObjectByType<ResultRewardGrantService>(FindObjectsInactive.Include);
        }

        if (rewardGrantService == null)
        {
            Debug.LogWarning($"[BoxFrame] ResultRewardGrantService reference is missing. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return;
        }

        if (!rewardGrantService.CanGrant(rewards))
        {
            Debug.LogWarning($"[BoxFrame] Reward cannot be granted. Claim was not recorded. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return;
        }

        if (stageProgressManager.TryGrantAndClaimRewardBox(stageNumber, stageLevel, boxIndex,
            () => rewardGrantService.TryGrant(rewards), out StageRewardBoxProgressData claimedProgress))
        {

            ShowRewardPage();
            Refresh(stageNumber, stageLevel, boxIndex, claimedProgress, rewards, stageProgressManager);
        }
    }

    async Task ClaimStageRewardRemotelyAsync()
    {
        remoteClaimInFlight = true;
        try
        {
            RemoteEconomyCommandResult result = await RemoteEconomyCoordinator.GetOrCreate().ClaimStageRewardAsync(
                stageNumber,
                stageLevel,
                boxIndex);
            if (!result.IsSuccess)
            {
                Debug.LogWarning(
                    $"[BoxFrame] The server rejected reward-box claim. Stage {stageNumber}-{stageLevel} Box {boxIndex}, error={result.ErrorCode ?? "unknown_error"}",
                    this);
                return;
            }

            StageLevelProgressData refreshedStage = stageProgressManager.GetProgress(stageNumber, stageLevel);
            StageRewardBoxProgressData claimedProgress = StageProgressManager.FindRewardBox(refreshedStage, boxIndex);
            if (claimedProgress == null || !claimedProgress.claimed)
            {
                Debug.LogWarning(
                    $"[BoxFrame] The server confirmed a reward-box claim, but the local cache did not refresh. Stage {stageNumber}-{stageLevel} Box {boxIndex}",
                    this);
                return;
            }

            ShowRewardPage();
            Refresh(stageNumber, stageLevel, boxIndex, claimedProgress, rewards, stageProgressManager);
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning(
                $"[BoxFrame] The server reward-box claim failed. Stage {stageNumber}-{stageLevel} Box {boxIndex}, error={exception.Message}",
                this);
        }
        finally
        {
            remoteClaimInFlight = false;
        }
    }

    StageRewardBoxProgressData CurrentProgress
    {
        get
        {
            var latest = stageProgressManager != null ? stageProgressManager.PeekProgress(stageNumber, stageLevel) : null;
            if (latest?.rewardBoxes != null)
                foreach (var box in latest.rewardBoxes) if (box != null && box.boxIndex == boxIndex) return box;
            return boxProgress;
        }
    }
    bool IsUnlocked => CurrentProgress != null && CurrentProgress.unlocked;
    bool IsClaimed => CurrentProgress != null && CurrentProgress.claimed;

    static void SetActive(Image image, bool isActive)
    {
        if (image != null)
        {
            image.gameObject.SetActive(isActive);
        }
    }

    void BindButton()
    {
        if (button == null)
        {
            button = GetComponent<Button>();
        }

        if (button == null)
        {
            return;
        }

        button.onClick.RemoveListener(OnClickBox);
        button.onClick.AddListener(OnClickBox);
    }

    string BuildRewardLogText()
    {
        if (rewards == null || rewards.Length == 0)
        {
            return "None";
        }

        List<string> rewardTexts = new();
        for (int index = 0; index < rewards.Length; index++)
        {
            RewardItemStack reward = rewards[index];
            if (!reward.IsValid)
            {
                continue;
            }

            string itemName = reward.Item != null ? reward.Item.ItemName : "Missing Item";
            string itemId = reward.Item != null ? reward.Item.ItemId : string.Empty;
            rewardTexts.Add($"{itemName}({itemId}) x{reward.Count}");
        }

        return rewardTexts.Count > 0 ? string.Join(", ", rewardTexts) : "None";
    }

    void ShowRewardPage()
    {
        if (rewardPagePresenter == null)
        {
            rewardPagePresenter = FindFirstObjectByType<ShopBoxManager>(FindObjectsInactive.Include);
        }

        if (rewardPagePresenter == null)
        {
            Debug.LogWarning($"[BoxFrame] Reward page presenter is missing. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return;
        }

        rewardPagePresenter.ShowStageRewardBoxRewards(rewards);
    }
}
