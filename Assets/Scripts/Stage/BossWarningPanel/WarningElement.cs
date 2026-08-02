using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class WarningElement : MonoBehaviour
{
    public Image bg;
    public Image deco;
    public TMP_Text text;
    [Range(0f, 1f)] public float bgAlpha = 1f;
    [Range(0f, 1f)] public float decoAlpha = 1f;

    public float BgOriginalHeight { get; set; }
    public bool HasBgOriginalHeight { get; set; }

    private void Awake()
    {
        ApplyImageAlphas();
    }

    private void OnValidate()
    {
        ApplyImageAlphas();
    }

    public void ApplyImageAlphas()
    {
        ApplyAlpha(bg, bgAlpha);
        ApplyAlpha(deco, decoAlpha);
    }

    private static void ApplyAlpha(Image image, float alpha)
    {
        if (image == null)
        {
            return;
        }

        Color color = image.color;
        color.a = Mathf.Clamp01(alpha);
        image.color = color;
    }
}
