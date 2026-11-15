using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Opens the official ShootShootHero Discord invite from the settings button.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Button))]
public sealed class DiscordCommunityButton : MonoBehaviour
{
    [SerializeField, Tooltip("Official Discord invite URL (https://discord.gg/...)")]
    string inviteUrl;

    Button button;

    void OnEnable()
    {
        button = GetComponent<Button>();
        button.onClick.AddListener(OpenCommunity);
    }

    void OnDisable()
    {
        if (button != null) button.onClick.RemoveListener(OpenCommunity);
        button = null;
    }

    public void OpenCommunity()
    {
        if (!Uri.TryCreate(inviteUrl, UriKind.Absolute, out Uri uri) || !IsDiscordInvite(uri))
        {
            Debug.LogWarning("The ShootShootHero Discord invite URL is not configured.", this);
            return;
        }

        Application.OpenURL(uri.AbsoluteUri);
    }

    static bool IsDiscordInvite(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps) return false;
        if (uri.Host == "discord.gg" || uri.Host == "www.discord.gg") return true;
        return uri.Host == "discord.com" && uri.AbsolutePath.StartsWith("/invite/", StringComparison.OrdinalIgnoreCase);
    }
}
