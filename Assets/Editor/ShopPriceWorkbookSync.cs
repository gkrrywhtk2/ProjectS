using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Object = UnityEngine.Object;
using Row = ShopPriceWorkbookReader.Row;

/// <summary>The workbook owns editable shop balance fields; asset identities/art/drop tables stay in Unity.</summary>
public static class ShopPriceWorkbookSync
{
    public const string WorkbookPath = "outputs/01a1876c-2ca9-75b1-837a-8a1a69469226/ShopPrices.xlsx";
    public static string FullPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", WorkbookPath));
    public static readonly Dictionary<string, string[]> Schema = new()
    {
        ["상품가격"] = new[] { "상품 ID", "구분", "결제", "가격", "기본 수량", "추가 수량", "일일 제한", "활성", "추첨 가중치" },
        ["국가별가격"] = new[] { "상품 ID", "국가", "통화", "기획 가격", "소수 자릿수" }
    };
    public sealed class Target
    {
        public ScriptableObject Asset;
        public string Id;
        public string Kind;
        public string Prefix;
    }
    public sealed class Plan : IDisposable
    {
        public readonly Dictionary<ScriptableObject, ScriptableObject> Copies = new();
        public int ProductCount;
        public int RegionCount;
        public int Apply(bool save)
        {
            var changed = Copies.Where(p => EditorJsonUtility.ToJson(p.Key) != EditorJsonUtility.ToJson(p.Value)).ToArray();
            var backups = changed.ToDictionary(p => p.Key, p => EditorJsonUtility.ToJson(p.Key));
            if (changed.Length == 0) return 0;
            Undo.RecordObjects(changed.Select(p => (Object)p.Key).ToArray(), "Import shop prices from Excel");
            try
            {
                foreach (var pair in changed) { EditorUtility.CopySerialized(pair.Value, pair.Key); EditorUtility.SetDirty(pair.Key); }
                if (save) foreach (var pair in changed) AssetDatabase.SaveAssetIfDirty(pair.Key);
            }
            catch
            {
                foreach (var backup in backups) { EditorJsonUtility.FromJsonOverwrite(backup.Value, backup.Key); EditorUtility.SetDirty(backup.Key); }
                if (save) foreach (var backup in backups) AssetDatabase.SaveAssetIfDirty(backup.Key);
                throw;
            }
            ShopCurrencyProductEditor.RefreshViews();
            // Keep authored box price labels in step with their SO in the open scene.
            foreach (var boxes in Resources.FindObjectsOfTypeAll<ShopBoxManager>())
                if (boxes.gameObject.scene.IsValid() && boxes.gameObject.scene.isLoaded) boxes.RefreshShopBoxButtons();
            return changed.Length;
        }
        public void Dispose() { foreach (var copy in Copies.Values) Object.DestroyImmediate(copy); Copies.Clear(); }
    }

    public static List<Target> Discover()
    {
        var targets = new List<Target>();
        foreach (var asset in Assets<ShopCurrencyProduct>()) targets.Add(new Target { Asset = asset, Id = asset.productId, Kind = "재화팩" });
        foreach (var asset in Assets<ShopBoxData>()) targets.Add(new Target { Asset = asset, Id = asset.BoxId, Kind = "아이템상자" });
        foreach (var asset in Assets<DailydealsDefinition>())
        {
            foreach (string field in new[] { "guaranteedItems", "randomItems" })
            {
                var items = new SerializedObject(asset).FindProperty(field);
                for (int i = 0; i < items.arraySize; i++)
                {
                    var item = items.GetArrayElementAtIndex(i);
                    // Match the same fallback identity used by DailyDealItemDefinition.ItemId.
                    string id = item.FindPropertyRelative("itemId").stringValue;
                    var reward = item.FindPropertyRelative("rewardItem").objectReferenceValue as RewardItemData;
                    if (string.IsNullOrWhiteSpace(id)) id = reward != null ? reward.ItemId : "";
                    targets.Add(new Target { Asset = asset, Id = id, Kind = field == "guaranteedItems" ? "일일고정" : "일일랜덤", Prefix = field + ".Array.data[" + i + "]." });
                }
            }
        }
        return targets;
    }
    static IEnumerable<T> Assets<T>() where T : ScriptableObject => AssetDatabase.FindAssets("t:" + typeof(T).Name)
        .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<T>).Where(x => x != null);

    public static Plan Prepare(byte[] bytes, List<Target> targets = null)
    {
        var sheets = ShopPriceWorkbookReader.Read(bytes, Schema);
        targets ??= Discover();
        var byId = new Dictionary<string, Target>(StringComparer.Ordinal);
        foreach (var target in targets)
            if (string.IsNullOrWhiteSpace(target.Id) || !byId.TryAdd(target.Id, target))
                throw new InvalidDataException("SO의 상품 ID가 비어 있거나 중복됩니다: " + target.Id);
        var plan = new Plan();
        try
        {
            foreach (var asset in targets.Select(t => t.Asset).Distinct())
            {
                var copy = Object.Instantiate(asset); copy.name = asset.name; copy.hideFlags = asset.hideFlags;
                plan.Copies.Add(asset, copy);
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in sheets["상품가격"])
            {
                string id = row.Get("상품 ID");
                if (!ids.Add(id)) Fail(row, "중복 상품 ID: " + id);
                if (!byId.TryGetValue(id, out var target)) Fail(row, "해당 상품 SO를 찾을 수 없습니다: " + id);
                if (row.Get("구분") != target.Kind) Fail(row, "구분은 변경할 수 없습니다: " + target.Kind);
                var copy = plan.Copies[target.Asset];
                int amount = row.Integer("기본 수량", 1), bonus = row.Integer("추가 수량");
                if ((long)amount + bonus > int.MaxValue) Fail(row, "총 지급량이 너무 큽니다.");
                int limit = row.Integer("일일 제한"), enabled = row.Integer("활성"), weight = row.Integer("추첨 가중치");
                if (enabled > 1) Fail(row, "활성은 0 또는 1입니다.");
                string payment = row.Get("결제");
                int price = payment == "현금" ? 0 : row.Integer("가격");
                if (payment == "현금" && row.Get("가격") != "") Fail(row, "현금 가격은 국가별가격 시트에 입력하고 이 가격 칸은 비워 두세요.");
                if (payment == "무료" && price != 0) Fail(row, "무료 상품 가격은 0이어야 합니다.");
                if (copy is ShopCurrencyProduct currency)
                {
                    currency.payment = payment switch { "현금" => ShopCurrencyPayment.Store, "젬" => ShopCurrencyPayment.Gem, "무료" => ShopCurrencyPayment.Free,
                        _ => throw new InvalidDataException($"상품가격 {row.Number}행: 재화팩 결제는 현금/젬/무료 중 하나입니다.") };
                    if (weight != 0) Fail(row, "재화팩의 추첨 가중치는 0으로 유지하세요.");
                    currency.baseAmount = amount; currency.bonusAmount = bonus; currency.dailyPurchaseLimit = limit;
                    currency.gemCost = price; currency.isEnabled = enabled == 1;
                }
                else if (copy is ShopBoxData)
                {
                    if (payment != "젬" || amount != 1 || bonus != 0 || limit != 0 || enabled != 1 || weight != 0)
                        Fail(row, "아이템상자는 가격만 편집합니다. 드랍/열쇠/광고 정책은 기존 설정을 사용합니다.");
                    Set(copy, "gemPrice", price);
                }
                else
                {
                    if (bonus != 0 || limit != 1 || weight < 1) Fail(row, "일일 상품은 추가 수량 0, 일일 제한 1, 추첨 가중치 1 이상입니다.");
                    int paymentType = payment switch { "무료" => 0, "젬" => 1, "골드" => 2,
                        _ => throw new InvalidDataException($"상품가격 {row.Number}행: 일일 상품 결제는 무료/젬/골드 중 하나입니다.") };
                    var so = new SerializedObject(copy);
                    so.FindProperty(target.Prefix + "rewardCount").intValue = amount;
                    so.FindProperty(target.Prefix + "paymentType").enumValueIndex = paymentType;
                    so.FindProperty(target.Prefix + "price").intValue = price;
                    so.FindProperty(target.Prefix + "weight").intValue = weight;
                    so.FindProperty(target.Prefix + "enabled").boolValue = enabled == 1;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            foreach (string id in byId.Keys)
                if (!ids.Contains(id)) throw new InvalidDataException("상품가격 시트에 상품이 누락되었습니다: " + id + ". 행을 삭제하지 말고 지원되는 상품의 활성 값을 0으로 설정하세요.");
            var prices = new Dictionary<string, List<ShopPlannedRegionalPrice>>(StringComparer.Ordinal);
            foreach (var row in sheets["국가별가격"])
            {
                string id = row.Get("상품 ID");
                if (!byId.TryGetValue(id, out var target) || target.Asset is not ShopCurrencyProduct) Fail(row, "재화팩 상품 ID를 입력하세요: " + id);
                string country = row.Get("국가"), code = row.Get("통화");
                if (!Regex.IsMatch(country, "^[A-Z]{2}$") || !Regex.IsMatch(code, "^[A-Z]{3}$")) Fail(row, "국가/통화는 대문자 코드로 입력하세요. 예: KR / KRW");
                int digits = row.Integer("소수 자릿수");
                if (digits > 3) Fail(row, "소수 자릿수는 0~3입니다.");
                decimal amount = row.Decimal("기획 가격"), factor = digits == 0 ? 1 : digits == 1 ? 10 : digits == 2 ? 100 : 1000;
                if (amount <= 0 || amount > long.MaxValue / factor) Fail(row, "기획 가격은 0보다 큰 유효한 금액이어야 합니다.");
                decimal minor = amount * factor;
                // Excel may serialize 19.99 as 19.989999999999998. Ignore floating-point
                // representation dust, but reject real extra cents such as 1.999 USD.
                decimal roundedMinor = decimal.Round(minor, 0, MidpointRounding.AwayFromZero);
                if (Math.Abs(minor - roundedMinor) > 0.0000001m) Fail(row, "해당 통화의 소수 자릿수를 초과했습니다.");
                if (!prices.TryGetValue(id, out var list)) prices[id] = list = new List<ShopPlannedRegionalPrice>();
                if (list.Any(p => p.countryCode == country)) Fail(row, "중복 상품/국가: " + id + " / " + country);
                list.Add(new ShopPlannedRegionalPrice { countryCode = country, currencyCode = code, amountMinor = (long)roundedMinor, fractionDigits = digits });
            }
            foreach (var pair in plan.Copies)
                if (pair.Value is ShopCurrencyProduct currency)
                {
                    prices.TryGetValue(currency.productId, out var list);
                    var old = (ShopCurrencyProduct)pair.Key;
                    foreach (var price in old.plannedPrices ?? Array.Empty<ShopPlannedRegionalPrice>())
                        if (price != null && (list == null || !list.Any(p => p.countryCode == price.countryCode)))
                            throw new InvalidDataException("국가별가격에서 기존 가격 누락: " + currency.productId + " / " + price.countryCode);
                    currency.plannedPrices = list?.ToArray() ?? Array.Empty<ShopPlannedRegionalPrice>();
                    var errors = new List<string>(); currency.Validate(errors);
                    if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
                }
            plan.ProductCount = ids.Count; plan.RegionCount = sheets["국가별가격"].Count;
            return plan;
        }
        catch { plan.Dispose(); throw; }
    }
    static void Set(Object target, string field, int value)
    {
        var so = new SerializedObject(target); so.FindProperty(field).intValue = value; so.ApplyModifiedPropertiesWithoutUndo();
    }
    static void Fail(Row row, string reason) => throw new InvalidDataException($"{row.Sheet} {row.Number}행: {reason}");
    public static byte[] ReadFile()
    {
        // Excel saves via file replacement. Copy a complete snapshot before reading the ZIP.
        using var file = new FileStream(FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length > 16 * 1024 * 1024) throw new InvalidDataException("가격 엑셀이 너무 큽니다.");
        using var memory = new MemoryStream(); file.CopyTo(memory); return memory.ToArray();
    }
    public static string Hash(byte[] bytes)
    {
        using var sha = SHA256.Create(); return Convert.ToBase64String(sha.ComputeHash(bytes));
    }
    [MenuItem("Tools/ProjectS/Shop/Excel/Open Price Workbook")]
    public static void OpenWorkbook() => EditorUtility.OpenWithDefaultApp(FullPath);
    [MenuItem("Tools/ProjectS/Shop/Excel/Validate Workbook")]
    public static void ValidateWorkbook()
    {
        try { using var plan = Prepare(ReadFile()); Debug.Log($"[Shop Excel] 검증 완료: 상품 {plan.ProductCount}개, 국가별 가격 {plan.RegionCount}개."); }
        catch (Exception e) { Debug.LogError("[Shop Excel] " + e.Message); }
    }
    [MenuItem("Tools/ProjectS/Shop/Excel/Import Workbook Now")]
    public static void ImportNow()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Shop Excel] Play Mode 종료 후 반영합니다."); return; }
        try { Import(); }
        catch (Exception e) { Debug.LogError("[Shop Excel] 반영하지 않았습니다. " + e.Message); }
    }
    public static void Import()
    {
        byte[] bytes = ReadFile();
        using var plan = Prepare(bytes);
        int changed = plan.Apply(true);
        ShopPriceWorkbookWatcher.Accept(Hash(bytes));
        Debug.Log($"[Shop Excel] 반영 완료: 상품 {plan.ProductCount}개, 국가별 가격 {plan.RegionCount}개, 변경 SO {changed}개.");
    }
}

[InitializeOnLoad]
public static class ShopPriceWorkbookWatcher
{
    public static bool Suspended;
    static double nextCheck, stableSince;
    static string observedStamp, acceptedHash, failedHash;
    static int attempts;
    static ShopPriceWorkbookWatcher() => EditorApplication.update += Tick;
    public static void Accept(string hash) { acceptedHash = hash; failedHash = null; attempts = 0; }
    static void Tick()
    {
        if (Suspended || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || BuildPipeline.isBuildingPlayer || EditorApplication.timeSinceStartup < nextCheck) return;
        nextCheck = EditorApplication.timeSinceStartup + 1;
        try
        {
            var file = new FileInfo(ShopPriceWorkbookSync.FullPath);
            if (!file.Exists) { observedStamp = null; return; }
            string stamp = file.LastWriteTimeUtc.Ticks + ":" + file.Length;
            if (stamp != observedStamp) { observedStamp = stamp; stableSince = EditorApplication.timeSinceStartup; attempts = 0; }
            if (EditorApplication.timeSinceStartup - stableSince < 2) return;
            byte[] bytes = ShopPriceWorkbookSync.ReadFile();
            string hash = ShopPriceWorkbookSync.Hash(bytes);
            if (hash == acceptedHash || hash == failedHash) return;
            try
            {
                using var plan = ShopPriceWorkbookSync.Prepare(bytes);
                int changed = plan.Apply(true);
                Accept(hash);
                Debug.Log($"[Shop Excel] 자동 반영: 상품 {plan.ProductCount}개, 변경 SO {changed}개.");
            }
            catch (Exception e)
            {
                // A partially replaced ZIP may still be in flight. Retry before reporting once.
                if (++attempts < 3) return;
                failedHash = hash;
                Debug.LogError("[Shop Excel] 기존 SO 값을 유지했습니다. " + e.Message);
            }
        }
        catch (IOException) { /* Excel may temporarily hold an exclusive lock. Retry next tick. */ }
        catch (UnauthorizedAccessException) { /* Retry when the workbook becomes readable. */ }
    }
}

public sealed class ShopPriceWorkbookBuildCheck : IPreprocessBuildWithReport
{
    public int callbackOrder => -1000;
    public void OnPreprocessBuild(BuildReport report)
    {
        try { ShopPriceWorkbookSync.Import(); }
        catch (Exception e) { throw new BuildFailedException("상점 엑셀을 반영할 수 없어 빌드를 중단했습니다: " + e.Message); }
    }
}
