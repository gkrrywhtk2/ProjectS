using System;
using System.Collections.Generic;
using UnityEngine;

public static class BossCountryFlags
{
    static readonly Dictionary<string, Sprite> sprites = new(StringComparer.Ordinal);

    public static Sprite Get(string countryCode)
    {
        string code = countryCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code) || code.Length != 2
            || code[0] < 'A' || code[0] > 'Z' || code[1] < 'A' || code[1] > 'Z')
            return null;
        if (!sprites.TryGetValue(code, out Sprite sprite))
        {
            sprite = Resources.Load<Sprite>("CountryFlags/" + code);
            sprites[code] = sprite;
        }
        return sprite;
    }
}
