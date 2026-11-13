using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>Creates missing Thai prototypes only; existing font assets and profiles are never overwritten.</summary>
public static class ProjectSThaiFontPreparation
{
    [MenuItem("Tools/ProjectS/Typography/Prepare Thai Font Prototypes")]
    public static void Prepare()
    {
        foreach (string weight in new[] { "Medium", "Bold", "ExtraBold" })
        {
            string sourcePath = $"Assets/FontDownload/Thai/NotoSansThai-{weight}.ttf";
            string destination = $"Assets/Resources/UI/Typography/NotoSansThai-{weight} SDF.asset";
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(destination) != null) continue;
            Font source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
            if (source == null) throw new InvalidOperationException("Missing Thai font source: " + sourcePath);
            TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(source, 40, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (asset == null) throw new InvalidOperationException("Cannot load Thai font: " + sourcePath);
            asset.name = $"NotoSansThai-{weight} SDF";
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(asset, destination);
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }
        AssetDatabase.SaveAssets();
    }
}
