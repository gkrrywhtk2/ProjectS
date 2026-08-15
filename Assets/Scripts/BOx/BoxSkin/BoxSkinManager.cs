using System;
using System.Collections.Generic;
using UnityEngine;

public class BoxSkinManager : MonoBehaviour
{
    [SerializeField] private List<BoxSkinSO> skins = new();

    public IReadOnlyList<BoxSkinSO> Skins => skins;

    public BoxSkinSO GetSkinById(string skinId)
    {
        if (string.IsNullOrWhiteSpace(skinId))
        {
            return null;
        }

        foreach (BoxSkinSO skin in skins)
        {
            if (skin != null && string.Equals(skin.SkinId, skinId, StringComparison.Ordinal))
            {
                return skin;
            }
        }

        return null;
    }

    public BoxSkinSO GetDefaultSkin()
    {
        foreach (BoxSkinSO skin in skins)
        {
            if (skin != null && skin.IsDefaultSkin)
            {
                return skin;
            }
        }

        IReadOnlyList<BoxSkinSO> sortedSkins = GetSortedSkins();
        return sortedSkins.Count > 0 ? sortedSkins[0] : null;
    }

    public IReadOnlyList<BoxSkinSO> GetSortedSkins()
    {
        List<BoxSkinSO> sortedSkins = new();
        foreach (BoxSkinSO skin in skins)
        {
            if (skin != null)
            {
                sortedSkins.Add(skin);
            }
        }

        sortedSkins.Sort(CompareSkins);
        return sortedSkins;
    }

    static int CompareSkins(BoxSkinSO left, BoxSkinSO right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left == null)
        {
            return 1;
        }

        if (right == null)
        {
            return -1;
        }

        int orderComparison = left.DisplayOrder.CompareTo(right.DisplayOrder);
        return orderComparison != 0
            ? orderComparison
            : string.Compare(left.SkinId, right.SkinId, StringComparison.Ordinal);
    }
}
