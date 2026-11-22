using System;

public enum GooglePlayOrderOwnership { Unknown, CurrentPlayer, OtherPlayer }

/// <summary>Decides whether a Play order belongs to the current game account.</summary>
public static class GooglePlayAccountSwitchPolicy
{
    public static Action<T> FenceCallback<T>(Func<bool> isCurrent, Action<T> callback)
    {
        if (isCurrent == null || callback == null) throw new ArgumentNullException("A callback fence is required.");
        return value => { if (isCurrent()) callback(value); };
    }

    public static GooglePlayOrderOwnership Classify(string product, string token, string orderAccount, string currentAccount)
    {
        if (!RemoteLiveGooglePlayIapOutbox.IsSupportedProduct(product) || string.IsNullOrEmpty(token) || token.Length > 4096
            || !IsHash(orderAccount) || !IsHash(currentAccount)) return GooglePlayOrderOwnership.Unknown;
        foreach (char c in token) if (c < 33 || c > 126) return GooglePlayOrderOwnership.Unknown;
        return string.Equals(orderAccount, currentAccount, StringComparison.Ordinal)
            ? GooglePlayOrderOwnership.CurrentPlayer : GooglePlayOrderOwnership.OtherPlayer;
    }

    static bool IsHash(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (char c in value)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }

}
