#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class PlayerPublicProfileLifecyclePlayModeTests
{
    GameObject canvas;
    PlayerPublicProfilePopup view;

    [SetUp]
    public void SetUp()
    {
        if (!Application.isPlaying) Assert.Ignore("Requires Play Mode lifecycle callbacks.");
        canvas = new GameObject("Public Profile Canvas", typeof(RectTransform), typeof(Canvas));
        view = Object.Instantiate(Resources.Load<PlayerPublicProfilePopup>(PlayerPublicProfilePopup.ResourcePath), canvas.transform);
        view.gameObject.SetActive(true); // Executes the real Awake/OnEnable binding.
    }
    [TearDown]
    public void TearDown() { if (canvas != null) Object.DestroyImmediate(canvas); }

    PlayerPublicProfileResponse Data(string name = "Visitor") => new()
    {
        profile = new PublicPlayerIdentity { displayName = name, playerLevel = 5, countryCode = "JP", profileIconId = "3" },
        loadout = new PublicPlayerLoadout { status = "READY", selectedHero = new PublicSelectedHero { heroId = "hero_shuri", heroLevel = 10 },
            slots = Enumerable.Range(0, 6).Select(index => new PublicRuneSlot { slotIndex = index,
                status = index == 0 ? "EQUIPPED" : "EMPTY", runeDefinitionId = "100103", grade = 3,
                effects = new[] { new PublicRuneEffect { effectType = "AttackFlat", value = 15 } } }).ToArray() }
    };

    [Test]
    public void RuneClickOpensReadOnlyDetailsAndCloseHidesOnlyTheModal()
    {
        view.Render(Data()); view.runeSlots[0].button.onClick.Invoke();
        Assert.That(view.runeInfo.gameObject.activeSelf, Is.True);
        Assert.That(view.runeInfo.runeEffectValue_Text.text, Is.EqualTo("+15"));
        view.runeInfoCloseButton.onClick.Invoke();
        Assert.That(view.runeInfo.gameObject.activeSelf, Is.False);
        Assert.That(view.gameObject.activeSelf, Is.True);
        view.runeSlots[0].button.onClick.Invoke();
        view.runeInfoBackdropButton.onClick.Invoke();
        Assert.That(view.runeInfo.gameObject.activeSelf, Is.False);
        Assert.That(view.gameObject.activeSelf, Is.True);
        view.closeButton.onClick.Invoke();
        Assert.That(view.gameObject.activeSelf, Is.False);
        Assert.That(canvas.activeSelf, Is.True);
    }

    [Test]
    public void ReopeningDoesNotAccumulateRuneClickHandlersOrKeepThePreviousIdentity()
    {
        view.Render(Data()); view.runeSlots[0].button.onClick.Invoke(); view.Close(); view.gameObject.SetActive(true);
        Assert.That(view.runeInfo.gameObject.activeSelf, Is.False);
        view.Render(Data("Second Visitor")); view.runeSlots[0].button.onClick.Invoke();
        Assert.That(view.nameLabel.text, Is.EqualTo("Second Visitor"));
        Assert.That(view.runeInfo.runeEffectValue_Text.text.Split('\n').Length, Is.EqualTo(1));
        view.backdropButton.onClick.Invoke();
        Assert.That(view.gameObject.activeSelf, Is.False);
    }

    [Test]
    public void ProfileArtworkDoesNotStealTouchesFromItsParent()
    {
        Assert.That(view.profileIcon.GetComponentsInChildren<Graphic>(true).All(graphic => !graphic.raycastTarget), Is.True);
    }
}
#endif
