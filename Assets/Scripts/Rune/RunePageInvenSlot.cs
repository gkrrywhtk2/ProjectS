using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RunePageInvenSlot : MonoBehaviour
{
    public int slotIndex;
    public Image runeIcon;//128
    public Image icon_Check;
    public Image icon_Foucus;
    public Color lockColor;
    public Color unLockColor;
    public Image backGroundImage;
    public Button button;
    public TMP_Text count_Text;

    Action<RunePageInvenSlot> clicked;

    public OwnedRuneData OwnedRuneData { get; private set; }
    public int RuneCount { get; private set; }
    public bool IsUnlocked { get; private set; }
    public bool HasRune => IsUnlocked && OwnedRuneData != null && OwnedRuneData.runeData != null;

    public void Refresh(OwnedRuneData ownedRuneData, bool isUnlocked, bool isFocused = false)
    {
        Refresh(ownedRuneData, isUnlocked, isFocused, clicked);
    }

    public void Refresh(OwnedRuneData ownedRuneData, bool isUnlocked, bool isFocused, Action<RunePageInvenSlot> onClicked)
    {
        Refresh(ownedRuneData, 1, isUnlocked, isFocused, onClicked);
    }

    public void Refresh(OwnedRuneData ownedRuneData, int runeCount, bool isUnlocked, bool isFocused, Action<RunePageInvenSlot> onClicked)
    {
        OwnedRuneData = ownedRuneData;
        RuneCount = Mathf.Max(0, runeCount);
        IsUnlocked = isUnlocked;
        clicked = onClicked;

        bool hasRune = isUnlocked && ownedRuneData != null && ownedRuneData.runeData != null;

        if (backGroundImage != null)
        {
            Color backgroundColor = isUnlocked ? unLockColor : lockColor;
            backgroundColor.a = isUnlocked && !hasRune ? 0f : backgroundColor.a;
            backGroundImage.color = backgroundColor;
        }

        if (runeIcon != null)
        {
            runeIcon.gameObject.SetActive(hasRune);
            runeIcon.enabled = hasRune;
            runeIcon.sprite = hasRune ? GetRuneIcon(ownedRuneData.runeData) : null;
        }

        if (icon_Check != null)
        {
            icon_Check.gameObject.SetActive(false);
        }

        if (icon_Foucus != null)
        {
            icon_Foucus.gameObject.SetActive(isUnlocked && isFocused);
        }

        if (count_Text != null)
        {
            count_Text.gameObject.SetActive(hasRune);
            count_Text.text = hasRune ? RuneCount.ToString() : string.Empty;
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

        if (runeData.Icon_Ori != null)
        {
            return runeData.Icon_Ori;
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
