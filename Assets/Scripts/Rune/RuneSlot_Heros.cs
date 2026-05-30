using System;
using UnityEngine;
using UnityEngine.UI;

public class RuneSlot_Heros : MonoBehaviour
{
    public int slotIndex;
    public Image runeImage;
    public GameObject lockImage;
    public Button button;

    Action<RuneSlot_Heros> clicked;

    public RuneData EquippedRune { get; private set; }
    public bool IsUnlocked { get; private set; }
    public bool HasRune => IsUnlocked && EquippedRune != null;

    public void Refresh(RuneData equippedRune, bool isUnlocked)
    {
        Refresh(equippedRune, isUnlocked, clicked);
    }

    public void Refresh(RuneData equippedRune, bool isUnlocked, Action<RuneSlot_Heros> onClicked)
    {
        EquippedRune = equippedRune;
        IsUnlocked = isUnlocked;
        clicked = onClicked;

        if (lockImage != null)
        {
            lockImage.SetActive(!isUnlocked);
        }

        if (runeImage == null)
        {
            return;
        }

        bool hasRune = isUnlocked && equippedRune != null;
        runeImage.gameObject.SetActive(hasRune);

        if (hasRune)
        {
            runeImage.sprite = GetRuneIcon(equippedRune);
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
