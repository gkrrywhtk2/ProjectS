using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ShopCurrencyProduct))]
public sealed class ShopCurrencyProductEditor : Editor
{
    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox("가격과 지급량은 상점 엑셀에서 관리합니다. 엑셀 저장 시, Unity 재시작 시, 빌드 직전에 SO로 반영됩니다.", MessageType.Info);
        if (GUILayout.Button("상점 가격 엑셀 열기")) ShopPriceWorkbookSync.OpenWorkbook();
        EditorGUILayout.HelpBox("기획 가격은 스토어 콘솔에 별도 등록해야 합니다. 실제 앱은 스토어가 반환한 현지 가격을 표시합니다. 이 SO는 결제/지급을 실행하지 않습니다.", MessageType.Info);
        if (DrawDefaultInspector()) RefreshViews();
        var product = (ShopCurrencyProduct)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("최종 지급량", product.TotalAmount.ToString("N0"));
        var errors = new List<string>();
        product.Validate(errors);
        foreach (string error in errors) EditorGUILayout.HelpBox(error, MessageType.Error);
        if (product.payment == ShopCurrencyPayment.Store)
            foreach (var price in product.plannedPrices ?? System.Array.Empty<ShopPlannedRegionalPrice>())
                if (price != null) EditorGUILayout.LabelField(price.countryCode + " 기획 가격", price.PreviewText);
    }

    internal static void RefreshViews()
    {
        foreach (var view in Resources.FindObjectsOfTypeAll<ShopCurrencyCatalogView>())
            if (view.gameObject.scene.IsValid() && view.gameObject.scene.isLoaded) view.Refresh();
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }
}

[CustomEditor(typeof(ShopCurrencyCatalog))]
public sealed class ShopCurrencyCatalogEditor : Editor
{
    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox("KR / US / JP는 에디터 미리보기 국가입니다. 게임 언어를 바꿔도 결제 통화는 바뀌지 않습니다. 빌드에서는 이 기획 가격을 사용하지 않습니다.", MessageType.Info);
        if (DrawDefaultInspector()) ShopCurrencyProductEditor.RefreshViews();
        foreach (string error in ((ShopCurrencyCatalog)target).Validate()) EditorGUILayout.HelpBox(error, MessageType.Error);
    }
}
