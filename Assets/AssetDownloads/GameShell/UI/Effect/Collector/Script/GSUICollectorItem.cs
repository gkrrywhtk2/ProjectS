using UnityEngine;
namespace GameShell
{
    public class GSUICollectorItem : MonoBehaviour
    {
        public RectTransform rectTransform;

        public virtual void Awake() => InitializeRectTransform();

        private void InitializeRectTransform()
        {
            if (rectTransform == null)
                rectTransform = GetComponent<RectTransform>();
        }

        public virtual void OnCollectStarted() { /* Logic for collection start */ }

        public virtual void OnCollectEnded() { /* Logic for collection end */ }
    }
}