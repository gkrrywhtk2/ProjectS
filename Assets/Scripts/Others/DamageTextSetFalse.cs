using UnityEngine;

public class DamageTextSetFalse : MonoBehaviour
{
    public void SetFalse()
    {
        Transform parent = transform.parent;
        GameObject target = parent != null ? parent.gameObject : gameObject;
        target.SetActive(false);
    }
}
