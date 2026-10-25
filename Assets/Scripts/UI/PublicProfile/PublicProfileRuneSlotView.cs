using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class PublicProfileRuneSlotView : MonoBehaviour
{
    public Image icon;
    public Image frame;
    public Image borderGlow;
    public Image lockedIcon;
    public TMP_Text label;
    public Button button;
    PublicRuneSlot slot;
    Action<PublicRuneSlot> clicked;

    void Awake() => button.onClick.AddListener(Click);
    void Click() { if (slot?.status == "EQUIPPED") clicked?.Invoke(slot); }

    public void Bind(PublicRuneSlot value, RuneData definition, Action<PublicRuneSlot> onClick)
    {
        slot = value;
        clicked = onClick;
        string state = value?.status;
        bool equipped = state == "EQUIPPED";
        icon.sprite = definition != null ? definition.Icon_128 ?? definition.Icon_Ori ?? definition.Icon_64 : null;
        icon.type = Image.Type.Simple;
        icon.preserveAspect = true;
        icon.enabled = equipped && icon.sprite != null;
        button.interactable = equipped;
        if (lockedIcon != null) lockedIcon.enabled = state == "LOCKED";
        if (borderGlow != null) borderGlow.gameObject.SetActive(state == "EQUIPPED" || state == "EMPTY");
        label.text = state switch
        {
            "EQUIPPED" => (icon.sprite == null ? "?  " : "") + PublicProfilePresentation.Grade(value.grade),
            "LOCKED" => PublicProfileLocalization.Get("slot.locked", "Lv.{0}", value.unlockHeroLevel),
            "EMPTY" => PublicProfileLocalization.Get("slot.empty", "EMPTY"),
            _ => "—"
        };
        label.rectTransform.anchoredPosition = new Vector2(0, (equipped || state == "LOCKED") ? -52 : 0);
    }
}
