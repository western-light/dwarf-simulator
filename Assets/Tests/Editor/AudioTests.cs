using DwarfSimulator.Audio;
using NUnit.Framework;
using System;
using System.Reflection;
using PurrNet.Packing;
using PurrNet.Utils;

namespace DwarfSimulator.Tests
{
    public class AudioTests
    {
        [Test]
        public void AllSoundIdsRoundTripUsingTheBuiltinBytePacker()
        {
            Packer<byte>.RegisterWriter(PackUIntegers.Write);
            Packer<byte>.RegisterReader(PackUIntegers.Read);
            Assert.DoesNotThrow(() => Hasher.GetStableHashU32<byte>());
            foreach (GameSound sound in Enum.GetValues(typeof(GameSound)))
            {
                using var packet = new BitPacker();
                Packer<byte>.Write(packet, (byte)sound);
                Assert.AreEqual(8, packet.positionInBits);
                packet.ResetPositionAndMode(true);
                byte received = byte.MaxValue;
                Packer<byte>.Read(packet, ref received);
                Assert.AreEqual(sound, (GameSound)received);
            }
        }

        // GameSound lives in an audio assembly without a PurrNet packer. RPCs must
        // send its byte ID, whose serialization and type hash are already registered.
        [TestCase(typeof(DwarfSimulator.Player.Player), "MovementSoundServerRpc")]
        [TestCase(typeof(DwarfSimulator.Player.Player), "MovementSoundObserversRpc")]
        [TestCase(typeof(DwarfSimulator.Car.CarPlace), "CarSoundObserversRpc")]
        [TestCase(typeof(DwarfSimulator.Car.LootItem), "LootSoundObserversRpc")]
        public void SoundRpcUsesRegisteredWireType(Type owner, string name)
        {
            var rpc = owner.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(rpc, name);
            Assert.AreEqual(typeof(byte), rpc.GetParameters()[0].ParameterType,
                "An audio enum without a registered PurrNet hasher prevents sound events from being sent.");
        }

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
