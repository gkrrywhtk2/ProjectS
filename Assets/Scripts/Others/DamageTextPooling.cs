using System.Collections.Generic;
using UnityEngine;

public class DamageTextPooling : MonoBehaviour
{
    public static DamageTextPooling instance { get; private set; }

    public GameObject[] prefabs;
    Queue<DamageText>[] available;
    Transform inactiveRoot;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        int count = prefabs != null ? prefabs.Length : 0;
        available = new Queue<DamageText>[count];
        for (int i = 0; i < count; i++) available[i] = new Queue<DamageText>();
    }

    // Retained for callers that bind their own value after acquiring an object.
    public GameObject Get(int index)
    {
        DamageText text = Rent(index);
        if (text == null) return null;
        text.PoolRoot.SetActive(true);
        return text.PoolRoot;
    }

    public DamageText Spawn(int index, Vector3 position, float value, bool isCritical = false)
    {
        DamageText text = Rent(index);
        if (text == null) return null;
        text.PoolRoot.transform.position = position;
        text.PoolRoot.SetActive(true);
        text.InitText(value, isCritical);
        return text;
    }

    internal void Release(DamageText text)
    {
        if (text == null || text.OwnerPool != this || text.IsAvailable || available == null || text.PoolRoot == null) return;
        text.IsAvailable = true;
        text.PoolRoot.SetActive(false);
        available[text.PoolIndex].Enqueue(text);
    }

    DamageText Rent(int index)
    {
        if (available == null || index < 0 || index >= available.Length || prefabs[index] == null) return null;
        DamageText text = null;
        while (available[index].Count > 0 && text == null) text = available[index].Dequeue();
        if (text == null) text = Create(index);
        if (text != null) text.IsAvailable = false;
        return text;
    }

    DamageText Create(int index)
    {
        if (inactiveRoot == null)
        {
            var storage = new GameObject("Inactive Damage Text Creation");
            storage.SetActive(false);
            storage.transform.SetParent(transform, false);
            inactiveRoot = storage.transform;
        }
        // Bind pool ownership before the first activation, including active prefabs.
        GameObject root = Instantiate(prefabs[index], inactiveRoot);
        root.SetActive(false);
        DamageText text = root.GetComponentInChildren<DamageText>(true);
        if (text == null)
        {
            Debug.LogError("[DamageTextPooling] Damage prefab is missing DamageText.", this);
            Destroy(root);
            return null;
        }
        text.ConfigurePool(this, index, root);
        root.transform.SetParent(transform, false);
        return text;
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
