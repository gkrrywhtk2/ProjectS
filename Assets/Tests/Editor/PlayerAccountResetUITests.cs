#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class PlayerAccountResetUITests
{
    GameObject root, confirm, result;
    PlayerAccountResetUI ui;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    [SetUp]
    public void SetUp()
    {
        root = new GameObject("ResetTest", typeof(RectTransform)); root.SetActive(false);
        ui = root.AddComponent<PlayerAccountResetUI>();
        confirm = Child("Confirm"); result = Child("Result");
        Set("resetButtonLabels", new TMP_Text[] { Child("ResetLabel").AddComponent<TextMeshProUGUI>() });
        Set("confirmRoot", confirm); Set("resultRoot", result);
        foreach (string name in new[] { "confirmTitle", "confirmBody", "resultTitle", "resultBody", "confirmButtonLabel", "cancelButtonLabel", "resultButtonLabel" })
            Set(name, Child(name).AddComponent<TextMeshProUGUI>());
        foreach (string name in new[] { "confirmButton", "cancelButton", "resultButton" }) Set(name, Child(name).AddComponent<Button>());
        typeof(PlayerAccountResetUI).GetMethod("Awake", Flags).Invoke(ui, null);
    }
    GameObject Child(string name) { GameObject child = new(name, typeof(RectTransform)); child.transform.SetParent(root.transform); return child; }
    void Set(string field, object value) => typeof(PlayerAccountResetUI).GetField(field, Flags).SetValue(ui, value);
    [TearDown] public void TearDown() { Object.DestroyImmediate(root); Time.timeScale = 1; }

    [Test]
    public void CancelRestoresPriorPauseStateWithoutResetting()
    {
        ui.ResetForTesting = () => throw new AssertionException("Cancel must not reset data.");
        Time.timeScale = 0.5f;
        ui.OpenConfirmation();
        Assert.That(confirm.activeSelf, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        ui.CancelConfirmation();
        Assert.That(confirm.activeSelf, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(0.5f));
    }

    [Test]
    public async Task DoubleConfirmSendsOnceAndOnlyTheResultButtonReconnects()
    {
        var pending = new TaskCompletionSource<bool>(); int calls = 0, reconnects = 0;
        ui.ResetForTesting = () => { calls++; return pending.Task; };
        ui.ReconnectForTesting = () => reconnects++;
        ui.OpenConfirmation(); ui.ConfirmReset(); ui.ConfirmReset(); ui.CancelConfirmation();
        Assert.That(calls, Is.EqualTo(1)); Assert.That(result.activeSelf, Is.False);
        pending.SetResult(true); await ui.OperationForTesting;
        Assert.That(result.activeSelf, Is.True); Assert.That(reconnects, Is.Zero);
        ui.ConfirmResult(); ui.ConfirmResult();
        Assert.That(reconnects, Is.EqualTo(1));
    }

    [Test]
    public async Task FailureShowsRetryAndNeverReconnectsAsIfResetSucceeded()
    {
        int calls = 0, reconnects = 0;
        ui.ResetForTesting = () => ++calls == 1 ? Task.FromException(new InvalidOperationException("offline")) : Task.CompletedTask;
        ui.ReconnectForTesting = () => reconnects++;
        ui.OpenConfirmation(); ui.ConfirmReset(); await ui.OperationForTesting;
        Assert.That(result.activeSelf, Is.True); Assert.That(reconnects, Is.Zero);
        ui.ConfirmResult(); await ui.OperationForTesting;
        Assert.That(calls, Is.EqualTo(2)); Assert.That(reconnects, Is.Zero);
        ui.ConfirmResult(); Assert.That(reconnects, Is.EqualTo(1));
    }
}
#endif
