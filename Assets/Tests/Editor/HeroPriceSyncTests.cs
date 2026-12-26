#if UNITY_INCLUDE_TESTS
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class HeroPriceSyncTests
{
    [Test]
    public void SavedCatalogMatchesTheUnityExportAndBackend()
    {
        var settings = AssetDatabase.LoadAssetAtPath<BackendContentExportSettings>(
            "Assets/BackendContent/BackendContentExportSettings.asset");
        var current = BackendContentExporter.BuildDocument(settings);
        var saved = JsonUtility.FromJson<BackendContentExportDocument>(
            File.ReadAllText("Docs/BackendContent/content.v1.json"));
        Assert.That(saved.heroes.Select(h => (h.heroId, h.purchaseGemPrice)),
            Is.EquivalentTo(current.heroes.Select(h => (h.heroId, h.purchaseGemPrice))));
        Assert.That(saved.heroContentVersion, Is.EqualTo(current.heroContentVersion));
        HeroPriceSync.Run(checkOnly: true);
    }
}
#endif
