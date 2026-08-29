using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UserProfileUI : MonoBehaviour
{
   [SerializeField] private UserProfileManager userProfileManager;
   [SerializeField] private CPManager cpManager;
   [SerializeField] private HeroManager heroManager;
   [SerializeField] private StageProgressManager stageProgressManager;
   [SerializeField, Min(1)] private int dailyDungeonStageNumberStart = 100;

   public UserIcon userIcon;
   public TMP_Text userName;
   public TMP_Text UID;
   public Slider levelSlider;
   public TMP_Text userLevel;
   public TMP_Text userExp;
   public TMP_Text bestCombatPower;
   public TMP_Text bestStage;

   private void Awake()
   {
      CacheReferences();
   }

   private void OnEnable()
   {
      CacheReferences();
      SubscribeEvents();
      Refresh();
   }

   private void OnDisable()
   {
      UnsubscribeEvents();
   }

   public void Refresh()
   {
      CacheReferences();
      UserProfileData profileData = userProfileManager != null ? userProfileManager.EnsureLoaded() : null;
      RefreshProfile(profileData);
      RefreshBestCombatPower();
      RefreshBestStage();
   }

   void RefreshProfile(UserProfileData profileData)
   {
      if (profileData == null)
      {
         SetText(userName, "Player");
         SetText(UID, string.Empty);
         SetText(userLevel, "Lv.1");
         SetText(userExp, "0/100");
         SetSlider(levelSlider, 0f);
         return;
      }

      int requiredExp = userProfileManager != null
         ? userProfileManager.GetRequiredExpForLevel(profileData.level)
         : 100;

      SetText(userName, profileData.userName);
      SetText(UID, profileData.uid);
      SetText(userLevel, $"Lv.{profileData.level}");
      SetText(userExp, $"{profileData.exp}/{requiredExp}");
      SetSlider(levelSlider, requiredExp > 0 ? Mathf.Clamp01((float)profileData.exp / requiredExp) : 0f);
   }

   void RefreshBestCombatPower()
   {
      if (bestCombatPower == null)
      {
         return;
      }

      int highestCombatPower = 0;
      HeroData[] heroDataCollection = heroManager != null ? heroManager.HeroDataSO : null;
      if (cpManager != null && heroDataCollection != null)
      {
         foreach (HeroData heroData in heroDataCollection)
         {
            if (heroData == null)
            {
               continue;
            }

            highestCombatPower = Mathf.Max(highestCombatPower, cpManager.GetCombatPowerValue(heroData));
         }
      }

      bestCombatPower.text = highestCombatPower.ToString();
   }

   void RefreshBestStage()
   {
      if (bestStage == null)
      {
         return;
      }

      if (!TryGetHighestClearedMainStage(out int stageNumber, out int stageLevel))
      {
         bestStage.text = "-";
         return;
      }

      bestStage.text = $"{stageNumber}-{stageLevel}";
   }

   bool TryGetHighestClearedMainStage(out int stageNumber, out int stageLevel)
   {
      stageNumber = 0;
      stageLevel = 0;

      UserStageProgressData stageData = stageProgressManager != null
         ? stageProgressManager.EnsureLoaded()
         : null;
      if (stageData?.stages == null)
      {
         return false;
      }

      foreach (StageLevelProgressData stage in stageData.stages)
      {
         if (stage == null
            || !stage.cleared
            || stage.stageNumber >= dailyDungeonStageNumberStart)
         {
            continue;
         }

         if (stage.stageNumber > stageNumber
            || stage.stageNumber == stageNumber && stage.stageLevel > stageLevel)
         {
            stageNumber = stage.stageNumber;
            stageLevel = stage.stageLevel;
         }
      }

      return stageNumber > 0 && stageLevel > 0;
   }

   void SubscribeEvents()
   {
      if (userProfileManager != null)
      {
         userProfileManager.ProfileChanged -= HandleProfileChanged;
         userProfileManager.ProfileChanged += HandleProfileChanged;
      }

      if (cpManager != null)
      {
         cpManager.CombatPowerChanged -= HandleCombatPowerChanged;
         cpManager.CombatPowerChanged += HandleCombatPowerChanged;
      }
   }

   void UnsubscribeEvents()
   {
      if (userProfileManager != null)
      {
         userProfileManager.ProfileChanged -= HandleProfileChanged;
      }

      if (cpManager != null)
      {
         cpManager.CombatPowerChanged -= HandleCombatPowerChanged;
      }
   }

   void HandleProfileChanged(UserProfileData profileData)
   {
      RefreshProfile(profileData);
   }

   void HandleCombatPowerChanged()
   {
      RefreshBestCombatPower();
   }

   void CacheReferences()
   {
      if (userProfileManager == null)
      {
         userProfileManager = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
      }

      if (userProfileManager == null)
      {
         GameObject managerObject = new(nameof(UserProfileManager));
         userProfileManager = managerObject.AddComponent<UserProfileManager>();
      }

      if (cpManager == null)
      {
         cpManager = FindFirstObjectByType<CPManager>(FindObjectsInactive.Include);
      }

      if (heroManager == null)
      {
         heroManager = FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
      }

      if (stageProgressManager == null)
      {
         stageProgressManager = FindFirstObjectByType<StageProgressManager>(FindObjectsInactive.Include);
      }

      if (stageProgressManager == null)
      {
         GameObject managerObject = new(nameof(StageProgressManager));
         stageProgressManager = managerObject.AddComponent<StageProgressManager>();
      }
   }

   static void SetText(TMP_Text text, string value)
   {
      if (text != null)
      {
         text.text = value;
      }
   }

   static void SetSlider(Slider slider, float value)
   {
      if (slider == null)
      {
         return;
      }

      slider.minValue = 0f;
      slider.maxValue = 1f;
      slider.value = Mathf.Clamp01(value);
   }
}
