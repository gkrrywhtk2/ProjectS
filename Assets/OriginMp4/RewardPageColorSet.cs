using UnityEngine;
using UnityEngine.UI;

public class RewardPageColorSet : MonoBehaviour
{
    public Image background;
    public Image gradeinet_Top;
    public Image gradeient_Bottom;
    public Image middle__Bg;
    public Image middle_Bg_Gradient;
    public Color[] normals;
    public Color[] epics;

    private Image[] targets;

    public void Apply(ShopBoxGrade grade)
    {
        ApplyColors(grade == ShopBoxGrade.Epic ? epics : normals);
    }

    public void ApplyNormal()
    {
        ApplyColors(normals);
    }

    public void ApplyEpic()
    {
        ApplyColors(epics);
    }

    private void ApplyColors(Color[] colors)
    {
        if (colors == null)
        {
            return;
        }

        Image[] images = GetTargets();
        int count = Mathf.Min(images.Length, colors.Length);
        for (int i = 0; i < count; i++)
        {
            if (images[i] != null)
            {
                images[i].color = colors[i];
            }
        }
    }

    private Image[] GetTargets()
    {
        if (targets == null)
        {
            targets = new[]
            {
                background,
                gradeinet_Top,
                gradeient_Bottom,
                middle__Bg,
                middle_Bg_Gradient
            };
        }

        return targets;
    }
}
