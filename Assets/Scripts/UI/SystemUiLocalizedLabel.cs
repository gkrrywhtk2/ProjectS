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
        { "system.login.guest_notice", new[] { "게스트 로그인 시, 게임을 재설치 하거나 데이터를 삭제하면 저장된 정보가 모두 사라지며, 어떠한 경우에도 복구할 수 없는 점 유의해주시기 바랍니다.", "If you sign in as a guest, reinstalling the game or deleting its data will erase all saved information. Please note that it cannot be recovered under any circumstances.", "ゲストログイン時にゲームを再インストールしたり、データを削除したりすると、保存された情報はすべて失われます。いかなる場合も復元できませんので、ご注意ください。" } },
        { "system.login.guest_confirm", new[] { "확인", "Confirm", "確認" } },
        { "system.login.providers_pending", new[] { "Apple·Google 로그인 준비 중", "Apple and Google sign-in coming soon", "Apple・Googleログインは準備中" } },
        { "system.account.title", new[] { "계정", "Account", "アカウント" } },
        { "system.account.logout", new[] { "로그아웃", "Log out", "ログアウト" } },
        { "system.account.close", new[] { "닫기", "Close", "閉じる" } },
        { "system.account.linked_apple", new[] { "Apple 연동 완료", "Linked with Apple", "Apple連携済み" } },
        { "system.account.linked_google", new[] { "Google 연동 완료", "Linked with Google", "Google連携済み" } },
        { "system.withdrawal.unavailable", new[] { "현재 서버에서 회원탈퇴를 신청할 수 없습니다.", "Account deletion is unavailable on this server.", "現在、このサーバーでは退会を申請できません。" } },
        { "system.withdrawal.loading", new[] { "불러오는 중", "Loading", "読み込み中" } },
        { "system.withdrawal.body", new[] { "회원탈퇴를 신청하면 7일 뒤에 계정과 게임 진행 기록, 보유 아이템 및 재화가 삭제됩니다. 삭제가 완료되면 복구할 수 없습니다.\n\n7일 안에 같은 계정으로 로그인하면 탈퇴 신청이 자동으로 취소됩니다. 법령에 따라 필요한 일부 거래 기록은 별도로 보관됩니다.", "After 7 days, your account, game progress, items, and currency will be permanently deleted.\n\nSign in with the same account within 7 days to cancel. Some transaction records are kept as required by law.", "退会を申請すると、7日後にアカウント、ゲームの進行状況、アイテム、通貨が削除され、復元できません。\n\n7日以内に同じアカウントでログインすると、申請が自動的に取り消されます。法令により必要な一部の取引記録は別途保存されます。" } },
        { "system.withdrawal.input", new[] { "숫자 4자리를 입력하세요", "Enter the 4 digits", "4桁の数字を入力" } },
        { "system.withdrawal.confirm", new[] { "탈퇴 신청", "Delete", "退会を申請" } },
        { "system.withdrawal.return", new[] { "타이틀로", "To title", "タイトルへ" } },
        { "system.withdrawal.retry", new[] { "다시 시도", "Retry", "再試行" } },
        { "system.withdrawal.failed", new[] { "다시 시도해 주세요", "Try again", "再試行してください" } },
        { "system.withdrawal.receipt", new[] { "회원탈퇴 신청이 완료되었습니다.\n\n{0} 이후 계정이 삭제됩니다. 그전까지는 같은 계정으로 로그인하면 탈퇴가 취소됩니다.", "Your deletion request was received.\n\nYour account will be deleted after {0}. Sign in with the same account before then to cancel.", "退会申請を受け付けました。\n\n{0}以降にアカウントが削除されます。それまでに同じアカウントでログインすると、申請が取り消されます。" } },
        { "system.account.withdraw", new[] { "회원탈퇴", "Delete account", "退会" } },
        { "system.account.uid_copied", new[] { "UID를 복사했어요", "UID copied", "UIDをコピーしました" } },
        { "system.account.logout_failed", new[] { "로그아웃하지 못했어요. 다시 시도해 주세요.", "Could not log out. Please try again.", "ログアウトできませんでした。もう一度お試しください。" } },
        { "system.apple.confirm_signup", new[] { "Apple 버튼을 다시 눌러 새 계정을 만들어요.", "Tap Apple again to create a new account.", "Appleボタンをもう一度押して新規アカウントを作成します。" } },
        { "system.apple.linked", new[] { "Apple 계정 연동 완료", "Apple account linked", "Appleアカウント連携済み" } },
        { "system.apple.conflict", new[] { "이미 다른 게임 계정에 연결된 Apple 계정이에요.", "This Apple Account is linked to another game account.", "このAppleアカウントは別のゲームアカウントと連携済みです。" } },
        { "system.apple.failed", new[] { "Apple 로그인에 실패했어요. 다시 시도해 주세요.", "Apple sign-in failed. Please try again.", "Appleでのサインインに失敗しました。もう一度お試しください。" } },
        { "system.apple.sign_in_required", new[] { "이 계정은 Apple로 로그인해 주세요.", "Sign in with Apple to open this account.", "このアカウントにはAppleでサインインしてください。" } },
        { "system.google.confirm_signup", new[] { "Google 버튼을 다시 눌러 새 계정을 만들어요.", "Tap Google again to create a new account.", "Googleボタンをもう一度押して新規アカウントを作成します。" } },
        { "system.google.linked", new[] { "Google 계정 연동 완료", "Google account linked", "Googleアカウント連携済み" } },
        { "system.google.conflict", new[] { "이미 게임 계정에 연결된 Google 계정이에요.", "This Google Account is already linked to a game account.", "このGoogleアカウントはすでにゲームアカウントと連携済みです。" } },
        { "system.google.failed", new[] { "Google 로그인에 실패했어요. 다시 시도해 주세요.", "Google sign-in failed. Please try again.", "Googleでのサインインに失敗しました。もう一度お試しください。" } },
        { "system.google.sign_in_required", new[] { "이 계정은 Google로 로그인해 주세요.", "Sign in with Google to open this account.", "このアカウントにはGoogleでサインインしてください。" } },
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
    internal static string GetEnglish(string key) => Fallbacks.TryGetValue(key, out var values) ? values[1] : key;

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
