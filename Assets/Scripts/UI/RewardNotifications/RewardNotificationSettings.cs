using UnityEngine;

[CreateAssetMenu(menuName = "ProjectS/UI/Reward Notifications")]
public sealed class RewardNotificationSettings : ScriptableObject
{
    // Reference the supplied asset directly: its border and artwork stay in sync.
    public GameObject dotPrefab;
    public bool reduceMotion;

    [Tooltip("모든 레드닷의 공통 위치 보정 (Canvas 단위). X 양수: 오른쪽, Y 양수: 위쪽. 실행 중에도 변경할 수 있습니다.")]
    public Vector2 positionOffset = new(6f, 6f);

    public const float DotWidth = 44f;
    public const float DotHeight = DotWidth * 117f / 109f;
    public static Vector2 DotSize => new(DotWidth, DotHeight);
    // Base inset reserves the 1.32x inflation and border before the global offset.
    public static Vector2 DotInset => new(32f, 34f);
}
