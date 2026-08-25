using UnityEngine;
namespace GameShell
{
    public class CollectorTargetResource : GSUICollectorTarget
    {
        private Vector2 _startSize;

        public override void Awake()
        {
            base.Awake();
            _startSize = rectTransform.sizeDelta;
        }

        public override void OnCollectEnd() => UpdateSize();

        private void UpdateSize()

        {
            rectTransform.sizeDelta = _startSize * 1.3f;
            Invoke("ResetSize", 0.1f);
        }

        private void ResetSize() => rectTransform.sizeDelta = _startSize;

        public override void OnCollectEndAll() { /* Logic for all collections end */ }
    }
}