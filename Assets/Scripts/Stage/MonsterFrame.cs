using UnityEngine;
using UnityEngine.UI;

public class MonsterFrame : MonoBehaviour
{
    public Image monsterIcon;
    [SerializeField] private Button button;
    [SerializeField] private MonsterPopupUI monsterPopupUI;

    MonsterData currentMonsterData;

    private void Awake()
    {
        BindButton();
    }

    private void OnEnable()
    {
        BindButton();
    }

    public void Refresh(MonsterData monsterData)
    {
        currentMonsterData = monsterData;
        if (monsterIcon == null)
        {
            return;
        }

        Sprite icon = monsterData != null ? monsterData.ProfileImage : null;
        monsterIcon.sprite = icon;
        monsterIcon.enabled = icon != null;
        monsterIcon.preserveAspect = true;
        if (icon != null)
        {
            monsterIcon.SetNativeSize();
        }
    }

    public void OpenMonsterPopup()
    {
        if (currentMonsterData == null)
        {
            Debug.LogWarning("[MonsterFrame] MonsterData is missing.", this);
            return;
        }

        CacheMonsterPopupUI();
        if (monsterPopupUI == null)
        {
            Debug.LogWarning("[MonsterFrame] MonsterPopupUI reference is missing.", this);
            return;
        }

        monsterPopupUI.Open(currentMonsterData);
    }

    public void SetEmpty()
    {
        currentMonsterData = null;
        if (monsterIcon == null)
        {
            return;
        }

        monsterIcon.sprite = null;
        monsterIcon.enabled = false;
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

        button.onClick.RemoveListener(OpenMonsterPopup);
        button.onClick.AddListener(OpenMonsterPopup);
    }

    void CacheMonsterPopupUI()
    {
        if (monsterPopupUI != null)
        {
            return;
        }

        monsterPopupUI = FindFirstObjectByType<MonsterPopupUI>(FindObjectsInactive.Include);
    }
}
