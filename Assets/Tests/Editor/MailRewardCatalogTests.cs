#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using Object = UnityEngine.Object;

public sealed class MailRewardCatalogTests
{
    [Test] public void EveryRewardAndEveryRuneIsResolvableIncludingPlayerExp()
    {
        var catalog = Resources.Load<MailRewardCatalog>("MailRewardCatalog");
        var rewards = AssetDatabase.FindAssets("t:RewardItemData").Select(g => AssetDatabase.LoadAssetAtPath<RewardItemData>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
        foreach (var reward in rewards) Assert.That(catalog.Find(reward.ItemId), Is.Not.Null, reward.ItemId);
        Assert.That(rewards.Select(r => r.ItemId).Distinct().Count(), Is.EqualTo(49));
        Assert.That(catalog.Find("player_exp").ItemType, Is.EqualTo(RewardItemType.PlayerExp));
        var runes = AssetDatabase.FindAssets("t:RuneData").Select(g => AssetDatabase.LoadAssetAtPath<RuneData>(AssetDatabase.GUIDToAssetPath(g)));
        foreach (var rune in runes) Assert.That(catalog.Find("rune_" + rune.RuneId).RuneData, Is.SameAs(rune));
    }
    [TestCase("ko")][TestCase("en")][TestCase("ja")][TestCase("pt-PT")][TestCase("pt-BR")]
    public void ExportedNamesComeFromActualGameRewardDisplay(string code)
    {
        LocalizationSettings.InitializationOperation.WaitForCompletion();
        var previous = LocalizationSettings.SelectedLocale;
        try
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
            var doc = Newtonsoft.Json.JsonConvert.DeserializeObject<MailRewardCatalogBuilder.MailCatalogExport>(File.ReadAllText(MailRewardCatalogBuilder.ExportPath));
            var catalog = Resources.Load<MailRewardCatalog>("MailRewardCatalog");
            foreach (var item in doc.items)
            {
                string expected = item.names[code];
                Assert.That(catalog.Find(item.itemId).ItemName, Is.EqualTo(expected), item.itemId);
            }
        }
        finally { LocalizationSettings.SelectedLocale = previous; }
    }
    [Test] public void CatalogRebuildIsIdempotent()
    {
        string before = File.ReadAllText(MailRewardCatalogBuilder.ExportPath);
        int count = AssetDatabase.FindAssets("t:RewardItemData").Length;
        MailRewardCatalogBuilder.Rebuild();
        Assert.That(File.ReadAllText(MailRewardCatalogBuilder.ExportPath), Is.EqualTo(before));
        Assert.That(AssetDatabase.FindAssets("t:RewardItemData").Length, Is.EqualTo(count));
    }
    [Test] public void PlayerExpIsClaimableOnlyThroughTheServerMailPath()
    {
        var field = typeof(BackendSession).GetField("state", BindingFlags.Static | BindingFlags.NonPublic);
        object previous = field.GetValue(null);
        var objects = new List<GameObject>();
        T Create<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name); go.SetActive(false); objects.Add(go); return go.AddComponent<T>();
        }
        void Set(object value, string name, object data) => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(value, data);
        try
        {
            field.SetValue(null, BackendSessionState.Ready);
            var notification = Create<RewardNotificationService>(); var grant = Create<ResultRewardGrantService>();
            Set(grant, "skillProgressManager", Create<SkillProgressManager>()); Set(notification, "grant", grant);
            var reward = Resources.Load<MailRewardCatalog>("MailRewardCatalog").Find("player_exp");
            Assert.That(notification.CanReceive(new[] { new RewardItemStack(reward, 10) }, mail: true), Is.True);
            Assert.That(notification.CanReceive(new[] { new RewardItemStack(reward, 10) }, mail: false), Is.False);
            field.SetValue(null, BackendSessionState.Bypassed);
            Assert.That(notification.CanReceive(new[] { new RewardItemStack(reward, 10) }, mail: true), Is.False);
        }
        finally { foreach (var go in objects.AsEnumerable().Reverse()) Object.DestroyImmediate(go); field.SetValue(null, previous); }
    }
}
#endif
