using UnityEngine;

public class ResultRewardAnimationEventRelay : MonoBehaviour
{
    [SerializeField] private ResultManager resultManager;

    private void Awake()
    {
        CacheReferences();
    }

    public void ShowRewardFramesFromAnimationEvent()
    {
        CacheReferences();

        if (resultManager == null)
        {
            Debug.LogWarning("[ResultRewardAnimationEventRelay] ResultManager reference is missing.", this);
            return;
        }

        resultManager.ShowRewardFramesFromAnimationEvent();
    }
    public void ShowRewardTextObject()
    {
        resultManager.ShowRewardText();
    }

    private void CacheReferences()
    {
        if (resultManager != null)
        {
            return;
        }

        resultManager = GetComponentInParent<ResultManager>(true);

        if (resultManager == null)
        {
            resultManager = FindFirstObjectByType<ResultManager>();
        }
    }
}
