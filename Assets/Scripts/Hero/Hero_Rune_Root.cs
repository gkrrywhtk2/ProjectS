using UnityEngine;

public class Hero_Rune_Root : MonoBehaviour
{
    public HeroMenuBar_Root heroMenuBar_Root;
    public GameObject heroUI_Root;
    public GameObject RuneUI_Root;

    void Awake()
    {
        InitializeMenuBar();
    }

    void OnEnable()
    {
        InitializeMenuBar();
        OpenHeroUI();
    }

    public void OpenHeroUI()
    {
        SetPage(true);
    }

    public void OpenRuneUI()
    {
        SetPage(false);
    }

    void SetPage(bool showHeroUI)
    {
        if (heroUI_Root != null)
        {
            heroUI_Root.SetActive(showHeroUI);
        }

        if (RuneUI_Root != null)
        {
            RuneUI_Root.SetActive(!showHeroUI);
        }

        if (heroMenuBar_Root != null)
        {
            heroMenuBar_Root.Refresh(showHeroUI);
        }
    }

    void InitializeMenuBar()
    {
        if (heroMenuBar_Root != null)
        {
            heroMenuBar_Root.Initialize(this);
        }
    }
}
