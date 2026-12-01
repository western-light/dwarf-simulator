using DwarfSimulator.Car;
using NUnit.Framework;
using UnityEngine;

namespace DwarfSimulator.Tests
{
    public class CarDamageTests
    {
        [Test]
        public void SlowImpactsDoNoDamage()
        {
            Assert.AreEqual(0f, CarDamage.FromImpact(0f));
            Assert.AreEqual(0f, CarDamage.FromImpact(CarDamage.IgnoreBelowSpeed - 0.01f));
            Assert.AreEqual(0f, CarDamage.FromImpact(float.NaN));
        }

        [Test]
        public void DamageGrowsWithImpactSpeedAndIsCapped()
        {
            float moderate = CarDamage.FromImpact(10f);
            float hard = CarDamage.FromImpact(20f);
            Assert.Greater(moderate, 0f);
            Assert.Greater(hard, moderate);
            Assert.AreEqual(1f, CarDamage.FromImpact(500f));
        }

        [Test]
        public void PassengersAreEjectedBeforeTheDriverSeats()
        {
            Assert.IsFalse(CarDamage.Ejects(true, CarDamage.PassengerEjectSpeed - 0.1f));
            Assert.IsTrue(CarDamage.Ejects(true, CarDamage.PassengerEjectSpeed));
            Assert.IsFalse(CarDamage.Ejects(false, CarDamage.PassengerEjectSpeed));
            Assert.IsTrue(CarDamage.Ejects(false, CarDamage.DriverEjectSpeed));
        }

        [Test]
        public void EjectVelocityIsBoundedAndLaunchesUpwardsAndOutwards()
        {
            Vector3 velocity = CarDamage.EjectVelocity(new Vector3(0f, 0f, 60f), Vector3.right);
            Assert.LessOrEqual(velocity.magnitude, CarDamage.MaxEjectVelocity + 0.001f);

            Vector3 slow = CarDamage.EjectVelocity(Vector3.zero, Vector3.left);
            Assert.Greater(slow.y, 0f);
            Assert.Less(slow.x, 0f);
        }

        [Test]
        public void PenaltyScalesWithMissingHealth()
        {
            CarUpgradeStats healthy = CarDamage.Penalty(1f);
            Assert.AreEqual(0f, healthy.torqueBonus);
            Assert.AreEqual(0f, healthy.topSpeedBonus);

            CarUpgradeStats broken = CarDamage.Penalty(0f);
            Assert.AreEqual(-CarDamage.MaxTorquePenalty, broken.torqueBonus, 1e-5f);
            Assert.AreEqual(-CarDamage.MaxTopSpeedPenalty, broken.topSpeedBonus, 1e-5f);
            Assert.Greater(CarUpgradeStats.Factor(broken.torqueBonus), 0.1f);

            CarUpgradeStats half = CarDamage.Penalty(0.5f);
            Assert.AreEqual(broken.torqueBonus * 0.5f, half.torqueBonus, 1e-5f);
        }

        [Test]
        public void PenaltyCombinesWithUpgradeStats()
        {
            var upgrades = new CarUpgradeStats { torqueBonus = 0.5f, topSpeedBonus = 0.25f };
            CarUpgradeStats total = upgrades + CarDamage.Penalty(0f);
            Assert.AreEqual(0.5f - CarDamage.MaxTorquePenalty, total.torqueBonus, 1e-5f);
            Assert.AreEqual(0.25f - CarDamage.MaxTopSpeedPenalty, total.topSpeedBonus, 1e-5f);
        }

        [Test]
        public void StagesFollowHealthThresholds()
        {
            Assert.AreEqual(0, CarDamage.Stage(1f));
            Assert.AreEqual(0, CarDamage.Stage(0.61f));
            Assert.AreEqual(1, CarDamage.Stage(0.6f));
            Assert.AreEqual(2, CarDamage.Stage(0.3f));
            Assert.AreEqual(3, CarDamage.Stage(0f));
        }

        [Test]
        public void SmokeAppearsOnlyWhenDamaged()
        {
            Assert.AreEqual(0f, CarDamage.Smoke(1f));
            Assert.AreEqual(0f, CarDamage.Smoke(0.7f));
            Assert.AreEqual(1f, CarDamage.Smoke(0f), 1e-5f);
            Assert.Greater(CarDamage.Smoke(0.3f), CarDamage.Smoke(0.6f));
        }

        [Test]
        public void PercentIsClamped()
        {
            Assert.AreEqual(0, CarDamage.Percent(-1f));
            Assert.AreEqual(100, CarDamage.Percent(3f));
            Assert.AreEqual(45, CarDamage.Percent(0.45f));
        }
    }
}
