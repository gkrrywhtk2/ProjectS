using UnityEngine;

public enum ToastMessageMenu
{
    ComingSoon = 0,
    NotEnoughCurrency = 1,
    StageLocked = 2,
    RuneEquipSlotFull = 3,
    DailyDungeonStageLocked = 4,
    SameName = 5,
    DailyLoginClaimFailed = 6,
    HeroNotOwned = 7,
    PlayerLevelLocked = 8,
    NotEnoughEnergy = 9,
    NotEnoughDungeonKey = 10,
    AdInDevelopment = 11,
    EnergyPurchaseLimit = 12,
    EnergyPurchaseSaveFailed = 13,
    EnergyPurchaseUnavailable = 14
}

public enum ToastMessageColorType
{
    Blue = 0,
    Red = 1,
    Green = 2,
    Yellow = 3
}

public class ToastMessage : MonoBehaviour
{
    static ToastMessage instance;

    public static ToastMessage Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindFirstObjectByType<ToastMessage>(FindObjectsInactive.Include);
                instance?.CacheReferences();
            }

            return instance;
        }
    }

    public TostMessages toastMessage;

    ToastMessageMenu lastMenu = ToastMessageMenu.ComingSoon;
    int stageLockedRequiredStageNumber = 1;
    int stageLockedRequiredStageLevel = 1;
    int dailyDungeonStageLockedRequiredLevel = 1;
    int playerLevelLockedRequiredLevel = 1;

    public int StageLockedRequiredStageNumber => stageLockedRequiredStageNumber;
    public int StageLockedRequiredStageLevel => stageLockedRequiredStageLevel;
    public int DailyDungeonStageLockedRequiredLevel => dailyDungeonStageLockedRequiredLevel;
    public int PlayerLevelLockedRequiredLevel => playerLevelLockedRequiredLevel;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning("[ToastMessage] Multiple ToastMessage instances found. Keeping the first instance.", this);
            return;
        }

        instance = this;
        CacheReferences();
    }

    void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    public void ShowComingSoon()
    {
        Show(ToastMessageMenu.ComingSoon, ToastMessageColorType.Blue);
    }

    public void ShowNotEnoughCurrency()
    {
        Show(ToastMessageMenu.NotEnoughCurrency, ToastMessageColorType.Red);
    }

    public void ShowNotEnoughEnergy()
    {
        Show(ToastMessageMenu.NotEnoughEnergy, ToastMessageColorType.Red);
    }

    public void ShowNotEnoughDungeonKey()
    {
        Show(ToastMessageMenu.NotEnoughDungeonKey, ToastMessageColorType.Red);
    }

    public void ShowNotEnoughGem()
    {
        ShowNotEnoughCurrency();
    }

    public void ShowSameName()
    {
        Show(ToastMessageMenu.SameName, ToastMessageColorType.Red);
    }

    public void ShowRuneEquipSlotFull()
    {
        Show(ToastMessageMenu.RuneEquipSlotFull, ToastMessageColorType.Red);
    }

    public void ShowHeroNotOwned()
    {
        Show(ToastMessageMenu.HeroNotOwned, ToastMessageColorType.Blue);
    }

    public void ShowPlayerLevelLocked(int requiredLevel)
    {
        playerLevelLockedRequiredLevel = Mathf.Max(1, requiredLevel);
        Show(ToastMessageMenu.PlayerLevelLocked, ToastMessageColorType.Blue);
    }

    public void ShowStageLocked(int requiredStageNumber, int requiredStageLevel)
    {
        ShowStageLocked(requiredStageNumber, requiredStageLevel, ToastMessageColorType.Blue);
    }

    public void ShowStageLocked(int requiredStageNumber, int requiredStageLevel, ToastMessageColorType colorType)
    {
        UiAudioFeedback.Denied();
        lastMenu = ToastMessageMenu.StageLocked;
        stageLockedRequiredStageNumber = Mathf.Max(1, requiredStageNumber);
        stageLockedRequiredStageLevel = Mathf.Max(1, requiredStageLevel);
        CacheReferences();

        gameObject.SetActive(true);

        if (toastMessage == null)
        {
            return;
        }

         toastMessage.Refresh(ToastMessageMenu.StageLocked, colorType);
        ShowToastObject();
    }

    public void ShowDailyDungeonStageLocked(int requiredLevel)
    {
        ShowDailyDungeonStageLocked(requiredLevel, ToastMessageColorType.Blue);
    }

    public void ShowDailyDungeonStageLocked(int requiredLevel, ToastMessageColorType colorType)
    {
        UiAudioFeedback.Denied();
        lastMenu = ToastMessageMenu.DailyDungeonStageLocked;
        dailyDungeonStageLockedRequiredLevel = Mathf.Max(1, requiredLevel);
        CacheReferences();

        gameObject.SetActive(true);

        if (toastMessage == null)
        {
            return;
        }

        toastMessage.Refresh(ToastMessageMenu.DailyDungeonStageLocked, colorType);
        ShowToastObject();
    }

    public void Show(ToastMessageMenu menu)
    {
        Show(menu, ToastMessageColorType.Blue);
    }

    public void Show(ToastMessageMenu menu, ToastMessageColorType colorType)
    {
        if (colorType == ToastMessageColorType.Red || menu == ToastMessageMenu.PlayerLevelLocked) UiAudioFeedback.Denied();
        lastMenu = menu;
        CacheReferences();

        gameObject.SetActive(true);

        if (toastMessage == null)
        {
            return;
        }

        toastMessage.Refresh(menu, colorType);
        ShowToastObject();
    }

    void ShowToastObject()
    {
        transform.SetAsLastSibling();
        if (toastMessage == null)
        {
            return;
        }

        if (!toastMessage.gameObject.activeSelf)
        {
            toastMessage.gameObject.SetActive(true);
        }

        Animator animator = toastMessage.GetComponent<Animator>();
        if (animator != null)
        {
            animator.Play(0, -1, 0f);
        }
    }

    public void Refresh()
    {
        toastMessage?.Refresh(lastMenu);
    }

    void CacheReferences()
    {
        if (toastMessage == null)
        {
            toastMessage = GetComponentInChildren<TostMessages>(true);
        }
    }
}
