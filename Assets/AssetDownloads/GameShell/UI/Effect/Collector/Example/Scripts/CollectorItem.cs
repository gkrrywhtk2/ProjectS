using System.Collections;
using UnityEngine;
namespace GameShell
{
    public class CollectorItem : GSUICollectorItem
    {
        private Vector3 _originalScale;
        public AnimationCurve collectAnimationCurve;

        public override void Awake()
        {
            base.Awake();
            _originalScale = rectTransform.localScale;
        }

        public override void OnCollectStarted() => StartCoroutine(AnimateCollection());

        private IEnumerator AnimateCollection()
        {
            float elapsedTime = 0f;
            while (elapsedTime < 1f)
            {
                elapsedTime += Time.deltaTime;
                float scaleFactor = collectAnimationCurve.Evaluate(elapsedTime);
                rectTransform.localScale = _originalScale * scaleFactor;
                yield return null;
            }
            rectTransform.localScale = _originalScale;
        }

        public override void OnCollectEnded() { /* Logic for collection end */ }
    }
}