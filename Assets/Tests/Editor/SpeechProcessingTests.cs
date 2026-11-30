using System;
using System.IO;
using DwarfSimulator.Audio;
using DwarfSimulator.UI;
using NUnit.Framework;

namespace DwarfSimulator.Tests
{
    public class SpeechProcessingTests
    {
        [Test]
        public void NoiseAtSpeechVolumeNeverCalibratesTheGain()
        {
            var detector = new TestDetector { Probability = 0f };
            using var processor = new SpeechVoiceProcessor(() => detector);
            var noise = Tone(48000, 3, 0.02f);
            processor.Process(new ArraySegment<float>(noise), 48000);
            Assert.That(Rms(noise, 48000, noise.Length - 48000), Is.LessThan(0.00001f));
            Assert.That(processor.GainDb, Is.EqualTo(0f).Within(0.001f));
            Assert.IsFalse(processor.SpeechDetected);

            detector.Probability = 1f;
            var speech = Tone(48000, 3, 0.02f); // Same amplitude, different speech classification.
            processor.Process(new ArraySegment<float>(speech), 48000);
            Assert.That(Rms(speech, 48000, speech.Length - 48000), Is.InRange(0.09f, 0.15f));
        }

        [Test]
        public void AmbientNoiseAfterSpeechDoesNotDriveGainUp()
        {
            var detector = new TestDetector { Probability = 1f };
            using var processor = new SpeechVoiceProcessor(() => detector);
            processor.Process(new ArraySegment<float>(Tone(48000, 3, 0.008f)), 48000);
            float speechGain = processor.GainDb;
            detector.Probability = 0f;
            var noise = Tone(48000, 3, 0.1f);
            processor.Process(new ArraySegment<float>(noise), 48000);
            Assert.That(processor.GainDb, Is.LessThanOrEqualTo(speechGain));
            Assert.That(Rms(noise, 48000, noise.Length - 48000), Is.LessThan(0.00001f));
        }

        [TestCase(16000)]
        [TestCase(44100)]
        [TestCase(48000)]
        public void ArbitraryMicrophoneChunksPreserveResamplerPhase(int rate)
        {
            var whole = Tone(rate, 2, 0.02f);
            var fragmented = (float[])whole.Clone();
            using var a = new SpeechVoiceProcessor(() => new TestDetector());
            using var b = new SpeechVoiceProcessor(() => new TestDetector());
            a.Process(new ArraySegment<float>(whole), rate);
            for (int start = 0; start < fragmented.Length; start += 137)
                b.Process(new ArraySegment<float>(fragmented, start, Math.Min(137, fragmented.Length - start)), rate);
            CollectionAssert.AreEqual(whole, fragmented);
            Assert.That(Rms(whole, rate / 2, rate), Is.InRange(0.09f, 0.15f));
        }

        [Test]
        public void MissingSpeechDetectorCannotFallBackToBlindAmplification()
        {
            using var processor = new SpeechVoiceProcessor(() => new TestDetector { IsAvailable = false });
            var data = Tone(48000, 1, 0.008f);
            var original = (float[])data.Clone();
            processor.Process(new ArraySegment<float>(data), 48000);
            CollectionAssert.AreEqual(original, data);
            Assert.AreEqual(false, processor.NoiseReductionAvailable);
            Assert.That(processor.GainDb, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void StoppingOrChangingRateReleasesTheNativeState()
        {
            int disposed = 0;
            using var processor = new SpeechVoiceProcessor(() => new TestDetector { Disposed = () => disposed++ });
            processor.Process(new ArraySegment<float>(Tone(48000, 1, 0.02f)), 48000);
            processor.Process(new ArraySegment<float>(Tone(16000, 1, 0.02f)), 16000);
            Assert.AreEqual(1, disposed);
            var raw = Tone(16000, 1, 0.02f);
            var original = (float[])raw.Clone();
            processor.Process(new ArraySegment<float>(raw), 16000, false);
            CollectionAssert.AreEqual(original, raw);
            Assert.AreEqual(2, disposed);
            processor.Reset();
            Assert.AreEqual(2, disposed);
        }

        [Test]
        public void NativeModelRejectsFanAndKeyboardNoiseWithoutBoostingIt()
        {
            using var processor = new SpeechVoiceProcessor(() => new RnNoiseSpeechDenoiser());
            var noise = Noise(48000 * 5, true);
            float input = Rms(noise, 48000, noise.Length - 48000);
            processor.Process(new ArraySegment<float>(noise), 48000);
            Assert.AreEqual(true, processor.NoiseReductionAvailable, "The bundled desktop RNNoise plugin must load.");
            Assert.That(Rms(noise, 48000, noise.Length - 48000), Is.LessThan(input * 0.3f));
            Assert.That(processor.GainDb, Is.LessThanOrEqualTo(0.1f));
        }

        [Test]
        public void NativeModelKeepsQuietSpeechAudibleInBackgroundNoise()
        {
            float[] voice = ReadVoice();
            int prefix = 48000 * 2;
            var mixed = Noise(voice.Length + prefix * 2, false);
            var originalNoise = (float[])mixed.Clone();
            for (int i = 0; i < voice.Length; i++)
                mixed[prefix + i] += voice[i] * 0.03f;
            using var processor = new SpeechVoiceProcessor(() => new RnNoiseSpeechDenoiser());
            float speechGain = 0f;
            for (int start = 0; start < mixed.Length; start += 960)
            {
                processor.Process(new ArraySegment<float>(mixed, start, Math.Min(960, mixed.Length - start)), 48000);
                if (start >= prefix && start < prefix + voice.Length)
                    speechGain = Math.Max(speechGain, processor.GainDb);
            }
            Assert.AreEqual(true, processor.NoiseReductionAvailable);
            Assert.That(speechGain, Is.GreaterThan(10f));
            float speechRms = Rms(mixed, prefix + 12000, voice.Length - 24000);
            float quietRms = Rms(mixed, mixed.Length - 48000, 48000);
            Assert.That(speechRms, Is.GreaterThan(0.015f));
            Assert.That(quietRms, Is.LessThan(Rms(originalNoise, originalNoise.Length - 48000, 48000) * 0.3f));
            Assert.That(speechRms, Is.GreaterThan(quietRms * 10));
        }

        private static float[] ReadVoice()
        {
            // Own synthesized speech fixture; not a player's private microphone recording.
            using var file = new BinaryReader(File.OpenRead("Assets/Tests/Editor/Fixtures/SpeechReference.wav"));
            Assert.AreEqual(0x46464952, file.ReadInt32());
            file.ReadInt32();
            Assert.AreEqual(0x45564157, file.ReadInt32());
            while (file.BaseStream.Position < file.BaseStream.Length)
            {
                int id = file.ReadInt32();
                int size = file.ReadInt32();
                if (id == 0x61746164)
                {
                    var samples = new float[size / 2];
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = file.ReadInt16() / 32768f;
                    return samples;
                }
                file.BaseStream.Position += size + (size & 1);
            }
            throw new InvalidDataException("Speech fixture has no PCM data chunk.");
        }

        private static float[] Tone(int rate, int seconds, float amplitude)
        {
            var result = new float[rate * seconds];
            for (int i = 0; i < result.Length; i++)
                result[i] = amplitude * (float)Math.Sin(2 * Math.PI * 350 * i / rate);
            return result;
        }

        private static float[] Noise(int count, bool keyboard)
        {
            var data = new float[count];
            var random = new Random(44);
            float low = 0f;
            for (int i = 0; i < count; i++)
            {
                float white = (float)(random.NextDouble() * 2 - 1);
                low += 0.03f * (white - low);
                float tap = keyboard && i > 48000 ? 0.07f * (float)Math.Exp(-(i % 19200) / 48000f * 800) * white : 0f;
                data[i] = 0.005f * low + 0.0015f * (float)Math.Sin(2 * Math.PI * 120 * i / 48000) + 0.001f * white + tap;
            }
            return data;
        }

        private static float Rms(float[] data, int start, int count)
        {
            double sum = 0;
            for (int i = start; i < start + count; i++)
                sum += (double)data[i] * data[i];
            return (float)Math.Sqrt(sum / count);
        }

        private sealed class TestDetector : ISpeechFrameDenoiser
        {
            public bool IsAvailable { get; set; } = true;
            public float Probability = 1f;
            public Action Disposed;
            public float ProcessFrame(float[] input, float[] output)
            {
                Array.Copy(input, output, input.Length);
                return Probability;
            }
            public void Dispose() => Disposed?.Invoke();
        }
    }
}
