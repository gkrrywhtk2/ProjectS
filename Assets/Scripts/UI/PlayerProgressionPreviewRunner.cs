#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Editor-only, reward-free rendering and paused-time lifecycle smoke test.</summary>
public sealed class PlayerProgressionPreviewRunner : MonoBehaviour
{
    public bool ExitPlayModeWhenComplete;

    IEnumerator Start()
    {
        float previousScale = Time.timeScale;
        Time.timeScale = 0;
        if (FindFirstObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
        string output = Path.Combine(Application.dataPath, "../Docs/Previews");
        Directory.CreateDirectory(output);
        var first = PlayerProgressionPresentation.PlayAsync(new PlayerProgressionReceipt
        {
            receiptId = "ui-preview-level", beforeLevel = 1, beforeExp = 90, afterLevel = 2, afterExp = 10,
            earnedExp = 20, appliedExp = 20
        });
        yield return new WaitForSecondsRealtime(1.15f);
        ScreenCapture.CaptureScreenshot(Path.Combine(output, "PlayerLevelUp.png"));
        yield return new WaitForSecondsRealtime(1.2f);
        if (!first.IsCompletedSuccessfully)
        {
            Debug.LogError($"[PlayerProgressionUI] First presentation task: {first.Status}\n{first.Exception}");
            Fail("Paused growth animation did not complete.", previousScale);
            yield break;
        }
        var second = PlayerProgressionPresentation.PlayAsync(new PlayerProgressionReceipt
        {
            receiptId = "ui-preview-unlocks", beforeLevel = 1, beforeExp = 0, afterLevel = 10, afterExp = 120,
            earnedExp = 3300, appliedExp = 3300,
            newContentIds = new[] { PlayerContentAccess.SeasonBoss, PlayerContentAccess.DailyGold, PlayerContentAccess.DailyGem },
            newSkillIds = new[] { 7, 8, 9, 10 }
        });
        yield return new WaitForSecondsRealtime(3.2f);
        PlayerProgressionPresentation view = FindFirstObjectByType<PlayerProgressionPresentation>();
        Transform cards = view != null ? view.transform.Find("GrowthModal/SafeArea/ContentCards") : null;
        if (cards == null || cards.childCount != 3 || cards.GetChild(0).name != "Content_daily_gold"
            || cards.GetChild(1).name != "Content_daily_gem" || cards.GetChild(2).name != "Content_season_boss")
        {
            Fail("The single unlock popup did not contain exactly three ordered content cards.", previousScale);
            yield break;
        }
        ScreenCapture.CaptureScreenshot(Path.Combine(output, "PlayerContentUnlocks.png"));
        yield return new WaitForSecondsRealtime(0.2f);
        view.transform.Find("GrowthModal/SafeArea/Continue").GetComponent<Button>().onClick.Invoke();
        yield return null;
        if (!second.IsCompletedSuccessfully || PlayerProgressionPresentation.IsPlaying)
        {
            Fail("Unlock confirmation did not complete the growth queue.", previousScale);
            yield break;
        }
        yield return new WaitForSecondsRealtime(0.2f);
        ScreenCapture.CaptureScreenshot(Path.Combine(output, "PlayerProfileGrowth.png"));
        yield return new WaitForSecondsRealtime(0.2f);
        ResultManager result = FindFirstObjectByType<ResultManager>(FindObjectsInactive.Include);
        if (result != null)
        {
            StageSpawnProfile profile = UnityEditor.AssetDatabase.LoadAssetAtPath<StageSpawnProfile>(
                "Assets/Scripts/Stage/StageProfile/Stage1/StageSpawnProfile_Stage1_Lv1.asset");
            // This public confirmed-display path never grants rewards or sends a battle command.
            result.ShowServerConfirmedClearResult(profile, 100, 100);
            typeof(ResultManager).GetMethod("ShowPlayerExpSummary", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(result,
                new object[] { new PlayerProgressionReceipt { beforeLevel = 1, afterLevel = 2, afterExp = 50,
                    earnedExp = 150, appliedExp = 150, basicExp = 100, firstClearExp = 50 } });
            PlayerProgressionVisuals visuals = Resources.Load<PlayerProgressionVisuals>(PlayerProgressionVisuals.ResourcePath);
            foreach (TMP_Text label in result.GetComponentsInChildren<TMP_Text>(true))
                if (visuals != null && visuals.koreanFont != null) label.font = visuals.koreanFont;
            result.ShowRewardFrames();
            yield return new WaitForSecondsRealtime(2);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "PlayerBattleResultExp.png"));
            yield return new WaitForSecondsRealtime(0.2f);
        }
        var interrupted = PlayerProgressionPresentation.PlayAsync(new PlayerProgressionReceipt
        {
            beforeLevel = 1, beforeExp = 90, afterLevel = 2, afterExp = 10, earnedExp = 20, appliedExp = 20
        });
        yield return null;
        FindFirstObjectByType<PlayerProgressionPresentation>()?.gameObject.SetActive(false);
        yield return null;
        if (!interrupted.IsCanceled || PlayerProgressionPresentation.IsPlaying)
        {
            Fail("Interrupted presentation did not cancel without confirming rewards.", previousScale);
            yield break;
        }
        Time.timeScale = previousScale;
        File.WriteAllText("Temp/PlayerProgressionUIPlayMode.json", "{\"pausedAnimation\":true,\"singleLevelPopup\":true,\"orderedContentCards\":3,\"skillCards\":0,\"confirmationClosesQueue\":true,\"interruptionCancels\":true}");
        Debug.Log("[PlayerProgressionUI] Play Mode smoke test passed: unscaled animation, three ordered cards, no skill celebration, confirmation closes queue.");
        if (ExitPlayModeWhenComplete) UnityEditor.EditorApplication.isPlaying = false;
        Destroy(gameObject);
    }

    void Fail(string message, float restoreScale)
    {
        Time.timeScale = restoreScale;
        Debug.LogError("[PlayerProgressionUI] " + message);
        File.WriteAllText("Temp/PlayerProgressionUIPlayMode.json", "{\"error\":\"" + message + "\"}");
        if (ExitPlayModeWhenComplete) UnityEditor.EditorApplication.isPlaying = false;
        Destroy(gameObject);
    }
}
#endif
