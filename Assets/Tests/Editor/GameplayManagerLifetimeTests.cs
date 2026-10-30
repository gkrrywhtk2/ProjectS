#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class GameplayManagerLifetimeTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<GameObject> created = new();

    GameObject Host(string name)
    {
        var host = new GameObject(name);
        host.SetActive(false);
        created.Add(host);
        return host;
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
        created.Clear();
    }

    [TestCase(typeof(RemoteEconomyCoordinator))]
    [TestCase(typeof(PlayerDataCoordinator))]
    public void ReacquiresAllManagersAfterTheirPreviousSceneObjectsAreDestroyed(Type coordinatorType)
    {
        Component coordinator = Host("Coordinator").AddComponent(coordinatorType);
        GameObject previous = Host("Previous scene");
        var fields = new List<FieldInfo>();
        foreach (FieldInfo field in coordinatorType.GetFields(Private))
        {
            if (!typeof(MonoBehaviour).IsAssignableFrom(field.FieldType)) continue;
            fields.Add(field);
            field.SetValue(coordinator, previous.AddComponent(field.FieldType));
        }
        Assert.That(fields.Count, Is.GreaterThanOrEqualTo(9));
        UnityEngine.Object.DestroyImmediate(previous);

        GameObject current = Host("Current scene");
        var replacements = new Dictionary<FieldInfo, Component>();
        foreach (FieldInfo field in fields)
            replacements.Add(field, current.AddComponent(field.FieldType));

        coordinatorType.GetMethod("CacheReferences", Private | BindingFlags.Public).Invoke(coordinator, null);

        foreach (var pair in replacements)
            Assert.That(pair.Key.GetValue(coordinator), Is.SameAs(pair.Value), pair.Key.Name);
    }
}
#endif
