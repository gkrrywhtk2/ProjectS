using UnityEngine;

public class GameManager : MonoBehaviour
{
    const int TargetFrameRate = 120;

    void Start()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFrameRate;
    }
}
