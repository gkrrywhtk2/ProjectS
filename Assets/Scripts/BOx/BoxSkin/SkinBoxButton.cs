using UnityEngine;
using UnityEngine.UI;

public class SkinBoxButton : MonoBehaviour
{
    public Image boxImage;
    public Image focus;
    public Image check;
    public Image locked;

    BoxSkinSO skin;
    BoxProgressManager boxProgressManager;
    Button button;
    System.Action<SkinBoxButton> clicked;

    public BoxSkinSO Skin => skin;

    public void Initialize(BoxSkinSO skinData, BoxProgressManager progressManager, bool isFocused, System.Action<SkinBoxButton> onClicked)
    {
        skin = skinData;
        boxProgressManager = progressManager;
        clicked = onClicked;
        CacheReferences();

        if (boxImage != null)
        {
            boxImage.sprite = skinData != null ? skinData.SkinSprite : null;
            boxImage.enabled = boxImage.sprite != null;
        }

        SetFocused(isFocused);
        RefreshOwnershipState();
    }

    public void SetFocused(bool isFocused)
    {
        SetActive(focus, isFocused);
    }

    public void RefreshOwnershipState()
    {
        string skinId = skin != null ? skin.SkinId : null;
        bool isUnlocked = boxProgressManager != null && boxProgressManager.IsSkinUnlocked(skinId);
        bool isSelected = boxProgressManager != null && boxProgressManager.IsSkinSelected(skinId);

        SetActive(locked, !isUnlocked);
        SetActive(check, isSelected);
    }

    void Awake()
    {
        CacheReferences();
    }

    void OnDestroy()
    {
        if (button != null)
        {
            button.onClick.RemoveListener(HandleClick);
        }
    }

    void CacheReferences()
    {
        if (button == null)
        {
            button = GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveListener(HandleClick);
                button.onClick.AddListener(HandleClick);
            }
        }
    }

    void HandleClick()
    {
        clicked?.Invoke(this);
    }

    static void SetActive(Behaviour target, bool isActive)
    {
        if (target != null)
        {
            target.gameObject.SetActive(isActive);
        }
    }
}
