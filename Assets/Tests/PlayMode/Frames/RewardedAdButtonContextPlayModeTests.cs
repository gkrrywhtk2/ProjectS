#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class RewardedAdButtonContextPlayModeTests
{
    static readonly BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly BindingFlags StaticFields = BindingFlags.Static | BindingFlags.NonPublic;
    static void Set(object target, string name, object value) => target.GetType().GetField(name, InstanceFields).SetValue(target, value);
    static Type TypeNamed(string name)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type = assembly.GetType(name);
            if (type != null) return type;
        }
        throw new InvalidOperationException("Missing runtime type " + name);
    }
    static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name).Invoke(target, args);
    static bool CanInteract(Component ad) => (bool)ad.GetType().GetProperty("CanInteract").GetValue(ad);

    [UnityTest]
    public IEnumerator AdsStayIdleDuringEntryCombatAndResultsThenAllowLobbyInput()
    {
        Type backend = TypeNamed("BackendSession"), context = TypeNamed("CombatSessionContext");
        Type gameState = TypeNamed("GameState"), backendState = TypeNamed("BackendSessionState");
        FieldInfo state = backend.GetField("state", StaticFields);
        FieldInfo handshake = backend.GetField("handshakeResult", StaticFields);
        FieldInfo loading = TypeNamed("StageEntryLoading").GetField("current", StaticFields);
        FieldInfo initialization = TypeNamed("RewardedAdPipeline").GetField("initialization", StaticFields);
        object oldState = state.GetValue(null), oldHandshake = handshake.GetValue(null), oldLoading = loading.GetValue(null);
        object oldInitialization = initialization.GetValue(null);
        PropertyInfo pending = context.GetProperty("EntryPending");
        bool entryPending = (bool)pending.GetValue(null);
        GameObject root = new("RewardedAdContextTest");
        root.SetActive(false);
        ScriptableObject reward = ScriptableObject.CreateInstance(TypeNamed("RewardItemData"));
        try
        {
            state.SetValue(null, Enum.Parse(backendState, "Bypassed"));
            handshake.SetValue(null, null);
            loading.SetValue(null, null);
            pending.SetValue(null, false);
            Set(reward, "itemType", Enum.Parse(TypeNamed("RewardItemType"), "Gold"));
            var currency = root.AddComponent(TypeNamed("CurrencyManager"));
            Set(currency, "isLoaded", true);
            var game = root.AddComponent(TypeNamed("GameStateManager"));
            Set(game, "currentState", Enum.Parse(gameState, "Playing"));
            var grant = root.AddComponent(TypeNamed("ResultRewardGrantService"));
            var target = new GameObject("AdButton", typeof(RectTransform), TypeNamed("UnityEngine.UI.Button"));
            target.transform.SetParent(root.transform);
            var ad = target.AddComponent(TypeNamed("RewardedAdButton"));
            Set(ad, "currency", currency);
            Set(ad, "gameState", game);
            Set(ad, "rewardGrantService", grant);
            Type stack = TypeNamed("RewardItemStack");
            Array items = Array.CreateInstance(stack, 1);
            items.SetValue(Activator.CreateInstance(stack, reward, 500), 0);
            Call(ad, "Configure", "free_gold", items, 3);
            var button = target.GetComponent(TypeNamed("UnityEngine.UI.Button"));
            object click = button.GetType().GetProperty("onClick").GetValue(button);
            root.SetActive(true);

            foreach (string blocked in new[] { "Playing", "Paused", "Clear", "GameOver" })
            {
                Set(game, "currentState", Enum.Parse(gameState, blocked));
                Call(ad, "PrepareAd");
                Call(click, "Invoke");
                yield return null;
                Assert.That(CanInteract(ad), Is.False, blocked);
                Assert.That(initialization.GetValue(null), Is.SameAs(oldInitialization));
            }

            Set(game, "currentState", Enum.Parse(gameState, "Ready"));
            pending.SetValue(null, true);
            Call(ad, "PrepareAd");
            Call(click, "Invoke");
            yield return null;
            Assert.That(CanInteract(ad), Is.False);
            pending.SetValue(null, false);

            var tip = new GameObject("EntryTip").AddComponent(TypeNamed("StageEntryLoading"));
            tip.transform.SetParent(root.transform);
            Set(tip, "closed", false);
            loading.SetValue(null, tip);
            Call(ad, "PrepareAd");
            Call(click, "Invoke");
            yield return null;
            Assert.That(CanInteract(ad), Is.False);
            Assert.That(initialization.GetValue(null), Is.SameAs(oldInitialization));
            tip.gameObject.SetActive(false);

            Call(ad, "Refresh");
            Assert.That(CanInteract(ad), Is.True);
            Assert.That((bool)button.GetType().GetProperty("interactable").GetValue(button), Is.True);
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
            UnityEngine.Object.Destroy(reward);
            state.SetValue(null, oldState);
            handshake.SetValue(null, oldHandshake);
            loading.SetValue(null, oldLoading);
            pending.SetValue(null, entryPending);
        }
        yield return null;
    }
}
#endif
