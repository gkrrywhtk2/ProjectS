using UnityEngine.Localization.Settings;

public static class TutorialText
{
    public const string Table = "Tutorial";
    // Shared by the Editor table installer and the explicit pre-localization fallback.
    public static readonly string[][] Entries =
    {
        new[] { "title", "훈련장", "Training", "トレーニング" },
        new[] { "wave.1", "화면을 드래그해 양쪽 적을 조준하세요.", "Drag to aim at enemies on both sides.", "ドラッグして左右の敵を狙おう。" },
        new[] { "wave.2", "적을 처치하고 표창을 강화하세요.", "Defeat enemies and upgrade your Shuriken.", "敵を倒して手裏剣を強化しよう。" },
        new[] { "wave.3", "새 스킬을 골라 함께 공격하세요.", "Choose a new skill and try it in battle.", "新しいスキルを選んで使ってみよう。" },
        new[] { "wave.4", "박스에 가까운 적부터 막으세요.", "Stop the enemies closest to your Box first.", "ボックスに近い敵から倒そう。" },
        new[] { "wave.5", "기본 조작은 모두 배웠어요!\n보스 몬스터를 처치해 보세요.", "You've learned the basics!\nNow defeat the boss!", "基本操作はこれで完了！\nボスを倒してみよう！" },
        new[] { "hint.aim", "손가락을 움직이면 공격 방향이 바뀌어요.", "Move your finger to change your aim.", "指を動かすと攻撃の方向が変わるよ。" },
        new[] { "hint.upgrade", "강화한 표창으로 적을 맞혀 보세요.", "Hit an enemy with your upgraded Shuriken.", "強化した手裏剣を敵に当てよう。" },
        new[] { "hint.skill", "고른 스킬은 자동으로 함께 공격해요.", "Your new skill attacks automatically.", "選んだスキルは自動で攻撃するよ。" },
        new[] { "hint.box", "박스가 부서지기 전에 가까운 적을 막아요.", "Stop nearby enemies to protect your Box.", "近くの敵を倒してボックスを守ろう。" },
        new[] { "choice.1", "표창 강화 3개 중 하나를 골라 보세요.", "Choose one of the three Shuriken upgrades.", "手裏剣の強化を三つの中から一つ選ぼう。" },
        new[] { "choice.2", "함께 사용할 새 스킬을 하나 고르세요.", "Choose one new skill to add to your attacks.", "新しく使うスキルを一つ選ぼう。" },
        new[] { "choice.3", "원하는 강화 카드를 선택하세요.", "Choose the upgrade you prefer.", "好きな強化カードを選ぼう。" },
        new[] { "help", "다시 안내", "Help", "ヒント" },
        new[] { "retry", "다시 도전", "Try again", "もう一度" },
        new[] { "failed", "괜찮아요! 이번 웨이브부터 다시 해봐요.", "Try again from the start of this wave.", "大丈夫！このウェーブからやり直そう。" },
        new[] { "saving", "진행 상황을 저장하고 있어요.", "Saving your progress…", "進み具合を保存しています。" },
        new[] { "network.title", "연결을 확인해 주세요", "Check your connection", "接続を確認してください" },
        new[] { "network.body", "연결을 확인해 주세요. 저장한 뒤 이어갈게요.", "Reconnect to save and continue.", "接続を確認してね。保存してから続けよう。" },
        new[] { "network.retry", "다시 연결", "Reconnect", "再接続" },
        new[] { "victory.title", "훈련 완료", "TRAINING\nCOMPLETE", "訓練完了" },
        new[] { "complete", "훈련 완료! 이제 모험을 시작해요.", "Training complete! Your adventure awaits.", "トレーニング完了！冒険を始めよう。" },
        new[] { "complete.replay", "연습을 마쳤어요. 언제든 다시 도전하세요!", "Practice complete. Come back any time!", "練習完了。またいつでも挑戦してね！" },
        new[] { "return.lobby", "로비로 이동", "Go to lobby", "ロビーへ" },
        new[] { "return.menu", "메뉴로 돌아가기", "Back to menu", "メニューへ" },
        new[] { "return.title", "타이틀로 돌아가기", "Back to title", "タイトルへ" },
        new[] { "lobby", "스테이지를 눌러 첫 모험을 시작하세요.", "Tap the stage to start your first adventure.", "ステージをタップして冒険を始めよう。" }
    };
    public static string Get(string key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        var table = LocalizationSettings.StringDatabase.GetTable(Table);
        string translated = table?.GetEntry(key)?.LocalizedValue;
        if (!string.IsNullOrEmpty(translated)) return translated;
        string code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en";
        int language = code.StartsWith("ko") ? 1 : code.StartsWith("ja") ? 3 : 2;
        foreach (var entry in Entries) if (entry[0] == key) return entry[language];
        throw new System.InvalidOperationException("Missing tutorial text key: " + key);
    }
}
