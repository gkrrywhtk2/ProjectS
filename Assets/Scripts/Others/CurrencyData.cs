using System;

[Serializable]
public class CurrencyData
{
    public int schemaVersion = 1;
    public int gold;
    public int gem;
    public int normalKey;
    public int epicKey;
    public int dungeonKey;
    public int nowEnerge;
    public string energyPurchaseDayKey = string.Empty;
    public int energyPurchasesToday;
    public string energyAdDayKey = string.Empty;
    public int energyAdsClaimedToday;
    public RewardedAdClaimState[] rewardedAdClaims = Array.Empty<RewardedAdClaimState>();
    public float energeRecoveryTimeRemained;
    public long lastUpdatedUnixTime;
}

[Serializable]
public sealed class RewardedAdClaimState
{
    public string placementId;
    public string dayKey;
    public int claimedToday;
    public long lastClaimedAt;

    public RewardedAdClaimState Copy() => new()
    {
        placementId = placementId, dayKey = dayKey, claimedToday = claimedToday, lastClaimedAt = lastClaimedAt
    };
}
