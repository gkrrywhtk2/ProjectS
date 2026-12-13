#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>Editor Play Mode tools for checking daily deals with an isolated local or DEV test account.</summary>
public sealed class ProjectSDailyDealsTestWindow : EditorWindow
{
    const string DefinitionPath = "Assets/Scripts/Shop/DailydealsDefinition.asset";
    int selectedHero;
    string result = "";

    [MenuItem("Tools/ProjectS/Shop/Daily Deals Test")]
    public static void Open() => GetWindow<ProjectSDailyDealsTestWindow>("Daily Deals Test");

    void OnGUI()
    {
        EditorGUILayout.LabelField("일일특가 테스트", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Play Mode의 로컬 또는 DEV 테스트 계정에서 사용하세요. 상품 표시는 현재 실행 중인 상점에 적용되며, 구매 시 젬과 영웅 조각이 실제 테스트 계정에 반영됩니다. 일반 빌드에는 포함되지 않습니다.", MessageType.Info);
        var definition = AssetDatabase.LoadAssetAtPath<DailydealsDefinition>(DefinitionPath);
        var heroes = HeroOffers(definition);
        if (heroes.Length < DailydealsDefinition.RandomItemCount)
        {
            EditorGUILayout.HelpBox("유효한 영웅 조각 상품이 3개 이상 필요합니다.", MessageType.Warning);
            return;
        }
        selectedHero = Mathf.Clamp(selectedHero, 0, heroes.Length - 1);
        selectedHero = EditorGUILayout.Popup("표시할 영웅", selectedHero,
            heroes.Select(item => item.DisplayName + " ×" + item.RewardCount).ToArray());
        EditorGUILayout.HelpBox("선택한 영웅과 그 다음 두 영웅을 랜덤 상품 3칸에 표시합니다. 기존 구매 기록은 유지하므로 이미 구매한 상품은 구매 완료로 보입니다.", MessageType.None);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            if (GUILayout.Button("선택한 영웅 조각 표시")) Apply(heroes[selectedHero].ItemId, false);
            if (GUILayout.Button("선택한 영웅의 구매 기록만 초기화")) Apply(heroes[selectedHero].ItemId, true);
        }
        EditorGUILayout.HelpBox("구매 기록 초기화는 선택한 영웅 상품 하나에만 적용됩니다. 변경된 상품 목록과 구매 기록은 이후 게임 저장 시 테스트 계정에 저장될 수 있습니다.", MessageType.Warning);
        if (!string.IsNullOrEmpty(result)) EditorGUILayout.HelpBox(result, MessageType.None);
    }

    static DailyDealItemDefinition[] HeroOffers(DailydealsDefinition definition) =>
        definition == null ? Array.Empty<DailyDealItemDefinition>() : definition.RandomItems
            .Where(item => item != null && item.IsValid && item.RewardItem.ItemType == RewardItemType.HeroExp)
            .OrderBy(item => item.ItemId, StringComparer.Ordinal).ToArray();

    internal static bool TrySelectHeroOffers(DailydealsDefinition definition, DailyDealsStateData state, string itemId)
    {
        var heroes = HeroOffers(definition);
        int index = Array.FindIndex(heroes, item => item.ItemId == itemId);
        if (state == null || index < 0 || heroes.Length < DailydealsDefinition.RandomItemCount) return false;
        var ids = Enumerable.Range(0, DailydealsDefinition.RandomItemCount)
            .Select(offset => heroes[(index + offset) % heroes.Length].ItemId).ToArray();
        if (!definition.AreRandomItemIdsValid(ids)) return false;
        state.randomItemIds = ids;
        return true;
    }

    internal static bool TryClearSelectedPurchase(DailydealsDefinition definition, DailyDealsStateData state, string itemId)
    {
        if (state == null || !HeroOffers(definition).Any(item => item.ItemId == itemId)) return false;
        state.purchasedItemIds = (state.purchasedItemIds ?? Array.Empty<string>())
            .Where(id => !string.Equals(id, itemId, StringComparison.Ordinal)).ToArray();
        return true;
    }

    void Apply(string itemId, bool clearPurchase)
    {
        var settings = ProjectSBackendSettings.LoadFromResources();
        bool local = BackendSession.State == BackendSessionState.Bypassed;
        bool dev = BackendSession.State == BackendSessionState.Ready && settings != null && settings.Environment == "dev";
        var changingAccountProperty = typeof(GuestLoginSession).GetProperty("IsChangingAccount", BindingFlags.Static | BindingFlags.NonPublic);
        bool changingAccount = changingAccountProperty == null || (bool)changingAccountProperty.GetValue(null);
        if (!EditorApplication.isPlaying || (!local && !dev) || changingAccount || PlayerAccountReset.IsBlocking)
        {
            result = "Play Mode의 로컬 또는 DEV 세션에서만 사용할 수 있습니다. 계정 전환 중에는 사용할 수 없습니다.";
            return;
        }
        var manager = UnityEngine.Object.FindFirstObjectByType<ShopManager>(FindObjectsInactive.Include);
        if (manager == null || manager.dailydealsDefinition == null)
        {
            result = "현재 씬에서 일일특가 상점을 찾지 못했습니다.";
            return;
        }
        manager.RefreshDailyDeals();
        var state = manager.CurrentDailyDealsState;
        bool ok = clearPurchase ? TryClearSelectedPurchase(manager.dailydealsDefinition, state, itemId)
            : TrySelectHeroOffers(manager.dailydealsDefinition, state, itemId);
        if (!ok)
        {
            result = "상점 상태 또는 선택한 상품이 유효하지 않습니다.";
            return;
        }
        manager.CloseDailyDealConfirmation();
        manager.RefreshDailyDeals();
        result = clearPurchase ? "선택한 영웅 상품의 구매 기록을 초기화했습니다."
            : "선택한 영웅 조각을 일일특가 3칸에 표시했습니다.";
    }
}
#endif
