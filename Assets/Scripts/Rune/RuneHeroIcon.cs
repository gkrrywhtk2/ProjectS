using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class RuneHeroIcon : MonoBehaviour, IPointerClickHandler
{
    public Image badge;
    public Sprite[] badgeSprites; 
    public TMP_Text badge_LV;
    public Image character_Icon;

    public enum OwnedState
    {
        isOwned,
        isNotOwned
    }

    public Image Dim;
    public bool isFocused;
    public Image foucsBorder;
    public OwnedState state;

    [SerializeField] private Button button;

    string heroId;
    bool isOwned;
    Action<string> clicked;

    public string HeroId => heroId;

    public void Init(HeroData heroData, HeroProgressData progressData, int maxHeroLevel, bool focused, Action<string> onClicked)
    {
        heroId = heroData != null ? heroData.HeroId : string.Empty;
        clicked = onClicked;

        int level = progressData != null ? Mathf.Max(1, progressData.level) : 1;
        isOwned = progressData != null && progressData.isOwned;
        bool isMaxLevel = level >= Mathf.Max(1, maxHeroLevel);

        state = isOwned ? OwnedState.isOwned : OwnedState.isNotOwned;

        ApplyBadge(isMaxLevel ? 1 : 0);
        ApplyLevel(level);
        ApplyOwnedState(isOwned);
        SetFocused(focused);
        BindButton();
    }

    public void SetFocused(bool focused)
    {
        isFocused = focused;

        if (foucsBorder != null)
        {
            foucsBorder.gameObject.SetActive(focused);
        }
    }

    void ApplyBadge(int badgeIndex)
    {
        if (badge == null || badgeSprites == null || badgeIndex < 0 || badgeIndex >= badgeSprites.Length)
        {
            return;
        }

        Sprite sprite = badgeSprites[badgeIndex];
        if (sprite != null)
        {
            badge.sprite = sprite;
        }
    }

    void ApplyLevel(int level)
    {
        if (badge_LV != null)
        {
            badge_LV.text = Mathf.Max(1, level).ToString();
        }
    }

    void ApplyOwnedState(bool isOwned)
    {
        if (Dim == null)
        {
            Dim = FindChildImage("Dim");
        }

        if (Dim != null)
        {
            Dim.gameObject.SetActive(!isOwned);
        }
    }

    void BindButton()
    {
        if (button == null)
        {
            button = GetComponent<Button>();
        }

        if (button == null)
        {
            return;
        }

        button.interactable = isOwned;
        button.onClick.RemoveListener(HandleClicked);
        button.onClick.AddListener(HandleClicked);
    }

    void HandleClicked()
    {
        if (!isOwned || string.IsNullOrWhiteSpace(heroId))
        {
            return;
        }

        clicked?.Invoke(heroId);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        HandleClicked();
    }

    Image FindChildImage(string targetName)
    {
        Image[] images = GetComponentsInChildren<Image>(true);
        foreach (Image image in images)
        {
            if (image == null || image.transform == transform)
            {
                continue;
            }

            if (string.Equals(image.name, targetName, StringComparison.Ordinal))
            {
                return image;
            }
        }

        foreach (Image image in images)
        {
            if (image == null || image.transform == transform)
            {
                continue;
            }

            if (image.name.IndexOf(targetName, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return image;
            }
        }

        return null;
    }
}
