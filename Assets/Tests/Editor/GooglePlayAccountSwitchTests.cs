#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;

public sealed class GooglePlayAccountSwitchTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    const string Other = "12345678-1234-4234-8234-123456789abd";
    const string Product = RemoteLiveGooglePlayIapOutbox.ProductId;

    [Test]
    public void PlayOrderBelongsToGamePlayerRatherThanTheSelectedPlayAccount()
    {
        string current = RemoteLiveGooglePlayIapOutbox.AccountIdForPlayer(Player);
        string other = RemoteLiveGooglePlayIapOutbox.AccountIdForPlayer(Other);
        Assert.That(GooglePlayAccountSwitchPolicy.Classify(Product, "token", current, current),
            Is.EqualTo(GooglePlayOrderOwnership.CurrentPlayer));
        Assert.That(GooglePlayAccountSwitchPolicy.Classify(Product, "token", other, current),
            Is.EqualTo(GooglePlayOrderOwnership.OtherPlayer));
        Assert.That(GooglePlayAccountSwitchPolicy.Classify(Product, "token", null, current),
            Is.EqualTo(GooglePlayOrderOwnership.Unknown));
        Assert.That(GooglePlayAccountSwitchPolicy.Classify(Product, "token", "not-verified", current),
            Is.EqualTo(GooglePlayOrderOwnership.Unknown));
        foreach (string pack in new[] { "projects.gems.pouch", "projects.gems.basket", "projects.gems.chest", "projects.gems.vault" })
        {
            Assert.That(GooglePlayAccountSwitchPolicy.Classify(pack, "token", current, current),
                Is.EqualTo(GooglePlayOrderOwnership.CurrentPlayer), pack);
            Assert.That(GooglePlayAccountSwitchPolicy.Classify(pack, "token", other, current),
                Is.EqualTo(GooglePlayOrderOwnership.OtherPlayer), pack);
        }
        Assert.That(GooglePlayAccountSwitchPolicy.Classify("another.product", "token", other, current),
            Is.EqualTo(GooglePlayOrderOwnership.Unknown));
        Assert.That(GooglePlayAccountSwitchPolicy.Classify(Product, "bad token", other, current),
            Is.EqualTo(GooglePlayOrderOwnership.Unknown));
    }

#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
    [Test]
    public async Task TrialNeverSignsOutOrDeletesTheCurrentPlayersPendingPurchase()
    {
        string path = Path.Combine(Path.GetTempPath(), "projects-switch-" + Guid.NewGuid().ToString("N"));
        var journal = new RemoteLiveGooglePlayIapOutbox(path);
        try
        {
            journal.GetOrCreate(Player, "pending-token");
            Assert.That(GuestLoginSession.CanSignOut, Is.False);
            await GuestLoginSession.SignOutAsync();
            Assert.That(GuestLoginSession.CanSignOut, Is.False);
            Assert.That(journal.LoadAll(Player).Count, Is.EqualTo(1));
            Assert.That(journal.LoadAll(Other), Is.Empty);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    }
#endif

    [Test]
    public async Task PreviousStoreCallbacksCannotCompleteNewAccountInventoryOrDeliverItsOrders()
    {
        int generation = 1;
        object currentStore = new(), oldStore = currentStore;
        var oldInventory = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var newInventory = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int appliedOrders = 0;
        var oldFetch = GooglePlayAccountSwitchPolicy.FenceCallback<bool>(
            () => generation == 1 && ReferenceEquals(currentStore, oldStore), _ => oldInventory.TrySetResult(true));
        var oldPurchase = GooglePlayAccountSwitchPolicy.FenceCallback<string>(
            () => generation == 1 && ReferenceEquals(currentStore, oldStore), _ => appliedOrders++);
        generation = 2;
        currentStore = new object();
        object newStore = currentStore;
        var newFetch = GooglePlayAccountSwitchPolicy.FenceCallback<bool>(
            () => generation == 2 && ReferenceEquals(currentStore, newStore), _ => newInventory.TrySetResult(true));
        oldFetch(true);
        oldPurchase("old-order");
        Assert.That(oldInventory.Task.IsCompleted, Is.False);
        Assert.That(newInventory.Task.IsCompleted, Is.False);
        Assert.That(appliedOrders, Is.Zero);
        newFetch(true);
        Assert.That(await newInventory.Task, Is.True);
        oldFetch(true);
        Assert.That(oldInventory.Task.IsCompleted, Is.False);
    }
}
#endif
