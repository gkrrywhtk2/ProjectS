using UnityEngine;

public class GameManager : MonoBehaviour
{
    const int TargetFrameRate = 60;

    void Start()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFrameRate;
    }
}
