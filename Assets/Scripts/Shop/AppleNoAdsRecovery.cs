using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing;

public enum AppleNoAdsIssue { None, OtherAccount, VerificationFailed, Deferred, NothingToRestore }
public enum AppleNoAdsRequest { Inventory, Restore, Checkout }

/// <summary>One game session's non-consumable. No authority to settle or suspend gem orders.</summary>
public sealed class AppleNoAdsRecovery
{
    readonly Guid player;
    readonly Func<Task<RemoteAppleNoAdsResponse>> lookup;
    readonly Func<string, Task<RemoteAppleNoAdsResponse>> claim;
    readonly Action<PendingOrder> confirm;
    readonly Func<bool> current;
    readonly Action changed;
    readonly bool independentPurchases;
    int revision;
    string confirmingId;

    public bool Resolved { get; private set; }
    public bool Owned { get; private set; }
    public bool Checking { get; private set; }
    public bool Restoring { get; private set; }
    public AppleNoAdsIssue Issue { get; private set; }
    public bool NeedsRecovery => !Owned && (!Resolved || Issue == AppleNoAdsIssue.OtherAccount
        || Issue == AppleNoAdsIssue.VerificationFailed || Issue == AppleNoAdsIssue.Deferred);

    public AppleNoAdsRecovery(Guid player, Func<Task<RemoteAppleNoAdsResponse>> lookup,
        Func<string, Task<RemoteAppleNoAdsResponse>> claim, Action<PendingOrder> confirm,
        Func<bool> current, Action changed, bool independentPurchases = false)
    {
        this.player = player;
        this.lookup = lookup;
        this.claim = claim;
        this.confirm = confirm;
        this.current = current;
        this.changed = changed;
        this.independentPurchases = independentPurchases;
    }

    public void Report(AppleNoAdsIssue issue)
    {
        Issue = issue;
        changed();
    }

    // A failed refresh or an empty inventory is not a rejection of an Ask to Buy request.
    public void ReportLookupFailure()
    {
        if (Issue != AppleNoAdsIssue.Deferred && Issue != AppleNoAdsIssue.OtherAccount)
            Issue = AppleNoAdsIssue.VerificationFailed;
        if (!Checking) changed();
    }

    public async Task<bool> CheckAsync(bool reportEmpty = false)
    {
        if (Restoring || !current()) return false;
        int request = ++revision;
        Checking = true;
        changed();
        try
        {
            var result = await lookup();
            if (!current() || request != revision) return false;
            Owned = result.owned;
            Resolved = true;
            if (Owned) Issue = AppleNoAdsIssue.None;
            else if (reportEmpty && Issue != AppleNoAdsIssue.Deferred) Issue = AppleNoAdsIssue.NothingToRestore;
            return !Owned && !NeedsRecovery;
        }
        catch (Exception error)
        {
            if (!current() || request != revision) return false;
            ReportLookupFailure();
            Debug.LogWarning("[AppleIAP] Ad removal lookup failed: " + error.GetType().Name);
            return false;
        }
        finally
        {
            if (current() && request == revision) { Checking = false; changed(); }
        }
    }

    static bool IsNoAds(Order order) => AppleSandboxPurchaseService.ProductId(order) == GooglePlayNoAdsCatalog.ProductId;
    bool IsOtherPlayer(Order order)
    {
        var token = order?.Info?.Apple?.AppAccountToken;
        return token.HasValue && token.Value != Guid.Empty && token.Value != player;
    }
    bool IgnoreIndependentOrder(Order order)
    {
        if (!independentPurchases) return false;
        if (IsOtherPlayer(order)) return true;
        var token = order?.Info?.Apple?.AppAccountToken;
        return order is ConfirmedOrder
            && AppleSandboxPurchaseService.RawProductId(order) == GooglePlayNoAdsCatalog.ProductId
            && (!token.HasValue || token.Value == Guid.Empty);
    }

    AppleNoAdsIssue Validate(Order order)
    {
        var info = order?.Info?.Apple;
        if (!IsNoAds(order) || info?.AppAccountToken == null || info.AppAccountToken == Guid.Empty
            || string.IsNullOrWhiteSpace(info.jwsRepresentation) || info.jwsRepresentation.Length > 32768
            || string.IsNullOrEmpty(order.Info.TransactionID)) return AppleNoAdsIssue.VerificationFailed;
        return info.AppAccountToken == player ? AppleNoAdsIssue.None : AppleNoAdsIssue.OtherAccount;
    }

    // A foreign purchase must not hide a valid order or consume the gem recovery slot.
    // With separate UID checkout, foreign orders are left untouched. A price
    // tap still requires a fresh negative server lookup for this player.
    public async Task<bool> ReconcileAsync(Orders inventory, AppleNoAdsRequest request)
    {
        if (Restoring || !current()) return false;
        var orders = inventory.PendingOrders.Cast<Order>().Concat(inventory.ConfirmedOrders)
            .Where(IsNoAds)
            .Where(o => !IgnoreIndependentOrder(o)).ToArray();
        if (orders.Length != 0)
            await RecoverAsync(orders.FirstOrDefault(o => Validate(o) == AppleNoAdsIssue.None) ?? orders[0]);
        else if (inventory.DeferredOrders.Any(o => IsNoAds(o)
                     && !IgnoreIndependentOrder(o)))
            Report(AppleNoAdsIssue.Deferred);
        else if (request == AppleNoAdsRequest.Checkout) return await CheckAsync();
        else if (request == AppleNoAdsRequest.Restore) await CheckAsync(reportEmpty: true);
        return false;
    }

    public async Task RecoverAsync(Order order)
    {
        if (Restoring || !current()) return;
        if (IgnoreIndependentOrder(order)) return;
        var issue = Validate(order);
        if (issue != AppleNoAdsIssue.None)
        {
            Report(issue);
            if (!Resolved && !Checking) await CheckAsync();
            return;
        }

        // Supersede an earlier ownership read before sending the signed transaction.
        int request = ++revision;
        Checking = false;
        Restoring = true;
        Report(AppleNoAdsIssue.None);
        try
        {
            var result = await claim(order.Info.Apple.jwsRepresentation);
            if (!current() || request != revision) return;
            if (result == null || !result.owned || result.productId != GooglePlayNoAdsCatalog.ProductId)
                throw new InvalidOperationException("Unexpected ad removal receipt.");
            Owned = Resolved = true;
            if (order is PendingOrder pending)
            {
                confirmingId = order.Info.TransactionID;
                confirm(pending);
            }
        }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "TRANSACTION_REVOKED"
            || error.ErrorCode == "ACCOUNT_MISMATCH" || error.ErrorCode == "TRANSACTION_ALREADY_BOUND")
        {
            if (!current() || request != revision) return;
            bool revoked = error.ErrorCode == "TRANSACTION_REVOKED";
            if (revoked) Owned = Resolved = false;
            Restoring = false;
            Issue = revoked ? AppleNoAdsIssue.None : AppleNoAdsIssue.OtherAccount;
            // The same player might still have a grant from the other store.
            await CheckAsync(reportEmpty: revoked);
        }
        catch (Exception error)
        {
            if (!current() || request != revision) return;
            confirmingId = null;
            Issue = AppleNoAdsIssue.VerificationFailed;
            Debug.LogWarning("[AppleIAP] Ad removal recovery failed: " + error.GetType().Name);
            // A failed claim may have superseded the initial status lookup. Still
            // resolve this player's ability to watch ads, without finishing the order.
            if (!Resolved)
            {
                Restoring = false;
                await CheckAsync();
            }
        }
        finally
        {
            if (current() && request == revision)
            {
                Restoring = confirmingId != null;
                changed();
            }
        }
    }

    public void OnConfirmed(Order order)
    {
        if (confirmingId == null || confirmingId != order?.Info?.TransactionID) return;
        confirmingId = null;
        Restoring = false;
        Report(order is ConfirmedOrder ? AppleNoAdsIssue.None : AppleNoAdsIssue.VerificationFailed);
    }

    public void OnDisconnected()
    {
        if (!Restoring) return;
        ++revision;
        confirmingId = null;
        Restoring = false;
        Report(AppleNoAdsIssue.VerificationFailed);
    }
}
