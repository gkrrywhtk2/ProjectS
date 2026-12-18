#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Purchasing;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class AppleNoAdsRecoveryTests
{
    const string Ads = GooglePlayNoAdsCatalog.ProductId;
    const string Gems = "projects.gems.pouch";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    Guid player;
    int claims, lookups;
    bool current;
    PendingOrder confirmed;
    AppleNoAdsRecovery recovery;
    Func<Task<RemoteAppleNoAdsResponse>> query, grant;

    sealed class Info : IOrderInfo, IAppleOrderInfo
    {
        public IAppleOrderInfo Apple => this;
        public IGoogleOrderInfo Google => null;
        public IPaymentProvidersOrderInfo PaymentProviders => null;
        public List<IPurchasedProductInfo> PurchasedProductInfo { get; set; } = new();
        public string TransactionID { get; set; } = "1234";
        public string Receipt => "";
        public string AppReceipt => "";
        public string OriginalTransactionID { get; set; }
        public OwnershipType OwnershipType { get; set; }
        public string StoreName { get; set; } = AppleAppStore.Name;
        public Guid? AppAccountToken { get; set; }
        public string jwsRepresentation { get; set; } = "header.payload.proof";
    }

    static Product ProductFor(string id)
    {
        var definition = new ProductDefinition(id, id.Replace("projects.", "projects.ios."),
            id == Ads ? ProductType.NonConsumable : ProductType.Consumable);
        return (Product)typeof(Product).GetConstructor(Private, null,
            new[] { typeof(ProductDefinition), typeof(ProductMetadata), typeof(bool) }, null).Invoke(
            new object[] { definition, new ProductMetadata("$4.99", "Test", "Test", "USD", 4.99m), true });
    }

    static PendingOrder Pending(Guid? account, string product = Ads) =>
        new(new Cart(ProductFor(product)), new Info { AppAccountToken = account });
    static ConfirmedOrder Purchased(Guid? account, string product = Ads) =>
        new(new Cart(ProductFor(product)), new Info { AppAccountToken = account });
    static Orders Inventory(params Order[] orders) => new(orders.OfType<ConfirmedOrder>().ToList(),
        orders.OfType<PendingOrder>().ToList(), orders.OfType<DeferredOrder>().ToList());
    static RemoteAppleNoAdsResponse Owned(bool owned) =>
        new() { owned = owned, productId = owned ? Ads : null };
    static void Set(object target, string name, object value) =>
        target.GetType().GetField(name, Private).SetValue(target, value);
    static object Invoke(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, Private).Invoke(target, args);

    [SetUp]
    public void SetUp()
    {
        player = Guid.NewGuid();
        current = true;
        claims = lookups = 0;
        confirmed = null;
        query = () => Task.FromResult(Owned(false));
        grant = () => Task.FromResult(Owned(true));
        recovery = new AppleNoAdsRecovery(player, () => { lookups++; return query(); },
            signed => { claims++; return grant(); }, p => confirmed = p, () => current, () => { });
    }

    [Test]
    public async Task OnlyFreshNegativeServerAndStoreChecksAllowGuestCheckout()
    {
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Inventory), Is.False);
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Restore), Is.False);
        Assert.That(recovery.Issue, Is.EqualTo(AppleNoAdsIssue.NothingToRestore));
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Checkout), Is.True);
        query = () => Task.FromResult(Owned(true));
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Checkout), Is.False);
        Assert.That(lookups, Is.EqualTo(3));
        Assert.That(recovery.Owned, Is.True);
        Assert.That(claims, Is.Zero);
    }

    [Test]
    public async Task IndependentUidCheckoutIgnoresForeignLegacyPurchaseAndGrantsNewUidPurchase()
    {
        recovery = new AppleNoAdsRecovery(player, () => { lookups++; return query(); },
            signed => { claims++; return grant(); }, p => confirmed = p, () => current, () => { },
            independentPurchases: true);
        var previousPlayersPurchase = Purchased(Guid.NewGuid());
        await recovery.ReconcileAsync(Inventory(previousPlayersPurchase), AppleNoAdsRequest.Inventory);
        Assert.That(await recovery.ReconcileAsync(Inventory(previousPlayersPurchase), AppleNoAdsRequest.Checkout), Is.True);
        Assert.That(recovery.Issue, Is.EqualTo(AppleNoAdsIssue.None));
        Assert.That(claims, Is.Zero);
        Assert.That(confirmed, Is.Null);
        Assert.That(await recovery.ReconcileAsync(Inventory(Purchased(null)), AppleNoAdsRequest.Checkout), Is.True);
        Assert.That(claims, Is.Zero);

        var newPurchase = Pending(player, GooglePlayNoAdsCatalog.UidProductId);
        await recovery.RecoverAsync(newPurchase);
        Assert.That(recovery.Owned, Is.True);
        Assert.That(claims, Is.EqualTo(1));
        Assert.That(confirmed, Is.SameAs(newPurchase));
    }

    [Test]
    public async Task AccountChangeDuringOwnershipLookupNeverStartsCheckout()
    {
        var result = new TaskCompletionSource<RemoteAppleNoAdsResponse>();
        query = () => result.Task;
        var check = recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Checkout);
        current = false;
        result.SetResult(Owned(false));
        Assert.That(await check, Is.False);
    }

    [Test]
    public async Task FailedPreflightRequiresAnotherTapAfterSuccessfulRecovery()
    {
        query = () => Task.FromException<RemoteAppleNoAdsResponse>(new IOException());
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Checkout), Is.False);
        Assert.That(recovery.Issue, Is.EqualTo(AppleNoAdsIssue.VerificationFailed));
        query = () => Task.FromResult(Owned(false));
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Restore), Is.False);
        Assert.That(recovery.NeedsRecovery, Is.False);
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Checkout), Is.True);
        Assert.That(claims, Is.Zero);
    }

    [TestCase(AppleNoAdsRequest.Checkout)]
    [TestCase(AppleNoAdsRequest.Inventory)]
    [TestCase(AppleNoAdsRequest.Restore)]
    public async Task SamePlayerRestoresConfirmedOrderWithoutRepurchaseOrSecondConfirmation(AppleNoAdsRequest reason)
    {
        var orders = Inventory(Pending(Guid.NewGuid()), Purchased(player));
        Assert.That(await recovery.ReconcileAsync(orders, reason), Is.False);
        Assert.That(recovery.Owned && recovery.Resolved, Is.True);
        Assert.That(claims, Is.EqualTo(1));
        Assert.That(confirmed, Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ForeignGuestCannotClaimFinishOrRepurchase(bool pending)
    {
        var other = Guid.NewGuid();
        var inventory = pending ? Inventory(Pending(other)) : Inventory(Purchased(other));
        foreach (var action in new[] { AppleNoAdsRequest.Inventory, AppleNoAdsRequest.Restore, AppleNoAdsRequest.Checkout })
        {
            Assert.That(await recovery.ReconcileAsync(inventory, action), Is.False);
            Assert.That(recovery.Issue, Is.EqualTo(AppleNoAdsIssue.OtherAccount));
            Assert.That(recovery.NeedsRecovery && !recovery.Owned, Is.True);
            Assert.That(claims, Is.Zero);
            Assert.That(confirmed, Is.Null);
        }
    }

    [Test]
    public async Task MissingProofOrTokenIsRetryableAndNeverTreatedAsAnotherAccount()
    {
        var unsigned = Pending(player);
        unsigned.Info.Apple.jwsRepresentation = "";
        var oversize = Pending(player);
        oversize.Info.Apple.jwsRepresentation = new string('x', 32769);
        foreach (var order in new[] { unsigned, oversize, Pending(null), Pending(Guid.Empty) })
        {
            Assert.That(await recovery.ReconcileAsync(Inventory(order), AppleNoAdsRequest.Checkout), Is.False);
            Assert.That(recovery.Issue, Is.EqualTo(AppleNoAdsIssue.VerificationFailed));
            Assert.That(recovery.NeedsRecovery, Is.True);
            Assert.That(claims, Is.Zero);
            Assert.That(confirmed, Is.Null);
        }
        await recovery.ReconcileAsync(Inventory(Purchased(player)), AppleNoAdsRequest.Restore);
        Assert.That(recovery.Owned, Is.True);
    }

    [Test]
    public async Task FailedSettlementRetriesAndFinishesOnlyAfterGrant()
    {
        var pending = Pending(player);
        grant = () => Task.FromException<RemoteAppleNoAdsResponse>(new IOException());
        await recovery.RecoverAsync(pending);
        Assert.That(confirmed, Is.Null);
        Assert.That(recovery.Issue, Is.EqualTo(AppleNoAdsIssue.VerificationFailed));
        Assert.That(recovery.Resolved && !recovery.Owned, Is.True);
        var response = new TaskCompletionSource<RemoteAppleNoAdsResponse>();
        grant = () => response.Task;
        var retry = recovery.ReconcileAsync(Inventory(pending), AppleNoAdsRequest.Restore);
        await recovery.RecoverAsync(pending);
        Assert.That(confirmed, Is.Null);
        Assert.That(claims, Is.EqualTo(2));
        response.SetResult(Owned(true));
        Assert.That(await retry, Is.False);
        Assert.That(confirmed, Is.SameAs(pending));
        Assert.That(recovery.Restoring, Is.True);
        recovery.OnConfirmed(new ConfirmedOrder(pending.CartOrdered, pending.Info));
        Assert.That(recovery.Restoring, Is.False);
        Assert.That(recovery.Owned, Is.True);
    }

    [Test]
    public async Task OldStatusCannotUndoGrantAndOldClaimCannotCrossAccounts()
    {
        var old = new TaskCompletionSource<RemoteAppleNoAdsResponse>();
        query = () => old.Task;
        var status = recovery.CheckAsync();
        await recovery.RecoverAsync(Purchased(player));
        old.SetResult(Owned(false));
        Assert.That(await status, Is.False);
        Assert.That(recovery.Owned, Is.True);

        var late = new TaskCompletionSource<RemoteAppleNoAdsResponse>();
        grant = () => late.Task;
        var receipt = recovery.RecoverAsync(Pending(player));
        current = false;
        late.SetResult(Owned(true));
        await receipt;
        Assert.That(confirmed, Is.Null);
    }

    [TestCase("TRANSACTION_REVOKED", AppleNoAdsIssue.NothingToRestore)]
    [TestCase("ACCOUNT_MISMATCH", AppleNoAdsIssue.OtherAccount)]
    [TestCase("TRANSACTION_ALREADY_BOUND", AppleNoAdsIssue.OtherAccount)]
    public async Task ServerRejectionNeverFinishesTheOrderAndPreservesAnotherStore(string error, AppleNoAdsIssue issue)
    {
        grant = () => Task.FromException<RemoteAppleNoAdsResponse>(new RemotePlayerApiException(409, error, ""));
        await recovery.RecoverAsync(Pending(player));
        Assert.That(recovery.Issue, Is.EqualTo(issue));
        Assert.That(confirmed, Is.Null);
        query = () => Task.FromResult(Owned(true));
        await recovery.RecoverAsync(Pending(player));
        Assert.That(recovery.Owned, Is.True);
        Assert.That(confirmed, Is.Null);
    }

    [Test]
    public async Task DeferredDoesNotStartAnotherPayment()
    {
        var deferred = new DeferredOrder(new Cart(ProductFor(Ads)), new Info());
        Assert.That(await recovery.ReconcileAsync(Inventory(deferred), AppleNoAdsRequest.Checkout), Is.False);
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Restore), Is.False);
        Assert.That(await recovery.ReconcileAsync(Inventory(), AppleNoAdsRequest.Checkout), Is.False);
        Assert.That(recovery.Issue, Is.EqualTo(AppleNoAdsIssue.Deferred));
        Assert.That(claims, Is.Zero);
        await recovery.RecoverAsync(Pending(player));
        Assert.That(recovery.Owned, Is.True);
    }

    AppleSandboxPurchaseService CreateService(GameObject root)
    {
        var service = root.AddComponent<AppleSandboxPurchaseService>();
        Set(service, "ownerPlayerId", player.ToString("D"));
        Set(service, "noAds", recovery);
        Invoke(service, "OnProductsFetched", new List<Product> { ProductFor(Gems), ProductFor(Ads) });
        Invoke(service, "OnPurchasesFetched", Inventory());
        return service;
    }

    [Test]
    public void CancelWhileFetchingReleasesAccountAndDoesNotInvalidateGems()
    {
        var owner = new GameObject("Closing Apple purchase panel");
        try
        {
            var service = CreateService(owner);
            Set(service, "noAdsRequest", AppleNoAdsRequest.Checkout);
            Set(service, "fetchingPurchases", true);
            Assert.That(service.BlocksAccountChanges, Is.True);
            service.CancelNoAdsCheckoutCheck();
            Assert.That(service.BlocksAccountChanges, Is.False);
            Assert.That(service.IsCheckingNoAds, Is.False);
            Invoke(service, "OnPurchasesFailed", new object[] { null });
            Assert.That((bool)Invoke(service, "InventoryReadyFor", Gems), Is.True);
            Assert.That(claims + lookups, Is.Zero);
        }
        finally { Object.DestroyImmediate(owner); }
    }

    [Test]
    public async Task DuplicateFromAnotherGuestAtCheckoutCannotDisableGemsOrStartRecoveryForWrongPlayer()
    {
        var owner = new GameObject("Store account changed after checking");
        try
        {
            var service = CreateService(owner);
            await recovery.CheckAsync();
            Set(service, "checkout", true);
            Set(service, "activeProductId", Ads);
            Invoke(service, "OnFailed", new FailedOrder(Purchased(Guid.NewGuid()),
                PurchaseFailureReason.DuplicateTransaction, "Already purchased"));
            Assert.That(service.NoAdsIssue, Is.EqualTo(AppleNoAdsIssue.OtherAccount));
            Assert.That((bool)Invoke(service, "InventoryReadyFor", Ads), Is.False);
            Assert.That((bool)Invoke(service, "InventoryReadyFor", Gems), Is.True);
            Assert.That(service.BlocksAccountChanges, Is.False);
            Assert.That(claims, Is.Zero);
            Assert.That(confirmed, Is.Null);
        }
        finally { Object.DestroyImmediate(owner); }
    }

    [Test]
    public void PreviousGuestsUnfinishedGemDoesNotOccupyCurrentPlayersQueue()
    {
        var owner = new GameObject("Switched Apple account");
        try
        {
            var service = CreateService(owner);
            var other = Pending(Guid.NewGuid(), Gems);
            Invoke(service, "OnPurchasesFetched", Inventory(other));
            Invoke(service, "OnPending", other);
            Invoke(service, "OnConfirmed", new ConfirmedOrder(other.CartOrdered, other.Info));
            Assert.That((bool)Invoke(service, "InventoryReadyFor", Gems), Is.True);
            Assert.That(service.ActiveProductId, Is.Null);
            Assert.That(service.BlocksAccountChanges, Is.False);
            var mine = Pending(player, Gems);
            Invoke(service, "OnPurchasesFetched", Inventory(other, mine));
            Assert.That(service.ActiveProductId, Is.EqualTo(Gems));
            Assert.That(service.BlocksAccountChanges, Is.True);
            Assert.That(confirmed, Is.Null);
        }
        finally { Object.DestroyImmediate(owner); }
    }

    [Test]
    public async Task RejectedAdRemovalDoesNotDisableGemInventoryOrReplaceAnActiveGemOrder()
    {
        var root = new GameObject("IAP policy test");
        try
        {
            var service = CreateService(root);
            bool Ready(string id) => (bool)Invoke(service, "InventoryReadyFor", id);
            Assert.That(Ready(Gems), Is.True, "An unresolved ad entitlement must not lock the gem store.");
            await recovery.CheckAsync();
            Assert.That(Ready(Ads), Is.True);
            Set(service, "checkout", true);
            Set(service, "activeProductId", Ads);
            Invoke(service, "OnPending", Pending(Guid.NewGuid()));
            Assert.That(Ready(Ads), Is.False);
            Assert.That(Ready(Gems), Is.True);
            Assert.That(service.BlocksAccountChanges, Is.False);
            Set(service, "noAdsRequest", AppleNoAdsRequest.Restore);
            Invoke(service, "InventoryFailed");
            Assert.That(Ready(Gems), Is.True);
            var gem = Pending(player, Gems);
            Invoke(service, "OnPurchasesFetched", Inventory(gem, Pending(Guid.NewGuid())));
            Assert.That(service.ActiveProductId, Is.EqualTo(Gems));
            Invoke(service, "OnPending", Pending(null));
            Assert.That(service.ActiveProductId, Is.EqualTo(Gems));
            Assert.That(service.BlocksAccountChanges, Is.True);
            Assert.That(confirmed, Is.Null);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void ApplePanelBindsRealTranslationsAndReusesControls()
    {
        var sourceScene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var previous = LocalizationSettings.SelectedLocale;
        var owner = new GameObject("Offline Apple owner");
        try
        {
            var service = CreateService(owner);
            var panel = sourceScene.GetRootGameObjects().SelectMany(r =>
                r.GetComponentsInChildren<AdFreeShopPopup>(true)).Single();
            string[] codes = { "ko", "en", "ja", "fr", "de", "pt-PT", "pt-BR", "es-419", "ru", "vi", "th", "ko" };
            foreach (int height in new[] { 2532, 2080 })
            foreach (string code in codes)
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                LocalizationSettings.StringDatabase.GetTableAsync("Shop").WaitForCompletion();
                const string folder = "Logs/AppleNoAds";
                Directory.CreateDirectory(folder);
                foreach (var issue in new[] { AppleNoAdsIssue.OtherAccount, AppleNoAdsIssue.VerificationFailed,
                    AppleNoAdsIssue.Deferred, AppleNoAdsIssue.NothingToRestore })
                {
                    recovery.Report(issue);
                    bool hint = issue == AppleNoAdsIssue.OtherAccount || issue == AppleNoAdsIssue.Deferred;
                    string name = "Apple-" + issue + "-" + height;
                    var frame = ProjectSKoreanTypographyValidation.Render(panel.gameObject, name, code, "sweep-apple",
                        1170, height, imageDirectory: folder, bind: copy => {
                            var popup = copy.GetComponent<AdFreeShopPopup>();
                            Invoke(popup, "Awake");
                            Invoke(popup, "Refresh");
                            Invoke(popup, "BindApple", service);
                            Invoke(popup, "RefreshApple");
                            Invoke(popup, "OnDisable");
                            copy.SetActive(false);
                            copy.SetActive(true);
                            Invoke(popup, "BindApple", service);
                            Set(popup, "requestedRecovery", true);
                            Invoke(popup, "RefreshApple");
                            var ticket = copy.transform.Find("Popup_Ticket");
                            Assert.That(ticket.Find("Button_RestorePurchases"), Is.Null);
                            if (hint)
                            {
                                Assert.That(ticket.Find("Button_Price").gameObject.activeSelf, Is.False);
                                Assert.That(ticket.Find("AccountHint").GetComponent<TMP_Text>().text,
                                    Is.EqualTo(Translation(issue == AppleNoAdsIssue.OtherAccount ? "adfree.other_account" : "adfree.deferred")));
                                Assert.That(copy.transform.Find("AdFreeNotice"), Is.Null);
                            }
                            else
                            {
                                Assert.That(copy.transform.Find("AdFreeNotice/Popup04_TopBar/Text_Info").GetComponent<TMP_Text>().text,
                                    Is.EqualTo(Translation(issue == AppleNoAdsIssue.NothingToRestore ? "adfree.empty" : "adfree.verification_failed")));
                            }
                        }, afterRender: copy => Invoke(copy.GetComponent<AdFreeShopPopup>(), "OnDisable"));
                    File.WriteAllText(folder + "/" + name + "-" + code + ".json", JsonUtility.ToJson(frame, true));
                    foreach (var text in frame.texts.Where(t => t.rendered))
                        Assert.That(text.overflow || text.truncated || text.boundsOverflow || text.controlBoundsOverflow,
                            Is.False, $"{name} {code} {text.path} {text.text}");
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(owner);
            LocalizationSettings.SelectedLocale = previous;
            EditorSceneManager.ClosePreviewScene(sourceScene);
        }
    }

    static string Translation(string key) => LocalizationSettings.StringDatabase.GetTableEntry("Shop", key).Entry.LocalizedValue;
}
#endif
