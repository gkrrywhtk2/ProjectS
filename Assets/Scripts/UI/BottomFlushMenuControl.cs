using UnityEngine;
using UnityEngine.UI;

public class BottomFlushMenuControl : MonoBehaviour
{
    private const int HomeBasicTabIndex = 2;
    private const int ShopTabIndex = 4;
    private const float DefaultTopBarPosY = 0f;
    private const float ShopTopBarPosY = 100f;

    [SerializeField] private GameObject[] normalIcons;
    [SerializeField] private GameObject[] focusIcons;
    [SerializeField] private GameObject[] contentRoots;
    [SerializeField] private RectTransform topBar;
    [SerializeField] private int defaultFocusIndex = 2;
    public GameObject energeTopBar;

    private int currentFocusedIndex = -1;

    public int CurrentFocusedIndex => currentFocusedIndex;
    public event System.Action<int> FocusedIndexChanged;

    private void Awake()
    {
        BindNormalIconClicks();
    }

    private void Start()
    {
        if (defaultFocusIndex >= 0)
        {
            FocusIcon(defaultFocusIndex);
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
                int capturedIndex = i;
                button.onClick.AddListener(() => FocusIcon(capturedIndex));
            }
        }
    }

    public void FocusIcon(int index)
    {
        int tabCount = GetTabCount();

        if (index < 0 || index >= tabCount)
        {
            Debug.LogWarning($"BottomFlushMenuControl: invalid focus icon index {index}.", this);
            return;
        }

        RefreshIconState(index);
    }

    private void RefreshIconState(int focusedIndex)
    {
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
