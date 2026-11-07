#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class EnergyPurchaseSceneTests
{
    [Test]
    public void MainHasEditableOffersAndPersistentButtonConnections()
    {
        Scene scene = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        try
        {
            EnergyPurchaseUI view = scene.GetRootGameObjects()
                .SelectMany(x => x.GetComponentsInChildren<EnergyPurchaseUI>(true)).Single();
            Assert.That(view.gameObject.activeSelf, Is.False);
            Assert.That(view.transform.Find("Panel/Offers/GemPurchase/Card/Icon_Energy"), Is.Not.Null);
            Assert.That(view.transform.Find("Panel/Offers/AdPurchase/Card/Icon_Energy"), Is.Not.Null);
            ProjectSEnergyPurchaseInstaller.Validate(view);
            Assert.That(view.purchaseButton.onClick.GetPersistentTarget(0), Is.SameAs(view));
            Assert.That(view.purchaseButton.onClick.GetPersistentMethodName(0), Is.EqualTo("Purchase"));
            Assert.That(view.adButton.onClick.GetPersistentMethodName(0), Is.EqualTo("WatchAd"));
            Assert.That(view.adButton.onClick.GetPersistentTarget(0), Is.SameAs(view.rewardedAdButton));
            Assert.That(view.rewardedAdButton.PlacementId, Is.EqualTo(CurrencyManager.EnergyAdPlacementId));
            Assert.That(view.rewardedAdButton.DailyLimit, Is.EqualTo(5));
            Assert.That(view.rewardedAdButton.GetRewardCount(RewardItemType.Energe), Is.EqualTo(15));
            Assert.That(view.closeButton.onClick.GetPersistentMethodName(0), Is.EqualTo("Close"));
            Button open = view.transform.parent.Find("Topbar/Group_ResourceBar/ResourceBar_E").GetComponent<Button>();
            Assert.That(open.onClick.GetPersistentTarget(0), Is.SameAs(view));
            Assert.That(open.onClick.GetPersistentMethodName(0), Is.EqualTo("Open"));
            Assert.That(open.GetComponent<Image>().raycastTarget, Is.True);
            Assert.That(view.rewardOpenView.name, Is.EqualTo("Reward_Open"));
            Assert.That(view.energyReward.ItemType, Is.EqualTo(RewardItemType.Energe));
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }
}
#endif
