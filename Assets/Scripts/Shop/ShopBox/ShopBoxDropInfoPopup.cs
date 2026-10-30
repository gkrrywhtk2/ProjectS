using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Authored popup shell and row template; only the data rows are cloned at runtime.</summary>
public sealed class ShopBoxDropInfoPopup : MonoBehaviour
{
    public ShopBoxManager boxManager;
    public RectTransform panel;
    public Image boxIcon;
    public Image normalBoxCardIcon;
    public Image epicBoxCardIcon;
    public TMP_Text title;
    public TMP_Text boxName;
    public TMP_Text description;
    public TMP_Text itemHeading;
    public TMP_Text probabilityHeading;
    public TMP_Text note;
    public TMP_Text emptyMessage;
    public ScrollRect scrollRect;
    public ShopBoxDropInfoRow rowTemplate;
    public Button closeButton;

    [SerializeField] ShopBoxGrade selectedGrade;
    readonly List<ShopBoxDropProbability> probabilities = new();
    readonly List<ShopBoxDropInfoRow> rows = new();
    float nextRefresh;
    GameObject previousSelection;

    public ShopBoxData CurrentBox => boxManager == null ? null
        : selectedGrade == ShopBoxGrade.Epic ? boxManager.epicBoxData : boxManager.normalBoxData;

    public void OpenNormal() => Open(ShopBoxGrade.Normal);
    public void OpenEpic() => Open(ShopBoxGrade.Epic);

    void Open(ShopBoxGrade grade)
    {
        selectedGrade = grade;
        if (!gameObject.activeSelf && EventSystem.current != null)
            previousSelection = EventSystem.current.currentSelectedGameObject;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        Refresh();
        scrollRect.StopMovement();
        scrollRect.verticalNormalizedPosition = 1;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(closeButton.gameObject);
    }

    public void Close()
    {
        gameObject.SetActive(false);
        if (EventSystem.current != null && previousSelection != null && previousSelection.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(previousSelection);
        previousSelection = null;
    }

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        // A script reload resets the list while the existing scene clones may survive.
        if (rows.Count == 0 && scrollRect != null && scrollRect.content != null)
            foreach (var row in scrollRect.content.GetComponentsInChildren<ShopBoxDropInfoRow>(true))
                if (row != rowTemplate) rows.Add(row);
        Refresh();
    }

    void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    void OnLocaleChanged(Locale _) => Refresh();

    void Update()
    {
        // Inspector edits, pool replacement, runtime edits and timeScale=0 are all supported.
        // No polling or row creation occurs while the popup is closed.
        if (Time.unscaledTime >= nextRefresh) Refresh();
#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true) Close();
#else
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
#endif
    }

    public void Refresh()
    {
        if (rowTemplate == null || boxManager == null) return;
        nextRefresh = Time.unscaledTime + .25f;
        ShopBoxData box = CurrentBox;
        title.text = ShopLocalization.Get("shop.drop_info.title", "획득 아이템 정보");
        boxName.text = box != null ? box.DisplayName : string.Empty;
        description.text = ShopLocalization.Get("shop.drop_info.description", "상자 1개당 보상 1종을 획득합니다.");
        itemHeading.text = ShopLocalization.Get("shop.drop_info.item", "아이템 / 획득 수량");
        probabilityHeading.text = ShopLocalization.Get("shop.drop_info.probability", "획득 확률");
        note.text = ShopLocalization.Get("shop.drop_info.note", "상자 1개 기준 · 각 상자는 독립 추첨\n표시 확률은 반올림되어 합계가 100%와 다를 수 있습니다.");
        emptyMessage.text = ShopLocalization.Get("shop.drop_info.empty", "현재 획득 가능한 아이템이 없습니다.");
        Image cardIcon = selectedGrade == ShopBoxGrade.Epic ? epicBoxCardIcon : normalBoxCardIcon;
        boxIcon.sprite = box == null ? null : box.Icon != null ? box.Icon : cardIcon != null ? cardIcon.sprite : null;
        boxIcon.enabled = boxIcon.sprite != null;
        ShopBoxDropProbability.Collect(box != null ? box.DropPool : null, probabilities);
        emptyMessage.gameObject.SetActive(probabilities.Count == 0);

        for (int i = 0; i < probabilities.Count; i++)
        {
            if (i >= rows.Count)
            {
                var row = Instantiate(rowTemplate, scrollRect.content);
                row.name = "DropRow";
                rows.Add(row);
            }
            rows[i].gameObject.SetActive(true);
            rows[i].Bind(probabilities[i]);
        }
        for (int i = probabilities.Count; i < rows.Count; i++) rows[i].gameObject.SetActive(false);

        // Keep the authored layout proportions on small or landscape viewports.
        if (panel != null && transform is RectTransform root)
        {
            float fit = Mathf.Min(1f, (root.rect.width - 64f) / panel.sizeDelta.x,
                (root.rect.height - 160f) / (panel.sizeDelta.y + 80f));
            panel.localScale = Vector3.one * Mathf.Max(.1f, fit);
        }
    }
}
