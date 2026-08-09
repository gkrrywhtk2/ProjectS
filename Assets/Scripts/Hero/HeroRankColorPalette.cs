using System;
using UnityEngine;

[CreateAssetMenu(fileName = "HeroRankColorPalette", menuName = "ProjectS/Hero/Hero Rank Color Palette")]
public class HeroRankColorPalette : ScriptableObject
{
    [Serializable]
    public struct RankColor
    {
        public HeroData.Rank rank;
        public Color bgMaskColor;
        public Color glowColor;
    }

    [SerializeField] private RankColor[] rankColors;

    public bool TryGetColors(HeroData.Rank rank, out Color bgMaskColor, out Color glowColor)
    {
        if (rankColors != null)
        {
            foreach (RankColor rankColor in rankColors)
            {
                if (rankColor.rank != rank)
                {
                    continue;
                }

                bgMaskColor = rankColor.bgMaskColor;
                glowColor = rankColor.glowColor;
                return true;
            }
        }

        bgMaskColor = default;
        glowColor = default;
        return false;
    }
}
