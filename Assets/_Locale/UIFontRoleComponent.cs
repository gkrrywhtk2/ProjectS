using TMPro;
using UnityEngine;

[RequireComponent(typeof(TMP_Text))]
public class UIFontRoleComponent : MonoBehaviour
{
    public UIFontRole role = UIFontRole.Desc;

    private TMP_Text text;

    public TMP_Text Text => text != null ? text : text = GetComponent<TMP_Text>();

    private void Awake()
    {
        text = GetComponent<TMP_Text>();
    }
}
public enum UIFontRole
{
    Title,
    Desc
}
