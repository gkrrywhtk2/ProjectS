using System;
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
    public event Action VisibilityChanged;

    void OnEnable() => VisibilityChanged?.Invoke();
    void OnDisable() => VisibilityChanged?.Invoke();

    private static readonly Color[] StageRewardBlue =
    {
        new Color(0.035f, 0.259f, 0.682f, 1f),
        new Color(0.165f, 0.753f, 1f, 1f),
        new Color(0.063f, 0.451f, 0.894f, 1f),
        new Color(0.047f, 0.624f, 1f, 1f),
        new Color(0.016f, 0.204f, 0.514f, 1f)
    };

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

    public void ApplyStageReward()
    {
        ApplyColors(StageRewardBlue);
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
