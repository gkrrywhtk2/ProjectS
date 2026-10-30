using System;
using System.Collections.Generic;

/// <summary>Shared claim rules for badges, claim buttons, and Claim All.</summary>
public static class RewardAvailability
{
    public static bool Fits(int current, int quantity, int maximum) =>
        quantity > 0 && current >= 0 && (long)current + quantity <= maximum;

    public static bool IsUnclaimedMail(RemoteMail mail, long now) =>
        mail != null && !mail.claimed && mail.expiresAt > now && mail.quantity > 0;

    public static bool IsFreeDeal(DailyDealItemDefinition item, DailyDealsStateData state)
    {
        if (item == null || !item.IsValid || item.Price != 0 || state == null) return false;
        return state.purchasedItemIds == null || Array.IndexOf(state.purchasedItemIds, item.ItemId) < 0;
    }

    public static bool CanReceive(RewardItemData item, int count, bool mail = false)
        => CanReceive(new[] { new RewardItemStack(item, count) }, mail);

    public static bool CanReceive(IReadOnlyList<RewardItemStack> rewards, bool mail = false)
    {
        if (rewards == null || rewards.Count == 0) return false;
        foreach (RewardItemStack reward in rewards) if (!reward.IsValid) return false;
        var service = RewardNotificationService.Instance;
        // Edit-mode data binding and isolated existing screens have no notification service.
        return service == null || service.CanReceive(rewards, mail);
    }

    public static bool CanClaimMail(RemoteMail mail, RewardItemData item, long now) =>
        IsUnclaimedMail(mail, now) && item != null
        && (RewardNotificationService.Instance == null || !RewardNotificationService.Instance.IsMailBlocked(mail.mailId))
        && CanReceive(item, mail.quantity, true);
}
