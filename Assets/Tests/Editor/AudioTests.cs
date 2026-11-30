using DwarfSimulator.Audio;
using NUnit.Framework;

namespace DwarfSimulator.Tests
{
    public class AudioTests
    {
        [Test]
        public void WalkingUsesDistanceRatherThanFrameCount()
        {
            var at50Hz = new FootstepCadence();
            var at100Hz = new FootstepCadence();
            int slow = 0, fast = 0;
            for (int i = 0; i < 500; i++)
                if (at50Hz.Advance(0.1f, false, true, 0.02f)) slow++;
            for (int i = 0; i < 1000; i++)
                if (at100Hz.Advance(0.05f, false, true, 0.01f)) fast++;
            Assert.That(slow, Is.InRange(36, 37));
            Assert.That(fast, Is.EqualTo(slow));
        }

        [Test]
        public void AirborneAndSeatedTravelDoesNotAccumulateSteps()
        {
            var cadence = new FootstepCadence();
            for (int i = 0; i < 100; i++)
                Assert.IsFalse(cadence.Advance(0.5f, false, false, 0.02f));
            Assert.IsFalse(cadence.Advance(0.1f, false, true, 0.02f));
        }

        [Test]
        public void TeleportsResetDistanceWithoutABurstOfSteps()
        {
            var cadence = new FootstepCadence();
            Assert.IsFalse(cadence.Advance(1.2f, false, true, 0.02f));
            Assert.IsFalse(cadence.Advance(15f, false, true, 0.02f));
            Assert.IsFalse(cadence.Advance(0.2f, false, true, 0.02f));
        }

        [Test]
        public void DenseMovementCannotExceedFootstepRateLimit()
        {
            var cadence = new FootstepCadence();
            Assert.IsTrue(cadence.Advance(1.9f, true, true, 0.02f));
            for (int i = 0; i < 6; i++)
                Assert.IsFalse(cadence.Advance(1.9f, true, true, 0.02f));
        }

        [Test]
        public void ReceivedSeedUsesStablePitchWithoutLocalRandomState()
        {
            Assert.AreEqual(0.94f + 17f / 255f * 0.12f, SoundDefinition.Pitch(0), 0.00001f);
            Assert.AreEqual(0.94f + 72f / 255f * 0.12f, SoundDefinition.Pitch(1), 0.00001f);
            for (int seed = 0; seed <= ushort.MaxValue; seed += 41)
                Assert.That(SoundDefinition.Pitch((ushort)seed), Is.InRange(0.94f, 1.06f));
        }
    }
}
