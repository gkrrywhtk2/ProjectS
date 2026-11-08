using UnityEngine;
using UnityEngine.UI;

/// <summary>The original stage-entry silhouette motion, using only authored, reusable images.</summary>
[DisallowMultipleComponent]
public sealed class StageEntrySilhouetteView : MonoBehaviour
{
    [SerializeField] Image blackout;
    [SerializeField] Image silhouette;
    [SerializeField, Min(0f)] float coverSeconds = .7f;
    // The old reveal spent 20% fading its tip screen and 80% shrinking the silhouette.
    [SerializeField, Min(0f)] float revealSeconds = .56f;
    float coverScale;

    public float CoverSeconds => Mathf.Max(0f, coverSeconds);
    public float RevealSeconds => Mathf.Max(0f, revealSeconds);

    public void Prepare()
    {
        gameObject.SetActive(true);
        var rect = (RectTransform)transform;
        rect.ForceUpdateRectTransforms();
        Vector2 viewport = rect.rect.size;
        Vector2 fitted = silhouette.rectTransform.sizeDelta;
        coverScale = Mathf.Max(40f, Mathf.Max(viewport.x, viewport.y)
            / Mathf.Max(1f, Mathf.Min(fitted.x, fitted.y)) * 12f);
        silhouette.gameObject.SetActive(true);
        RenderCover(0f);
    }

    public void RenderCover(float progress)
    {
        SetSilhouetteScale(progress);
        blackout.color = new Color(0f, 0f, 0f,
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.76f, 1f, progress)));
    }

    public void Hold()
    {
        blackout.color = Color.black;
        silhouette.gameObject.SetActive(false);
    }

    public void BeginReveal()
    {
        silhouette.gameObject.SetActive(true);
        RenderReveal(0f);
    }

    public void RenderReveal(float progress)
    {
        SetSilhouetteScale(1f - progress);
        blackout.color = new Color(0f, 0f, 0f,
            1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / .22f)));
    }

    void SetSilhouetteScale(float progress)
    {
        float scale = progress <= 0f ? 0f
            : Mathf.Exp(Mathf.Lerp(Mathf.Log(.05f), Mathf.Log(coverScale), progress));
        silhouette.rectTransform.localScale = Vector3.one * scale;
    }

    public void Hide() => gameObject.SetActive(false);
}
