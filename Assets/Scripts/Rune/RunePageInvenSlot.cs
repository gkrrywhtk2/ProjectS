using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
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
    Action<RunePageInvenSlot, OwnedRuneData> clickedWithRune;
    UnityAction buttonClickHandler;

    public OwnedRuneData OwnedRuneData { get; private set; }
    public int RuneCount { get; private set; }
    public bool IsUnlocked { get; private set; }
    public bool HasRune => IsUnlocked && IsValidRune(OwnedRuneData);
    public string OwnedRuneId => OwnedRuneData != null ? OwnedRuneData.ownedRuneId : string.Empty;

    public void Refresh(OwnedRuneData ownedRuneData, bool isUnlocked, bool isFocused = false)
    {
        RefreshInternal(ownedRuneData, 1, isUnlocked, isFocused, clicked, clickedWithRune);
    }

    public void Refresh(OwnedRuneData ownedRuneData, bool isUnlocked, bool isFocused, Action<RunePageInvenSlot> onClicked)
    {
        RefreshInternal(ownedRuneData, 1, isUnlocked, isFocused, onClicked, null);
    }

    public void Refresh(OwnedRuneData ownedRuneData, int runeCount, bool isUnlocked, bool isFocused, Action<RunePageInvenSlot> onClicked)
    {
        RefreshInternal(ownedRuneData, runeCount, isUnlocked, isFocused, onClicked, null);
    }

    public void Refresh(OwnedRuneData ownedRuneData, int runeCount, bool isUnlocked, bool isFocused, Action<RunePageInvenSlot, OwnedRuneData> onClicked)
    {
        RefreshInternal(ownedRuneData, runeCount, isUnlocked, isFocused, null, onClicked);
    }

    void RefreshInternal(
        OwnedRuneData ownedRuneData,
        int runeCount,
        bool isUnlocked,
        bool isFocused,
        Action<RunePageInvenSlot> onClicked,
        Action<RunePageInvenSlot, OwnedRuneData> onClickedWithRune)
    {
        OwnedRuneData = ownedRuneData;
        RuneCount = Mathf.Max(0, runeCount);
        IsUnlocked = isUnlocked;
        clicked = onClicked;
        clickedWithRune = onClickedWithRune;

        bool hasRune = isUnlocked && IsValidRune(ownedRuneData);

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
        buttonClickHandler ??= HandleClicked;
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(buttonClickHandler);
    }

    void HandleClicked()
    {
        OwnedRuneData clickedRuneData = OwnedRuneData;
        if (!IsUnlocked || !IsValidRune(clickedRuneData))
        {
            return;
        }

        if (clickedWithRune != null)
        {
            clickedWithRune.Invoke(this, clickedRuneData);
            return;
        }

        clicked?.Invoke(this);
    }

    void OnDestroy()
    {
        if (button != null && buttonClickHandler != null)
        {
            button.onClick.RemoveListener(buttonClickHandler);
        }
    }

    bool IsValidRune(OwnedRuneData ownedRuneData)
    {
        return ownedRuneData != null
            && ownedRuneData.runeData != null
            && !string.IsNullOrWhiteSpace(ownedRuneData.ownedRuneId);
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
