using UnityEngine;

public class GameManager : MonoBehaviour
{
    const int TargetFrameRate = 60;

    [SerializeField] private GameObject dailyBonus7Day;

    void Start()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFrameRate;
    }

    public void OpenDailyBonus7Day()
    {
        if (dailyBonus7Day != null)
        {
            dailyBonus7Day.SetActive(true);
        }
    }
}
