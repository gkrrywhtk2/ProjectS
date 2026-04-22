using TMPro;
using UnityEngine;

public class DamageText : MonoBehaviour
{
    [SerializeField] private TMP_Text value_Text;
    [SerializeField] private Animator anim;
    [SerializeField] private Color criColor;

    static readonly int LeftHash = Animator.StringToHash("Left");
    static readonly int RightHash = Animator.StringToHash("Right");
    private Color defaultColor = Color.white;

    void Awake()
    {
        CacheComponents();
    }

    public void InitText(float value, bool isCritical = false)
    {
        CacheComponents();
        ResetAnimationState();
        RandomAnim();
        if (value_Text != null)
        {
            value_Text.text = Mathf.RoundToInt(value).ToString();
            value_Text.color = isCritical ? criColor : defaultColor;
        }
    }

    void RandomAnim()
    {
        if (anim == null)
        {
            return;
        }

        bool goLeft = Random.Range(0, 2) == 0;
        anim.SetBool(LeftHash, goLeft);
        anim.SetBool(RightHash, !goLeft);
    }

    void OnEnable()
    {
        CacheComponents();
        ResetAnimationState();

        if (value_Text != null)
        {
            value_Text.text = string.Empty;
            value_Text.color = defaultColor;
        }
    }

    void CacheComponents()
    {
        if (value_Text == null)
        {
            value_Text = GetComponentInChildren<TMP_Text>(true);
            if (value_Text != null)
            {
                defaultColor = value_Text.color;
            }
        }

        if (anim == null)
        {
            anim = GetComponent<Animator>();
        }
    }

    void ResetAnimationState()
    {
        if (anim == null)
        {
            return;
        }

        anim.Rebind();
        anim.Update(0f);
        anim.SetBool(LeftHash, false);
        anim.SetBool(RightHash, false);
    }
}
