using UnityEngine;
namespace GameShell
{
    public class GSUICollectorTarget : MonoBehaviour
    {
        public RectTransform rectTransform;

        public virtual void Awake() => EnsureRectTransform();

        private void EnsureRectTransform()
        {
            if (rectTransform == null)
            {
                rectTransform = GetComponent<RectTransform>();
                if (rectTransform == null)
                    Debug.LogError("rectTransform is not assigned!");
            }
        }

        public virtual void OnCollectEnd() { /* Logic for collection end */ }

        public virtual void OnCollectEndAll() { /* Logic for all collections end */ }
    }
}