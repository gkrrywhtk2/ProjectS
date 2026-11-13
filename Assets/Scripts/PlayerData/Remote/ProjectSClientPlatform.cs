using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Builds the self-reported platform/version/build headers used for service
/// compatibility checks and login diagnostics. They can restrict an obsolete
/// client, but must never grant identity, gameplay, or purchase authority.
/// </summary>
public static class ProjectSClientPlatform
{
    public const string HeaderName = "X-ProjectS-Client-Platform";
    public const string VersionHeaderName = "X-ProjectS-Client-Version";
    public const string BuildHeaderName = "X-ProjectS-Client-Build";
    public const string EnvironmentHeaderName = "X-ProjectS-Environment";
    public const string DeviceModelHeaderName = "X-ProjectS-Device-Model";
    public const string RegionHeaderName = "X-ProjectS-Region";
    public const string TextProtocolHeaderName = "X-ProjectS-Text-Protocol";
    public const string TextProtocol = "keys-v1";
    public const string MacOS = "macOS";
    public const string IOS = "iOS";
    public const string Android = "Android";
    public const string Unknown = "Unknown";

    public static string Current => Resolve(Application.platform);
    public static string CurrentDeviceModel => SanitizeHeaderValue(SystemInfo.deviceModel, 128);
    public static string CurrentRegion => ResolveCurrentRegion();

    public static IReadOnlyDictionary<string, string> CreateRequestHeaders(
        string clientVersion,
        int clientBuild,
        string environment)
    {
        return new Dictionary<string, string>
        {
            [HeaderName] = Current,
            [VersionHeaderName] = string.IsNullOrWhiteSpace(clientVersion)
                ? Unknown
                : clientVersion.Trim(),
            [BuildHeaderName] = Mathf.Max(0, clientBuild).ToString(),
            [EnvironmentHeaderName] = NormalizeEnvironment(environment),
            [DeviceModelHeaderName] = CurrentDeviceModel,
            [RegionHeaderName] = CurrentRegion,
            [TextProtocolHeaderName] = TextProtocol
        };
    }

    public static string NormalizeEnvironment(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Unknown;

        string normalized = value.Trim().ToLowerInvariant();
        if (normalized.Length > 32)
            return Unknown;

        for (int index = 0; index < normalized.Length; index++)
        {
            char character = normalized[index];
            bool isAllowed = (character >= 'a' && character <= 'z')
                || (character >= '0' && character <= '9')
                || character == '-';
            if (!isAllowed)
                return Unknown;
        }

        return normalized;
    }

    private static string ResolveCurrentRegion()
    {
        try
        {
            string region = RegionInfo.CurrentRegion.TwoLetterISORegionName?.ToUpperInvariant();
            if (region != null && region.Length == 2
                && region[0] >= 'A' && region[0] <= 'Z'
                && region[1] >= 'A' && region[1] <= 'Z')
            {
                return region;
            }
        }
        catch (CultureNotFoundException)
        {
            // Some editor/device configurations use an invariant culture.
        }

        return Unknown;
    }

    private static string SanitizeHeaderValue(string value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Unknown;

        string trimmed = value.Trim();
        int length = Mathf.Min(trimmed.Length, maxLength);
        char[] sanitized = new char[length];
        for (int index = 0; index < length; index++)
        {
            char current = trimmed[index];
            sanitized[index] = char.IsControl(current) ? ' ' : current;
        }

        string result = new string(sanitized).Trim();
        return string.IsNullOrEmpty(result) ? Unknown : result;
    }

    public static string Resolve(RuntimePlatform platform)
    {
        return platform switch
        {
            RuntimePlatform.OSXEditor => MacOS,
            RuntimePlatform.OSXPlayer => MacOS,
            RuntimePlatform.IPhonePlayer => IOS,
            RuntimePlatform.Android => Android,
            _ => Unknown
        };
    }
}
