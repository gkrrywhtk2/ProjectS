using UnityEngine;
using System;
namespace GameShell
{
    [CreateAssetMenu(fileName = "GSUICollectorCaller", menuName = "GameShell/UI/Effect/Collector/GSUICollectorCaller")]

    public class GSUICollectorCaller : ScriptableObject
    {
        [SerializeField] private int _totalAmount = 1;
        [SerializeField] private int _interval = 1;
        [SerializeField] private float _intervalTime = 0f;
        [SerializeField] private bool IsFollow = false;
        [SerializeField] private Transform _source;
        [SerializeField] private float _movementDuration = 1f;
        [SerializeField] private AnimationCurve _easingCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public Action<Transform, RectTransform, int, int, float, float, bool, Action, Action, AnimationCurve> OnCollect;

        public void Collect(Transform source, RectTransform target, int totalAmount, int interval, float intervalTime, float duration, bool isFollow, Action onIntervalComplete, Action onAllComplete)
        {
            InvokeCollect(source, target, totalAmount, interval, intervalTime, duration, isFollow, onIntervalComplete, onAllComplete);
        }

        public void Collect(Transform source, int totalAmount, Action onIntervalComplete = null, Action onAllComplete = null)
        {
            InvokeCollect(source ?? _source, null, totalAmount, _interval, _intervalTime, _movementDuration, IsFollow, onIntervalComplete, onAllComplete);
        }

        public void Collect(Transform source = null, Action onIntervalComplete = null, Action onAllComplete = null)
        {
            InvokeCollect(source ?? _source, null, _totalAmount, _interval, _intervalTime, _movementDuration, IsFollow, onIntervalComplete, onAllComplete);
        }

        private void InvokeCollect(Transform source, RectTransform target, int totalAmount, int interval, float intervalTime, float duration, bool isFollow, Action onIntervalComplete, Action onAllComplete)
        {
            OnCollect?.Invoke(source, target, totalAmount, interval, intervalTime, duration, isFollow, onIntervalComplete, onAllComplete, _easingCurve);
        }
    }
}