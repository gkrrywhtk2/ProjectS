using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

/// <summary>One earned ad keeps its original grant until persistence is acknowledged.</summary>
public sealed class RewardedAdClaimTransaction
{
    static readonly Regex PlacementPattern = new("\\A[A-Za-z0-9_-]{1,64}\\z");
    readonly Func<Task> prepare;
    readonly Func<bool> grant;
    readonly Func<Task> persist;

    public bool IsBusy { get; private set; }
    public bool HasPendingSave { get; private set; }
    public bool IsCompleted { get; private set; }

    public RewardedAdClaimTransaction(Func<Task> prepare, Func<bool> grant, Func<Task> persist)
    {
        this.prepare = prepare ?? throw new ArgumentNullException(nameof(prepare));
        this.grant = grant ?? throw new ArgumentNullException(nameof(grant));
        this.persist = persist ?? throw new ArgumentNullException(nameof(persist));
    }

    public static bool IsValidPlacementId(string id) => id != null && PlacementPattern.IsMatch(id);

    public async Task<bool> ClaimAsync()
    {
        if (IsCompleted) return true;
        if (IsBusy) return false;
        IsBusy = true;
        try
        {
            if (!HasPendingSave)
            {
                await prepare();
                if (!grant()) return false;
                HasPendingSave = true;
            }
            await persist();
            HasPendingSave = false;
            IsCompleted = true;
            return true;
        }
        catch (RemoteSnapshotProgressionConflictException)
        {
            // The coordinator restored authoritative data, so discard this earned attempt.
            HasPendingSave = false;
            throw;
        }
        finally { IsBusy = false; }
    }
}
