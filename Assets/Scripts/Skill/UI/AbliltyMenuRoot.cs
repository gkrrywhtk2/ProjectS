using UnityEngine;
using UnityEngine.UI;

public class AbliltyMenuRoot : MonoBehaviour
{
    public Image skill_Button;
    public Image box_Button;
    public Sprite[] button_ActiveSprite;//0 : 비활성화 된 페이지, 1 : 활성화 된 페이지
    public RectTransform skillView_Root;
    public RectTransform boxVies_Root;

    public Button skill_b;
    public Button box_b;
    [SerializeField] private BossContentController bossContentController;

    void OnEnable()
    {
        OpenSkillPage();
    }

    public void OpenSkillPage()
    {
        SetPage(true);
    }

    public void OpenBoxPage()
    {
        SetPage(false);
    }

    public void OpenBossPage()
    {
        bossContentController?.Open();
    }

    void SetPage(bool showSkillPage)
    {
        if (skillView_Root != null)
        {
            skillView_Root.gameObject.SetActive(showSkillPage);
        }

        if (boxVies_Root != null)
        {
            boxVies_Root.gameObject.SetActive(!showSkillPage);
        }

        RefreshButtonSprites(showSkillPage);
    }

    void RefreshButtonSprites(bool isSkillPageActive)
    {
        SetButtonSprite(skill_Button, isSkillPageActive);
        SetButtonSprite(box_Button, !isSkillPageActive);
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
