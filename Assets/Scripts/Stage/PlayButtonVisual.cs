using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayButtonVisual : MonoBehaviour
{
    public TMP_Text start;
    public Image lock_;

    public void Refresh(bool canPlay)
    {
        if (start != null)
        {
            start.gameObject.SetActive(canPlay);
        }

        if (lock_ != null)
        {
            lock_.gameObject.SetActive(!canPlay);
        }
    }
}
