using UnityEngine;
using UnityEngine.UI;

public class HeroMenuBar_Root : MonoBehaviour
{
    public Image hero_Button;
    public Image rune_Button;
    public Sprite[] button_ActiveSprite;//0 : 비활성화 된 페이지, 1 : 활성화 된 페이지

    Hero_Rune_Root owner;
    Button heroButton;
    Button runeButton;

    void OnDisable()
    {
        UnbindButtons();
    }

    public void Initialize(Hero_Rune_Root targetOwner)
    {
        owner = targetOwner;
        BindButtons();
    }

    public void Refresh(bool isHeroPageActive)
    {
        SetButtonSprite(hero_Button, isHeroPageActive);
        SetButtonSprite(rune_Button, !isHeroPageActive);
    }

    void BindButtons()
    {
        CacheButtons();

        if (heroButton != null)
        {
            heroButton.onClick = new Button.ButtonClickedEvent();
            heroButton.onClick.AddListener(HandleHeroButtonClicked);
        }

        if (runeButton != null)
        {
            runeButton.onClick = new Button.ButtonClickedEvent();
            runeButton.onClick.AddListener(HandleRuneButtonClicked);
        }
    }

    void UnbindButtons()
    {
        if (heroButton != null)
        {
            heroButton.onClick.RemoveListener(HandleHeroButtonClicked);
        }

        if (runeButton != null)
        {
            runeButton.onClick.RemoveListener(HandleRuneButtonClicked);
        }
    }

    void CacheButtons()
    {
        if (heroButton == null && hero_Button != null)
        {
            heroButton = hero_Button.GetComponent<Button>();
            if (heroButton == null)
            {
                heroButton = hero_Button.GetComponentInParent<Button>();
            }
        }

        if (runeButton == null && rune_Button != null)
        {
            runeButton = rune_Button.GetComponent<Button>();
            if (runeButton == null)
            {
                runeButton = rune_Button.GetComponentInParent<Button>();
            }
        }
    }

    void HandleHeroButtonClicked()
    {
        owner?.OpenHeroUI();
    }

    void HandleRuneButtonClicked()
    {
        owner?.OpenRuneUI();
    }

    void SetButtonSprite(Image targetImage, bool isActive)
    {
        Sprite sprite = GetButtonSprite(isActive);
        if (targetImage != null && sprite != null)
        {
            targetImage.sprite = sprite;
        }
    }

    Sprite GetButtonSprite(bool isActive)
    {
        if (button_ActiveSprite == null || button_ActiveSprite.Length == 0)
        {
            return null;
        }

        int index = isActive ? 1 : 0;
        if (index >= button_ActiveSprite.Length)
        {
            return null;
        }

        return button_ActiveSprite[index];
    }
}
