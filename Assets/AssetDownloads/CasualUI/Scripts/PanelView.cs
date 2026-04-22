using UnityEngine;

namespace LayerLab.CasualGame
{
    public class PanelView : MonoBehaviour
    {
        [SerializeField] private GameObject[] otherPanels;

        public void OnEnable()
        {
            SetPanelsActive(true);
        }

        public void OnDisable()
        {
            SetPanelsActive(false);
        }

        private void SetPanelsActive(bool isActive)
        {
            if (otherPanels == null)
            {
                return;
            }

            for (int i = 0; i < otherPanels.Length; i++)
            {
                GameObject targetPanel = otherPanels[i];
                if (targetPanel == null)
                {
                    continue;
                }

                targetPanel.SetActive(isActive);
            }
        }
    }
}
