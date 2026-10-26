using System;
using UnityEngine;
using UnityEngine.UI;

public class ImageTitle : MonoBehaviour
{
    public Image title;
    [Tooltip("0: English logo, 1: Korean logo. All countries except KR use English.")]
    public Sprite[] titlesprites;

    /// <summary>Country comes from the server's login IP lookup, independently of the selected UI language.</summary>
    public void ApplyCountry(string countryCode)
    {
        if (title == null) title = GetComponent<Image>();
        if (title == null) return;

        bool korean = string.Equals(countryCode?.Trim(), "KR", StringComparison.OrdinalIgnoreCase);
        Sprite englishLogo = titlesprites is { Length: > 0 } ? titlesprites[0] : null;
        Sprite koreanLogo = titlesprites is { Length: > 1 } ? titlesprites[1] : null;
        title.sprite = korean && koreanLogo != null ? koreanLogo : englishLogo;
        title.preserveAspect = true;
        title.raycastTarget = false;
        title.enabled = title.sprite != null;
        // The authored title can be inactive in a prefab until startup chooses its logo.
        gameObject.SetActive(true);
    }
}
