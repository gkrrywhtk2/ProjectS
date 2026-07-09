using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

public class ShopBoxManager : MonoBehaviour
{
    public RawImage boxAnim;
    public VideoPlayer boxVideoPlayer;
    public GameObject tapitnow;
    public GameObject rewardPage;

    private bool waitingForFirstFrame;
    private Coroutine hideTapItNowCoroutine;

    private void Awake()
    {
        if (boxAnim != null)
        {
            boxAnim.gameObject.SetActive(false);
        }

        if (boxVideoPlayer != null)
        {
            boxVideoPlayer.playOnAwake = false;
            boxVideoPlayer.isLooping = false;
            boxVideoPlayer.waitForFirstFrame = true;
            boxVideoPlayer.sendFrameReadyEvents = false;
        }
    }

    private void OnEnable()
    {
        if (boxVideoPlayer != null)
        {
            boxVideoPlayer.prepareCompleted += OnBoxVideoPrepared;
            boxVideoPlayer.frameReady += OnBoxVideoFrameReady;
            boxVideoPlayer.loopPointReached += OnBoxVideoFinished;
        }
    }

    private void OnDisable()
    {
        if (boxVideoPlayer != null)
        {
            boxVideoPlayer.prepareCompleted -= OnBoxVideoPrepared;
            boxVideoPlayer.frameReady -= OnBoxVideoFrameReady;
            boxVideoPlayer.loopPointReached -= OnBoxVideoFinished;
            boxVideoPlayer.sendFrameReadyEvents = false;
        }

        waitingForFirstFrame = false;
        StopHideTapItNowDelay();
    }

    public void PlayBoxAnim()
    {
        rewardPage.gameObject.SetActive(true);

        if (boxAnim != null)
        {
            boxAnim.gameObject.SetActive(false);
        }

        StopHideTapItNowDelay();

        if (boxVideoPlayer == null)
        {
            return;
        }

        if (boxVideoPlayer.targetTexture == null && boxAnim != null)
        {
            boxVideoPlayer.targetTexture = boxAnim.texture as RenderTexture;
        }

        waitingForFirstFrame = true;
        boxVideoPlayer.sendFrameReadyEvents = true;
        boxVideoPlayer.Stop();
        boxVideoPlayer.time = 0;
        boxVideoPlayer.frame = 0;
        boxVideoPlayer.Prepare();
    }

    public void ShowTapItnow()
    {
        //구매 버튼을 눌러 구매 가능하다면
         tapitnow.gameObject.SetActive(true);
    }

    private void OnBoxVideoPrepared(VideoPlayer source)
    {
        if (!waitingForFirstFrame)
        {
            return;
        }

        source.time = 0;
        source.frame = 0;
        source.Play();
    }

    private void OnBoxVideoFrameReady(VideoPlayer source, long frameIdx)
    {
        if (!waitingForFirstFrame)
        {
            return;
        }

        waitingForFirstFrame = false;
        source.sendFrameReadyEvents = false;

        if (boxAnim != null)
        {
            boxAnim.gameObject.SetActive(true);
        }

        hideTapItNowCoroutine = StartCoroutine(HideTapItNowAfterFrames(10));
    }

    private void OnBoxVideoFinished(VideoPlayer source)
    {
        waitingForFirstFrame = false;
        source.sendFrameReadyEvents = false;
        source.Stop();

        if (boxAnim != null)
        {
            boxAnim.gameObject.SetActive(false);
        }
    }

    private IEnumerator HideTapItNowAfterFrames(int frameCount)
    {
        for (int i = 0; i < frameCount; i++)
        {
            yield return new WaitForEndOfFrame();
        }

        if (tapitnow != null)
        {
            tapitnow.gameObject.SetActive(false);
        }

        hideTapItNowCoroutine = null;
    }

    private void StopHideTapItNowDelay()
    {
        if (hideTapItNowCoroutine == null)
        {
            return;
        }

        StopCoroutine(hideTapItNowCoroutine);
        hideTapItNowCoroutine = null;
    }
}
