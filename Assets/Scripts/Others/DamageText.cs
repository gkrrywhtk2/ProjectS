using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public class DamageText : MonoBehaviour
{
    [SerializeField] private TMP_Text value_Text;
    [SerializeField] private Animator anim;
    [SerializeField] private Color criColor;

    static readonly int LeftHash = Animator.StringToHash("Left");
    static readonly int RightHash = Animator.StringToHash("Right");
    private Color defaultColor = Color.white;
    readonly char[] numberBuffer = new char[DamageNumberFormatter.BufferSize];
    bool componentsCached;

    internal DamageTextPooling OwnerPool { get; private set; }
    internal int PoolIndex { get; private set; }
    internal GameObject PoolRoot { get; private set; }
    internal bool IsAvailable { get; set; }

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
            DamageNumberFormatter.SetValue(value_Text, Mathf.RoundToInt(value), numberBuffer);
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

    void OnDisable()
    {
        OwnerPool?.Release(this);
    }

    internal void ConfigurePool(DamageTextPooling owner, int index, GameObject root)
    {
        OwnerPool = owner;
        PoolIndex = index;
        PoolRoot = root;
        CacheComponents();
    }

    public void ReturnToPool()
    {
        if (OwnerPool != null) OwnerPool.Release(this);
        else if (PoolRoot != null) PoolRoot.SetActive(false);
        else (transform.parent != null ? transform.parent.gameObject : gameObject).SetActive(false);
    }

    void CacheComponents()
    {
        if (componentsCached) return;
        if (value_Text == null)
        {
            value_Text = GetComponentInChildren<TMP_Text>(true);
        }

        if (anim == null)
        {
            anim = GetComponent<Animator>();
        }
        if (value_Text != null) defaultColor = value_Text.color;
        componentsCached = true;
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
