using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-50), DisallowMultipleComponent, RequireComponent(typeof(RewardedAdButton))]
public sealed class ShopBoxAdButton : MonoBehaviour
{
    [SerializeField] ShopBoxData boxData;
    [SerializeField] ShopBoxManager boxManager;
    RewardedAdButton adButton;

    public ShopBoxData BoxData => boxData;

    void Awake()
    {
        adButton = GetComponent<RewardedAdButton>();
        Bind();
    }

    void OnEnable()
    {
        if (adButton == null) adButton = GetComponent<RewardedAdButton>();
        Bind();
        adButton.TryPresentPendingReward();
        adButton.PrepareAd();
    }

    void Bind()
    {
        adButton.SetInteractionGuard(CanUse);
        adButton.SetRewardSource(RollRewards, PresentRewards);
    }

    bool CanUse() => this != null && isActiveAndEnabled && boxData != null && boxData.CanRoll
        && boxManager != null && boxManager.CanPresentRewardedBox;

    IReadOnlyList<RewardItemStack> RollRewards()
    {
        if (boxData != null && boxData.TryRollRewards(1, false, out var rewards)) return rewards;
        return Array.Empty<RewardItemStack>();
    }

    bool PresentRewards(IReadOnlyList<RewardItemStack> rewards) => boxManager != null
        && boxManager.ShowRewardedBoxRewards(boxData, rewards);
}
