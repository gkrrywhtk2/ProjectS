using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class BottomFlushMenuControl : MonoBehaviour
{
    private const int HomeBasicTabIndex = 2;
    private const int ContentsTabIndex = 3;
    private const int ShopTabIndex = 4;
    private const float DefaultTopBarPosY = 0f;
    private const float ShopTopBarPosY = 100f;

    [SerializeField] private GameObject[] normalIcons;
    [SerializeField] private GameObject[] focusIcons;
    [SerializeField] private GameObject[] contentRoots;
    [SerializeField] private RectTransform topBar;
    [SerializeField] private int defaultFocusIndex = 2;
    public GameObject energeTopBar;

    [Header("Shop Currency Shortcut")]
    [SerializeField] private ScrollRect shopScrollRect;
    [SerializeField, Min(0f)] private float shopScrollDuration = 0.55f;
    private Coroutine shopScrollRoutine;

    [Header("Contents Lock")]
    [SerializeField] private Image contentsIcon;
    [SerializeField] private Sprite contentsLockedSprite;
    UserProfileManager profile;
    Sprite contentsUnlockedSprite;
    Vector2 contentsIconSize;
    Vector2 contentsIconPosition;
    bool contentsIconPreserveAspect;

    private int currentFocusedIndex = -1;

    public bool IsShopCurrencyShortcut { get; private set; }
    public int CurrentFocusedIndex => currentFocusedIndex;
    public event System.Action<int> FocusedIndexChanged;

    private void Awake()
    {
        if (contentsIcon != null)
        {
            contentsUnlockedSprite = contentsIcon.sprite;
            contentsIconSize = contentsIcon.rectTransform.sizeDelta;
            contentsIconPosition = contentsIcon.rectTransform.anchoredPosition;
            contentsIconPreserveAspect = contentsIcon.preserveAspect;
        }
        BindNormalIconClicks();
    }

    private void OnEnable()
    {
        profile = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        if (profile != null) profile.ProfileChanged += HandleProfileChanged;
        RefreshContentsLock();
    }

    private void OnDisable()
    {
        CancelShopScroll();
        if (profile != null) profile.ProfileChanged -= HandleProfileChanged;
    }

    void HandleProfileChanged(UserProfileData _) => RefreshContentsLock();

    void RefreshContentsLock()
    {
        bool locked = !PlayerContentGate.CanAccessContents();
        if (contentsIcon != null && contentsLockedSprite != null)
        {
            contentsIcon.sprite = locked ? contentsLockedSprite : contentsUnlockedSprite;
            contentsIcon.preserveAspect = locked || contentsIconPreserveAspect;
            contentsIcon.rectTransform.sizeDelta = locked ? new Vector2(96f, 96f) : contentsIconSize;
            contentsIcon.rectTransform.anchoredPosition = contentsIconPosition;
        }
        if (locked && currentFocusedIndex == ContentsTabIndex) RefreshIconState(HomeBasicTabIndex);
    }

    private void Start()
    {
        if (defaultFocusIndex >= 0)
        {
            FocusIcon(defaultFocusIndex == ContentsTabIndex && !PlayerContentGate.CanAccessContents()
                ? HomeBasicTabIndex : defaultFocusIndex);
            return;
        }

        RefreshIconState(-1);
    }

    private void BindNormalIconClicks()
    {
        if (normalIcons == null)
        {
            return;
        }

        for (int i = 0; i < normalIcons.Length; i++)
        {
            if (normalIcons[i] == null)
            {
                continue;
            }

            if (normalIcons[i].TryGetComponent<Button>(out Button button))
            {
                // Main already wires these buttons in the Inspector. Avoid a
                // second callback (and two lock toasts) for the same click.
                bool alreadyBound = false;
                for (int listener = 0; listener < button.onClick.GetPersistentEventCount(); listener++)
                    if (button.onClick.GetPersistentTarget(listener) == this
                        && button.onClick.GetPersistentMethodName(listener) == nameof(FocusIcon)
                        && button.onClick.GetPersistentListenerState(listener) != UnityEngine.Events.UnityEventCallState.Off)
                        alreadyBound = true;
                if (alreadyBound) continue;
                int capturedIndex = i;
                button.onClick.AddListener(() => FocusIcon(capturedIndex));
            }
        }
    }

    public void FocusIcon(int index)
    {
        if (CombatSessionContext.SuppressLobbyPresentation) return;
        int tabCount = GetTabCount();

        if (index < 0 || index >= tabCount)
        {
            Debug.LogWarning($"BottomFlushMenuControl: invalid focus icon index {index}.", this);
            return;
        }

        if (index == ContentsTabIndex && !PlayerContentGate.CanAccessContents())
        {
            ToastMessage.Instance?.ShowPlayerLevelLocked(PlayerContentAccess.ContentsRequiredLevel);
            return;
        }

        IsShopCurrencyShortcut = false;
        RefreshIconState(index);
    }

    public void OpenShopAndScrollToBottom()
    {
        FocusIcon(ShopTabIndex);
        IsShopCurrencyShortcut = true;
        shopScrollRect?.GetComponent<RewardScrollFocus>()?.Cancel();
        CancelShopScroll();
        if (currentFocusedIndex != ShopTabIndex || !isActiveAndEnabled
            || shopScrollRect == null || !shopScrollRect.isActiveAndEnabled
            || shopScrollRect.content == null)
        {
            return;
        }

        shopScrollRect.StopMovement();
        shopScrollRoutine = StartCoroutine(ScrollShopToBottom());
    }

    private IEnumerator ScrollShopToBottom()
    {
        // Let the newly opened shop populate its cards and finish its layout first.
        yield return null;
        if (shopScrollRect == null || !shopScrollRect.isActiveAndEnabled
            || shopScrollRect.content == null)
        {
            shopScrollRoutine = null;
            yield break;
        }

        Canvas.ForceUpdateCanvases();
        float startPosition = Mathf.Clamp01(shopScrollRect.verticalNormalizedPosition);
        float elapsed = 0f;
        while (elapsed < shopScrollDuration)
        {
            if (shopScrollRect == null || !shopScrollRect.isActiveAndEnabled)
            {
                shopScrollRoutine = null;
                yield break;
            }

            elapsed += Time.unscaledDeltaTime;
            shopScrollRect.StopMovement();
            shopScrollRect.verticalNormalizedPosition =
                Mathf.SmoothStep(startPosition, 0f, elapsed / shopScrollDuration);
            yield return null;
        }

        if (shopScrollRect != null && shopScrollRect.isActiveAndEnabled)
        {
            shopScrollRect.StopMovement();
            shopScrollRect.verticalNormalizedPosition = 0f;
        }
        shopScrollRoutine = null;
    }

    private void CancelShopScroll()
    {
        if (shopScrollRoutine == null)
        {
            return;
        }

        StopCoroutine(shopScrollRoutine);
        shopScrollRoutine = null;
        if (shopScrollRect != null) shopScrollRect.StopMovement();
    }

    private void RefreshIconState(int focusedIndex)
    {
        if (focusedIndex != ShopTabIndex) CancelShopScroll();
        int normalCount = normalIcons != null ? normalIcons.Length : 0;
        int focusCount = focusIcons != null ? focusIcons.Length : 0;
        int contentCount = contentRoots != null ? contentRoots.Length : 0;
        int iconCount = GetTabCount();
        bool focusChanged = currentFocusedIndex != focusedIndex;
        currentFocusedIndex = focusedIndex;

        for (int i = 0; i < iconCount; i++)
        {
            if (i < focusCount && focusIcons[i] != null)
            {
                focusIcons[i].SetActive(i == focusedIndex);
            }

            if (i < normalCount && normalIcons[i] != null)
            {
                normalIcons[i].SetActive(i != focusedIndex);
            }

            if (i < contentCount && contentRoots[i] != null)
            {
                contentRoots[i].SetActive(i == focusedIndex);
            }
        }

        RefreshTopBarPosition(focusedIndex);
        RefreshEnergeTopBar(focusedIndex);
        if (focusChanged)
        {
            FocusedIndexChanged?.Invoke(focusedIndex);
        }
    }

    private void RefreshTopBarPosition(int focusedIndex)
    {
        if (topBar == null)
        {
            return;
        }

        Vector2 anchoredPosition = topBar.anchoredPosition;
        anchoredPosition.y = focusedIndex == ShopTabIndex ? ShopTopBarPosY : DefaultTopBarPosY;
        topBar.anchoredPosition = anchoredPosition;
    }

    private void RefreshEnergeTopBar(int focusedIndex)
    {
        if (energeTopBar != null)
        {
            energeTopBar.SetActive(focusedIndex == HomeBasicTabIndex);
        }
    }

    private int GetTabCount()
    {
        int normalCount = normalIcons != null ? normalIcons.Length : 0;
        int focusCount = focusIcons != null ? focusIcons.Length : 0;
        int contentCount = contentRoots != null ? contentRoots.Length : 0;
        return Mathf.Max(normalCount, focusCount, contentCount);
    }
}
