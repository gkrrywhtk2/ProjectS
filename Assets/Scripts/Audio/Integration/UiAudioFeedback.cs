using System.Collections.Generic;
using ProjectS.Audio;
using UnityEngine;

/// <summary>Presentation only. Never grants rewards, saves data or searches for game owners.</summary>
public static class UiAudioFeedback
{
    static ulong nextToken;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => nextToken = 0;
    public static ulong NewToken() { if (++nextToken == 0) ++nextToken; return nextToken; }
    public static ulong ReceiptToken(string receiptId)
    {
        if (string.IsNullOrEmpty(receiptId)) return NewToken();
        ulong hash = 14695981039346656037UL;
        for (int i = 0; i < receiptId.Length; i++) { hash ^= receiptId[i]; hash *= 1099511628211UL; }
        return hash == 0 ? 1 : hash;
    }
    public static void Input(SoundId id) => GameAudioService.Instance?.QueueUiFeedback(id);
    public static void Present(SoundId id, ulong token) => GameAudioService.Instance?.QueueUiFeedback(id, token);
    public static UiAudioTicket Begin(string receiptId = null) => new(GameAudioService.Instance,
        string.IsNullOrEmpty(receiptId) ? NewToken() : ReceiptToken(receiptId));
    public static void Present(SoundId id, UiAudioTicket ticket) { if (ticket.IsCurrent) ticket.Service.QueueUiFeedback(id, ticket.Token); }
    public static void Denied() => Input(SoundId.UiDenied);
    public static SoundId RewardCue(IReadOnlyList<RewardItemStack> rewards)
    {
        if (rewards != null)
            for (int i = 0; i < rewards.Count; i++)
                if (rewards[i].IsValid && (rewards[i].Item.ItemType == RewardItemType.Rune
                    || rewards[i].Item.ItemType == RewardItemType.SkillPiece || rewards[i].Item.ItemType == RewardItemType.HeroExp))
                    return SoundId.ItemAcquired;
        return SoundId.RewardClaim;
    }
}

public readonly struct UiAudioTicket
{
    internal readonly GameAudioService Service;
    internal readonly ulong Token;
    readonly uint session;
    public bool IsAssigned => Token != 0;
    public bool IsCurrent => Service != null && Service.IsInitialized && Service.SessionVersion == session;
    internal UiAudioTicket(GameAudioService service, ulong token) { Service = service; Token = token; session = service != null ? service.SessionVersion : 0; }
}
