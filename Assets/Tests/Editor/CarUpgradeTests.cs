using DwarfSimulator.Car;
using DwarfSimulator.Player.Interactor;
using NUnit.Framework;
using UnityEngine;

namespace DwarfSimulator.Tests
{
    public class ChoiceVisibilityStub : MonoBehaviour, IInteractionVisibility
    {
        public int HiddenChoice = -1;

        public bool IsChoiceVisible(int choiceIndex, DwarfSimulator.Player.Player player) => choiceIndex != HiddenChoice;
    }

    public class CarUpgradeTests
    {
        [Test]
        public void LoadoutStoresEachSlotIndependently()
        {
            var loadout = new CarLoadout();
            for (int i = 0; i < CarUpgradeSlots.Count; i++)
                loadout = loadout.With((CarUpgradeSlot)i, i + 10);

            for (int i = 0; i < CarUpgradeSlots.Count; i++)
                Assert.AreEqual(i + 10, loadout.Get((CarUpgradeSlot)i));

            CarLoadout cleared = loadout.With(CarUpgradeSlot.Engine, 0);
            Assert.AreEqual(0, cleared.Get(CarUpgradeSlot.Engine));
            Assert.AreEqual(loadout.Get(CarUpgradeSlot.Wheels), cleared.Get(CarUpgradeSlot.Wheels));
            Assert.AreEqual(12, loadout.Get(CarUpgradeSlot.Engine));
        }

        [Test]
        public void EmptyLoadoutHasNoStats()
        {
            CarUpgradeStats stats = new CarLoadout().Stats();
            Assert.AreEqual(0f, stats.gripBonus);
            Assert.AreEqual("aucun effet", stats.Describe());
        }

        [Test]
        public void StatsAddAndClampRollingResistance()
        {
            var a = new CarUpgradeStats { gripBonus = 0.25f, rollingResistanceReduction = 0.6f };
            var b = new CarUpgradeStats { gripBonus = 0.15f, rollingResistanceReduction = 0.6f, torqueBonus = 0.4f };

            CarUpgradeStats sum = a + b;

            Assert.AreEqual(0.4f, sum.gripBonus, 1e-5f);
            Assert.AreEqual(0.9f, sum.rollingResistanceReduction, 1e-5f);
            Assert.AreEqual(0.4f, sum.torqueBonus, 1e-5f);
        }

        [Test]
        public void FactorNeverDropsBelowMinimum()
        {
            Assert.AreEqual(1.5f, CarUpgradeStats.Factor(0.5f), 1e-5f);
            Assert.AreEqual(0.1f, CarUpgradeStats.Factor(-5f), 1e-5f);
        }

        [Test]
        public void DescribeListsSignedPercentages()
        {
            var stats = new CarUpgradeStats { gripBonus = 0.25f, topSpeedBonus = -0.1f };
            string text = stats.Describe();
            StringAssert.Contains("+25% adherence", text);
            StringAssert.Contains("-10% vitesse max", text);
        }

        [Test]
        public void HiddenChoicesAreSkippedByDefaultChoice()
        {
            var target = new GameObject("target");
            try
            {
                var interactable = target.AddComponent<Interactable>();
                var visibility = target.AddComponent<ChoiceVisibilityStub>();
                interactable.AddChoice(new Choice { Name = "a", Default = true });
                interactable.AddChoice(new Choice { Name = "b" });

                Assert.AreEqual(0, interactable.DefaultChoice(null));

                visibility.HiddenChoice = 0;
                Assert.IsFalse(interactable.IsVisible(0, null));
                Assert.IsTrue(interactable.IsVisible(1, null));
                Assert.AreEqual(1, interactable.DefaultChoice(null));
                Assert.IsFalse(interactable.IsVisible(5, null));
            }
            finally
            {
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void MenuOnlyChoicesAreNeverTheTapAction()
        {
            var target = new GameObject("target");
            try
            {
                var interactable = target.AddComponent<Interactable>();
                interactable.AddChoice(new Choice { Name = "upgrade", MenuOnly = true, Default = true });
                Assert.AreEqual(-1, interactable.DefaultChoice(null));

                interactable.AddChoice(new Choice { Name = "seat" });
                Assert.AreEqual(1, interactable.DefaultChoice(null));
            }
            finally
            {
                Object.DestroyImmediate(target);
            }
        }
    }
}
