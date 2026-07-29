using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class SettingToggle : MonoBehaviour
{
   public Image Bg;
   public Image fill;
   public GameObject haddleOn;
   public GameObject haddleOff;
   public Button toggleButton;

   [SerializeField] private bool isOn;
   [SerializeField] private UnityEvent<bool> onValueChanged;

   public bool IsOn => isOn;
   public UnityEvent<bool> OnValueChanged => onValueChanged;

   void Awake()
   {
      RefreshVisualState();
   }

   void OnEnable()
   {
      if (toggleButton != null)
      {
         toggleButton.onClick.RemoveListener(Toggle);
         toggleButton.onClick.AddListener(Toggle);
      }

      RefreshVisualState();
   }

   void OnDisable()
   {
      if (toggleButton != null)
      {
         toggleButton.onClick.RemoveListener(Toggle);
      }
   }

   public void Toggle()
   {
      SetState(!isOn);
   }

   public void SetState(bool value)
   {
      SetState(value, true);
   }

   public void SetStateWithoutNotify(bool value)
   {
      SetState(value, false);
   }

   void SetState(bool value, bool notify)
   {
      if (isOn == value)
      {
         RefreshVisualState();
         return;
      }

      isOn = value;
      RefreshVisualState();

      if (notify)
      {
         onValueChanged?.Invoke(isOn);
      }
   }

   void RefreshVisualState()
   {
      if (haddleOn != null)
      {
         haddleOn.SetActive(isOn);
      }

      if (haddleOff != null)
      {
         haddleOff.SetActive(!isOn);
      }

      if (fill != null)
      {
         fill.gameObject.SetActive(isOn);
      }
   }

   void OnValidate()
   {
      RefreshVisualState();
   }
}
