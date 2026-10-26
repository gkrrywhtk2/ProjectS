using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Reviewed exceptions and ownership boundaries for read-only localization validation.</summary>
[CreateAssetMenu(menuName = "ProjectS/Localization/Validation Policy")]
public sealed class ProjectSLocalizationValidationPolicy : ScriptableObject
{
    public const string DefaultAssetPath = "Assets/Editor/Localization/ProjectSLocalizationValidationPolicy.asset";

    [Serializable]
    public sealed class DynamicReferenceExemption
    {
        public string assetGuid;
        // Keep Unity's signed 64-bit file IDs as strings; float/JSON number conversions lose precision.
        public string componentFileId;
        public string propertyPath = "m_StringReference";
        [TextArea] public string reason;
    }

    [Tooltip("Only these vendor/archive folders are excluded. All other Assets scenes, prefabs and .asset files are scanned.")]
    public List<string> excludedPathPrefixes = new();
    [Tooltip("Exempts an entirely empty reference, never a broken nonempty reference. Each exception must name one asset/component/property and its runtime owner.")]
    public List<DynamicReferenceExemption> dynamicReferenceExemptions = new();

    public bool IsExcluded(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath)) return true;
        if (excludedPathPrefixes == null) return false;
        string normalized = assetPath.Replace('\\', '/');
        foreach (string prefix in excludedPathPrefixes)
        {
            if (string.IsNullOrWhiteSpace(prefix)) continue;
            string boundary = prefix.Replace('\\', '/').TrimEnd('/') + "/";
            if (normalized.StartsWith(boundary, StringComparison.Ordinal)) return true;
        }
        return false;
    }
}
