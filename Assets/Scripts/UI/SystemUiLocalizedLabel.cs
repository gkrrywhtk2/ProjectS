using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>Owns bootstrap labels, including locale changes before tables have finished loading.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
public sealed class SystemUiLocalizedLabel : MonoBehaviour
{
    [SerializeField] string key;
    public string Key => key;
    void OnEnable() { LocalizationSettings.SelectedLocaleChanged += Changed; Refresh(); }
    void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= Changed;
    void Changed(Locale _) => Refresh();
    public void Refresh()
    {
        if (string.IsNullOrEmpty(key)) return;
        var text = GetComponent<TMP_Text>();
        text.text = SystemUiCopy.Get(key);
        text.GetComponent<UiTextStyle>()?.Apply(LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko");
    }
    public static void Bind(TMP_Text text, string key)
    {
        var label = text.GetComponent<SystemUiLocalizedLabel>();
        if (label == null) label = text.gameObject.AddComponent<SystemUiLocalizedLabel>();
        label.key = key; label.enabled = true; label.Refresh();
    }
    public static void SetRaw(TMP_Text text, string value)
    {
        var label = text.GetComponent<SystemUiLocalizedLabel>();
        if (label != null) label.enabled = false;
        text.text = value;
    }
}

public static class SystemUiCopy
{
    public const string Table = "ButtomUI";
    // Explicit pre-initialization fallbacks. The same stable keys are in Localization tables.
    static readonly Dictionary<string, string[]> Fallbacks = new()
    {
        { "system.login.apple", new[] { "Apple로 로그인", "Sign in with Apple", "Appleでサインイン" } },
        { "system.login.google", new[] { "Google로 로그인", "Sign in with Google", "Googleでログイン" } },
        { "system.login.guest", new[] { "게스트 로그인", "Continue as Guest", "ゲストでログイン" } },
        { "system.login.providers_pending", new[] { "Apple·Google 로그인 준비 중", "Apple and Google sign-in coming soon", "Apple・Googleログインは準備中" } },
        { "system.account.title", new[] { "계정", "Account", "アカウント" } },
        { "system.account.logout", new[] { "로그아웃", "Log out", "ログアウト" } },
        { "system.account.close", new[] { "닫기", "Close", "閉じる" } },
        { "system.account.logout_failed", new[] { "로그아웃하지 못했어요. 다시 시도해 주세요.", "Could not log out. Please try again.", "ログアウトできませんでした。もう一度お試しください。" } },
        { "system.apple.confirm_signup", new[] { "Apple 버튼을 다시 눌러 새 계정을 만들어요.", "Tap Apple again to create a new account.", "Appleボタンをもう一度押して新規アカウントを作成します。" } },
        { "system.apple.linked", new[] { "Apple 계정 연동 완료", "Apple account linked", "Appleアカウント連携済み" } },
        { "system.apple.conflict", new[] { "이미 다른 게임 계정에 연결된 Apple 계정이에요.", "This Apple Account is linked to another game account.", "このAppleアカウントは別のゲームアカウントと連携済みです。" } },
        { "system.apple.failed", new[] { "Apple 로그인에 실패했어요. 다시 시도해 주세요.", "Apple sign-in failed. Please try again.", "Appleでのサインインに失敗しました。もう一度お試しください。" } },
        { "system.apple.sign_in_required", new[] { "이 계정은 Apple로 로그인해 주세요.", "Sign in with Apple to open this account.", "このアカウントにはAppleでサインインしてください。" } },
        { "system.loading.prepare", new[] { "게임을 준비하고 있습니다", "Preparing the game", "ゲームを準備しています" } },
        { "system.loading.ready", new[] { "준비가 완료되었습니다", "Ready to play", "準備が完了しました" } },
        { "system.loading.server", new[] { "게임 서버에 연결하고 있습니다", "Connecting to the game server", "ゲームサーバーに接続しています" } },
        { "system.loading.info", new[] { "게임 정보를 확인하고 있습니다", "Checking game data", "ゲーム情報を確認しています" } },
        { "system.loading.screen", new[] { "화면을 준비하고 있습니다", "Preparing the screen", "画面を準備しています" } },
        { "system.loading.scene", new[] { "게임을 불러오고 있습니다", "Loading the game", "ゲームを読み込んでいます" } },
        { "system.loading.player", new[] { "플레이어 정보를 준비하고 있습니다", "Preparing player data", "プレイヤー情報を準備しています" } },
        { "system.title.recovery", new[] { "저장 데이터 확인이 필요합니다", "Checking Saved Data", "保存データの確認が必要です" } },
        { "system.title.preparing", new[] { "게임을 준비하는 중입니다", "Preparing Game", "ゲームを準備しています" } },
        { "system.title.connecting", new[] { "게임 서버에 연결하는 중입니다", "Connecting to Server", "ゲームサーバーに接続しています" } },
        { "system.title.failed", new[] { "게임을 준비할 수 없습니다", "Game Unavailable", "ゲームを準備できません" } },
        { "system.please_wait", new[] { "잠시만 기다려주세요.", "Please wait.", "しばらくお待ちください。" } },
        { "system.error.recovery", new[] { "저장 데이터 동기화에 실패했습니다.\n앱을 삭제하지 말고 고객 지원에 문의해주세요.", "Could not sync your saved data.\nPlease keep the app installed and contact support.", "保存データを同期できませんでした。\nアプリを削除せずサポートにご連絡ください。" } },
        { "system.error.connection", new[] { "서버에 연결할 수 없습니다.\n인터넷 연결을 확인한 뒤 다시 시도해주세요.", "Could not connect to the server.\nCheck your connection and try again.", "サーバーに接続できません。\n接続を確認してもう一度お試しください。" } },
        { "system.error.retry", new[] { "인터넷 연결을 확인한 뒤 다시 시도해주세요.", "Check your connection and try again.", "接続を確認してもう一度お試しください。" } },
        { "system.action.update", new[] { "업데이트 페이지 열기", "Open Update Page", "アップデートページを開く" } },
        { "system.action.retry", new[] { "다시 시도", "Retry", "再試行" } },
        { "system.action.reconnect", new[] { "다시 연결", "Reconnect", "再接続" } },
        { "system.service.update.title", new[] { "업데이트가 필요합니다", "Update Required", "アップデートが必要です" } },
        { "system.service.read_only.title", new[] { "현재 읽기 전용 상태입니다", "Read-only Mode", "現在は読み取り専用です" } },
        { "system.service.maintenance.title", new[] { "서버 점검 중입니다", "Server Maintenance", "サーバーメンテナンス中です" } },
        { "system.service.unavailable.title", new[] { "서버 상태를 확인할 수 없습니다", "Server Status Unavailable", "サーバー状態を確認できません" } },
        { "system.service.update.message", new[] { "최신 버전으로 업데이트한 뒤 다시 실행해주세요.", "Update to the latest version and restart.", "最新版に更新して再起動してください。" } },
        { "system.service.read_only.message", new[] { "현재 게임에 입장할 수 없습니다. 잠시 후 다시 시도해주세요.", "The game is temporarily unavailable. Please try again later.", "現在ゲームに入れません。しばらくしてからお試しください。" } },
        { "system.service.maintenance.message", new[] { "점검이 끝난 뒤 다시 시도해주세요.", "Please try again after maintenance.", "メンテナンス終了後にお試しください。" } },
        { "system.service.unavailable.message", new[] { "안전을 위해 게임 진입을 중단했습니다. 잠시 후 다시 시도해주세요.", "Game entry is paused for safety. Please try again later.", "安全のためゲームへの入場を停止しました。後でもう一度お試しください。" } },
        { "system.service.paused", new[] { "안전을 위해 현재 작업을 중단했습니다. 잠시 후 다시 시도해주세요.", "The current action is paused for safety. Please try again later.", "安全のため操作を停止しました。後でもう一度お試しください。" } },
    };
    public static string Get(string key)
    {
        if (!Fallbacks.TryGetValue(key, out var values)) return key;
        string code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko";
        try
        {
            if (LocalizationSettings.InitializationOperation.IsDone && LocalizationSettings.SelectedLocale != null)
            {
                var table = LocalizationSettings.StringDatabase.GetTableAsync(Table, LocalizationSettings.SelectedLocale);
                if (table.IsDone && table.Status == AsyncOperationStatus.Succeeded)
                {
                    string value = table.Result?.GetEntry(key)?.LocalizedValue;
                    if (!string.IsNullOrEmpty(value)) return value;
                }
            }
        }
        catch (Exception) { /* Bootstrap must remain readable when localization itself fails. */ }
        return values[code.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? 0
            : code.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? 2 : 1];
    }
}
