using UnityEngine;
using System.Collections;
using UnityEngine.Pool;
using System;
using System.Collections.Generic;
namespace GameShell
{
    public class GSUICollector : MonoBehaviour
    {
        [SerializeField] private List<GSUICollectorCaller> _collectorCallers = new List<GSUICollectorCaller>();
        [SerializeField] private GSUICollectorItem _prefabItem;
        [SerializeField] private RectTransform _container;
        [SerializeField] private RectTransform _target;
        [SerializeField] private Canvas _canvas;
        [SerializeField] private int _prefabPoolSize = 10;

        private IObjectPool<GSUICollectorItem> _objectPool;

        private void Awake()
        {
            ValidateFields();
            InitializeObjectPool();
            AssignCollectorCallbacks();
        }

        private void ValidateFields()
        {
            if (_collectorCallers.Count == 0) Debug.LogError("Collector Caller is not set!");
            if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
            if (_canvas == null) Debug.LogError("GSUICollector must be a child of a Canvas!");
            if (_container == null) _container = _canvas.GetComponent<RectTransform>();
            if (_prefabItem == null) Debug.LogError("Prefab item is not set!");
            if (_target == null) _target = GetComponent<RectTransform>();
        }

        private void InitializeObjectPool()
        {
            _objectPool = new ObjectPool<GSUICollectorItem>(
                createFunc: () => Instantiate(_prefabItem, _container),
                actionOnGet: obj => obj.gameObject.SetActive(true),
                actionOnRelease: obj => obj.gameObject.SetActive(false),
                actionOnDestroy: obj => Destroy(obj.gameObject),
                maxSize: _prefabPoolSize
            );
        }

        private void AssignCollectorCallbacks()
        {
            foreach (var caller in _collectorCallers)
            {
                caller.OnCollect = Collect;
            }
        }

        public void Collect(Transform source, RectTransform target, int totalAmount, int interval, float intervalTime, float movementDuration, bool isFollow, Action onIntervalComplete, Action onAllComplete, AnimationCurve easingCurve)
        {
            if (_container == null) _container = _canvas.GetComponent<RectTransform>();
            StartCoroutine(CollectCoroutine(source, _target ?? target, totalAmount, interval, intervalTime, movementDuration, isFollow, onAllComplete, onIntervalComplete, easingCurve));
        }

        private IEnumerator CollectCoroutine(Transform source, RectTransform target, int totalAmount, int interval, float intervalTime, float movementDuration, bool isFollow, Action onAllComplete, Action onIntervalComplete, AnimationCurve easingCurve)
        {
            int[] amounts = CalculateAmounts(totalAmount, interval);
            int completedItems = 0;

            Vector3 startPosition = GetCanvasPosition(source);
            Vector3 targetPosition = GetCanvasPosition(_target ?? target);

            foreach (int amount in amounts)
            {
                for (int i = 0; i < amount; i++)
                {
                    var instance = _objectPool.Get();
                    var rectTransform = instance.rectTransform;
                    rectTransform.anchoredPosition = startPosition;

                    StartCoroutine(MoveAlongCurve(target, instance, startPosition, targetPosition, isFollow, movementDuration, easingCurve, UnityEngine.Random.insideUnitSphere.normalized, () =>
                    {
                        onIntervalComplete?.Invoke();
                        completedItems++;
                        if (completedItems == totalAmount)
                        {
                            target.GetComponent<GSUICollectorTarget>()?.OnCollectEndAll();
                            onAllComplete?.Invoke();
                        }
                    }));
                }
                yield return new WaitForSeconds(intervalTime);
            }
        }

        private int[] CalculateAmounts(int total, int interval)
        {
            if (interval <= 0) return new[] { total };

            int[] amounts = new int[interval];
            for (int i = 0; i < interval; i++) amounts[i] = total / interval;
            for (int i = 0; i < total % interval; i++) amounts[i]++;
            return amounts;
        }

        private IEnumerator MoveAlongCurve(RectTransform target, GSUICollectorItem objectToMove, Vector3 startPosition, Vector3 endPosition, bool isFollow, float movementDuration, AnimationCurve easingCurve, Vector3 startDirection, Action onIntervalComplete)
        {
            objectToMove.OnCollectStarted();
            float distance = Vector3.Distance(startPosition, endPosition);
            Vector3 controlPoint = startPosition + startDirection * (distance * 0.5f);

            float elapsedTime = 0;
            RectTransform rectTransform = objectToMove.rectTransform;

            while (elapsedTime < movementDuration)
            {
                elapsedTime += Time.deltaTime;
                float t = elapsedTime / movementDuration;
                float easedT = easingCurve.Evaluate(t);
                Vector3 currentTargetPosition = isFollow ? GetCanvasPosition(target) : endPosition;
                rectTransform.anchoredPosition = QuadraticBezier(startPosition, controlPoint, currentTargetPosition, easedT);
                yield return null;
            }

            rectTransform.position = GetCanvasPosition(target);
            objectToMove.OnCollectEnded();
            _objectPool.Release(objectToMove);
            target.GetComponent<GSUICollectorTarget>()?.OnCollectEnd();
            onIntervalComplete?.Invoke();
        }

        private Vector3 QuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
        {
            float u = 1 - t;
            return u * u * p0 + 2 * u * t * p1 + t * t * p2;
        }

        private Vector2 GetCanvasPosition(Transform transform)
        {
            if (transform == null) return Vector2.zero;
            RectTransform rectTransform = transform as RectTransform;
            Canvas parentCanvas = transform.GetComponentInParent<Canvas>();

            if (rectTransform == null) return WorldToCanvasPosition(transform.position);
            if (parentCanvas != null && parentCanvas.renderMode == RenderMode.WorldSpace) return WorldCanvasUIToCanvasPosition(rectTransform, parentCanvas);
            return _canvas.transform.InverseTransformPoint(rectTransform.position);
        }

        private Vector2 WorldToCanvasPosition(Vector3 worldPosition)
        {
            RectTransform canvasRectTransform = _canvas.GetComponent<RectTransform>();
            Vector3 screenPos = Camera.main.WorldToScreenPoint(worldPosition);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRectTransform, screenPos, _canvas.worldCamera, out Vector2 localCanvasPos);
            return localCanvasPos;
        }

        private Vector2 WorldCanvasUIToCanvasPosition(RectTransform worldCanvasUIElement, Canvas worldCanvas)
        {
            Vector3 worldPos = worldCanvas.transform.TransformPoint(worldCanvasUIElement.localPosition);
            return WorldToCanvasPosition(worldPos);
        }
    }
}