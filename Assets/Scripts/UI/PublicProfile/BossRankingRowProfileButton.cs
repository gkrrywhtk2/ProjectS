using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Rebinding replaces the target instead of accumulating captured click listeners.</summary>
public sealed class BossRankingRowProfileButton : MonoBehaviour, IPointerClickHandler
{
    BossRankingEntry entry;
    Action<BossRankingEntry> open;
    public void Bind(BossRankingEntry value, Action<BossRankingEntry> onClick)
    {
        entry = value;
        open = onClick;
    }
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && !eventData.dragging
            && eventData.eligibleForClick && !string.IsNullOrEmpty(entry?.playerId))
            open?.Invoke(entry);
    }
}
