using System;
using System.Threading.Tasks;

public enum EnergyPurchaseResult
{
    Success,
    Busy,
    InsufficientGems,
    DailyLimitReached,
    StorageLimitReached,
    Unavailable
}

/// <summary>
/// Owns one energy grant until its save is acknowledged. Retrying a failed save
/// preserves the original gem and energy changes. The existing snapshot outbox
/// recovers an uncertain server response after application restart.
/// </summary>
public sealed class EnergyPurchaseTransaction
{
    readonly CurrencyManager currency;
    readonly Func<Task> prepare;
    readonly Func<Task> persist;
    readonly Func<DateTimeOffset> utcNow;
    int pendingRewardCount;

    public bool IsBusy { get; private set; }
    public bool HasPendingSave => pendingRewardCount > 0;
    public int GrantedCount { get; private set; }

    public EnergyPurchaseTransaction(CurrencyManager currency, Func<Task> prepare,
        Func<Task> persist, Func<DateTimeOffset> utcNow)
    {
        this.currency = currency ?? throw new ArgumentNullException(nameof(currency));
        this.prepare = prepare ?? throw new ArgumentNullException(nameof(prepare));
        this.persist = persist ?? throw new ArgumentNullException(nameof(persist));
        this.utcNow = utcNow ?? throw new ArgumentNullException(nameof(utcNow));
    }

    public Task<EnergyPurchaseResult> PurchaseAsync(int gemCost, int amount, int dailyLimit) =>
        SettleAsync(amount, () => currency.TryPurchaseEnergy(gemCost, amount, dailyLimit,
            DailyDealsCalendar.GetDayKey(utcNow())));

    public async Task<EnergyPurchaseResult> PurchaseServerAsync(int gemCost, int amount, int dailyLimit,
        Func<int, int, int, Task<EnergyPurchaseResult>> purchase)
    {
        if (purchase == null) throw new ArgumentNullException(nameof(purchase));
        if (IsBusy) return EnergyPurchaseResult.Busy;
        if (HasPendingSave) return EnergyPurchaseResult.Unavailable;
        IsBusy = true;
        GrantedCount = 0;
        try
        {
            await prepare();
            EnergyPurchaseResult result = await purchase(gemCost, amount, dailyLimit);
            if (result == EnergyPurchaseResult.Success) GrantedCount = amount;
            return result;
        }
        finally { IsBusy = false; }
    }

    public Task<EnergyPurchaseResult> ClaimAdAsync(int amount, int dailyLimit, string dayKey) =>
        SettleAsync(amount, () => currency.TryClaimAdEnergy(amount, dailyLimit, dayKey));

    async Task<EnergyPurchaseResult> SettleAsync(int amount, Func<EnergyPurchaseResult> grant)
    {
        if (IsBusy) return EnergyPurchaseResult.Busy;
        IsBusy = true;
        GrantedCount = 0;
        try
        {
            if (!HasPendingSave)
            {
                // Loading progression can project a server snapshot, so finish
                // it before applying the purchase to runtime managers.
                await prepare();
                EnergyPurchaseResult result = grant();
                if (result != EnergyPurchaseResult.Success) return result;
                pendingRewardCount = amount;
            }

            await persist();
            GrantedCount = pendingRewardCount;
            pendingRewardCount = 0;
            return EnergyPurchaseResult.Success;
        }
        catch (RemoteSnapshotProgressionConflictException)
        {
            // The coordinator already restored the authoritative snapshot.
            pendingRewardCount = 0;
            throw;
        }
        finally { IsBusy = false; }
    }
}
