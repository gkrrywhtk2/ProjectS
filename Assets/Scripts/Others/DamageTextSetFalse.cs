using UnityEngine;

public class DamageTextSetFalse : MonoBehaviour
{
    DamageText damageText;

    void Awake() => damageText = GetComponent<DamageText>();

    public void SetFalse()
    {
        if (damageText != null)
        {
            damageText.ReturnToPool();
            return;
        }
        Transform parent = transform.parent;
        GameObject target = parent != null ? parent.gameObject : gameObject;
        target.SetActive(false);
    }
}
