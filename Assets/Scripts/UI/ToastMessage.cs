using UnityEngine;

public enum ToastMessageMenu
{
    ComingSoon = 0,
    NotEnoughCurrency = 1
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
        Show(ToastMessageMenu.ComingSoon);
    }

    public void ShowNotEnoughCurrency()
    {
        Show(ToastMessageMenu.NotEnoughCurrency);
    }

    public void ShowNotEnoughGem()
    {
        ShowNotEnoughCurrency();
    }

    public void Show(ToastMessageMenu menu)
    {
        lastMenu = menu;
        CacheReferences();

        gameObject.SetActive(true);

        if (toastMessage == null)
        {
            return;
        }

        toastMessage.Refresh(menu);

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
