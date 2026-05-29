using System;
using UnityEngine;
using UnityEngine.UI;

public class RuneSlot_HeroDetail : MonoBehaviour
{
    public int index;
    public Image runeIcon;
    public Image borderGlow;
    public GameObject lockIcon;
    public Button button;

    Action<RuneSlot_HeroDetail> clicked;

    public RuneData EquippedRune { get; private set; }
    public bool IsUnlocked { get; private set; }
    public bool HasRune => IsUnlocked && EquippedRune != null;

    public void Refresh(RuneData equippedRune, bool isUnlocked)
    {
        Refresh(equippedRune, isUnlocked, clicked);
    }

    public void Refresh(RuneData equippedRune, bool isUnlocked, Action<RuneSlot_HeroDetail> onClicked)
    {
        bool hasRune = isUnlocked && equippedRune != null;
        EquippedRune = equippedRune;
        IsUnlocked = isUnlocked;
        clicked = onClicked;

        if (lockIcon != null)
        {
            lockIcon.SetActive(!isUnlocked);
        }

        if (runeIcon != null)
        {
            runeIcon.gameObject.SetActive(hasRune);
            runeIcon.enabled = hasRune;
            runeIcon.sprite = hasRune ? GetRuneIcon(equippedRune) : null;
        }

        if (borderGlow != null)
        {
            borderGlow.gameObject.SetActive(isUnlocked);
            borderGlow.enabled = isUnlocked;
        }

        BindButton(hasRune);
    }

    void BindButton(bool hasRune)
    {
        if (button == null)
        {
            button = GetComponent<Button>();
        }

        if (button == null)
        {
            button = GetComponentInChildren<Button>(true);
        }

        if (button == null)
        {
            return;
        }

        button.interactable = hasRune;
        button.onClick.RemoveListener(HandleClicked);
        button.onClick.AddListener(HandleClicked);
    }

    void HandleClicked()
    {
        if (!HasRune)
        {
            return;
        }

        clicked?.Invoke(this);
    }

    void OnDestroy()
    {
        if (button != null)
        {
            button.onClick.RemoveListener(HandleClicked);
        }
    }

    Sprite GetRuneIcon(RuneData runeData)
    {
        if (runeData == null)
        {
            return null;
        }

        if (runeData.Icon_Ori != null)
        {
            return runeData.Icon_Ori;
        }

        if (runeData.Icon_128 != null)
        {
            return runeData.Icon_128;
        }

        if (runeData.Icon_64 != null)
        {
            return runeData.Icon_64;
        }

        if (runeData.Icon_256 != null)
        {
            return runeData.Icon_256;
        }

        return runeData.Icon_512;
    }
}
