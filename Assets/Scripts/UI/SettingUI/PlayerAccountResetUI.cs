using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Only controls the two copies of ConfirmUI authored in Main; never constructs UI.</summary>
public sealed class PlayerAccountResetUI : MonoBehaviour
{
    [SerializeField] GameObject confirmRoot;
    [SerializeField] GameObject resultRoot;
    [SerializeField] TMP_Text confirmTitle;
    [SerializeField] TMP_Text confirmBody;
    [SerializeField] TMP_Text resultTitle;
    [SerializeField] TMP_Text resultBody;
    [SerializeField] TMP_Text[] resetButtonLabels;
    [SerializeField] Button[] resetButtons;
    [SerializeField] Button confirmButton;
    [SerializeField] Button cancelButton;
    [SerializeField] Button resultButton;
    [SerializeField] TMP_Text confirmButtonLabel;
    [SerializeField] TMP_Text cancelButtonLabel;
    [SerializeField] TMP_Text resultButtonLabel;
    bool submitting;
    bool completed;
    bool failed;
    bool reconnecting;
    float previousTimeScale;
    Task operation;
#if UNITY_INCLUDE_TESTS
    public Func<Task> ResetForTesting;
    public Action ReconnectForTesting;
    public Task OperationForTesting => operation;
#endif

    void Awake()
    {
        confirmRoot.SetActive(false); resultRoot.SetActive(false);
        RefreshText();
    }
    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += LocaleChanged;
        BackendSession.StateChanged += SessionChanged;
        RefreshAvailability();
    }
    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= LocaleChanged;
        BackendSession.StateChanged -= SessionChanged;
    }
    void SessionChanged(BackendSessionState _) => RefreshAvailability();
    public static bool IsSupported => BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.accountReset == true;
    void RefreshAvailability()
    {
        if (resetButtons == null) return;
        foreach (Button button in resetButtons)
            if (button != null) button.interactable = IsSupported && !submitting && !completed && !PlayerAccountReset.IsBlocking;
    }
    void LocaleChanged(Locale _) => RefreshText();

    public void OpenConfirmation()
    {
        if (submitting || completed || reconnecting) return;
#if UNITY_INCLUDE_TESTS
        if (ResetForTesting == null && !IsSupported) return;
#else
        if (!IsSupported) return;
#endif
        if (PlayerAccountReset.IsBlocking) { ShowResult(false); return; }
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0;
        failed = false;
        RefreshText();
        confirmRoot.SetActive(true);
    }

    public void CancelConfirmation()
    {
        if (submitting || PlayerAccountReset.IsBlocking) return;
        confirmRoot.SetActive(false);
        Time.timeScale = previousTimeScale;
    }

    public void ConfirmReset()
    {
        if (submitting || completed || reconnecting) return;
        operation = ResetAsync();
    }

    async Task ResetAsync()
    {
        submitting = true;
        Time.timeScale = 0;
        SetButtons(false);
        confirmRoot.SetActive(false); resultRoot.SetActive(false);
        bool success = false;
        try
        {
            using (PlayLoading.BeginBackendRequest())
            {
#if UNITY_INCLUDE_TESTS
                if (ResetForTesting != null) await ResetForTesting();
                else
#endif
                    await PlayerAccountReset.ResetCurrentAccountAsync();
            }
            await PlayLoading.WaitUntilHiddenAsync();
            success = true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[AccountReset] Reset remains pending: " + exception.Message, this);
        }
        finally
        {
            submitting = false;
            if (this != null) { SetButtons(true); ShowResult(success); }
        }
    }

    void ShowResult(bool success)
    {
        completed = success; failed = !success;
        RefreshText();
        resultRoot.SetActive(true);
    }

    public void ConfirmResult()
    {
        if (submitting || reconnecting) return;
        if (!completed) { ConfirmReset(); return; }
        reconnecting = true;
        SetButtons(false);
#if UNITY_INCLUDE_TESTS
        if (ReconnectForTesting != null) { ReconnectForTesting(); return; }
#endif
        // Persisted managers own old credentials/snapshots. Destroy them before
        // Startup recovers the journal and admits a brand-new guest identity.
        foreach (var economy in FindObjectsByType<RemoteEconomyCoordinator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Destroy(economy.gameObject);
        if (PlayerProgressionClient.Existing != null) Destroy(PlayerProgressionClient.Existing.gameObject);
        BackendStartupLoadingView.Current?.Close();
        BackendSession.MarkConnecting();
        Time.timeScale = 1;
        SceneManager.LoadSceneAsync(BackendStartupGate.StartupSceneName, LoadSceneMode.Single);
    }

    void SetButtons(bool enabled)
    {
        confirmButton.interactable = enabled;
        cancelButton.interactable = enabled;
        resultButton.interactable = enabled;
        RefreshAvailability();
    }

    public static string Text(string key) => PublicProfileLocalization.FromTable("ButtomUI", "accountReset." + key, key switch
    {
        "button" => "데이터 초기화",
        "title" => "데이터 초기화",
        "warning" => "계정과 모든 플레이어 데이터가 삭제됩니다.\n데이터를 초기화하면 복구할 수 없습니다.\n초기화하시겠습니까?",
        "completeTitle" => "초기화 완료",
        "complete" => "데이터 초기화가 완료되었습니다.\n재접속 부탁드립니다.",
        "errorTitle" => "초기화 확인 필요",
        "error" => "초기화를 완료하지 못했습니다.\n연결을 확인한 후 다시 시도해 주세요.",
        "confirm" => "확인", "cancel" => "취소", "retry" => "다시 시도", _ => key
    });

    void RefreshText()
    {
        if (resetButtonLabels != null)
            foreach (TMP_Text label in resetButtonLabels) if (label != null) label.text = Text("button");
        confirmTitle.text = Text("title"); confirmBody.text = Text("warning");
        confirmButtonLabel.text = Text("confirm"); cancelButtonLabel.text = Text("cancel");
        resultTitle.text = Text(failed ? "errorTitle" : "completeTitle");
        resultBody.text = Text(failed ? "error" : "complete");
        resultButtonLabel.text = Text(failed ? "retry" : "confirm");
    }
}
