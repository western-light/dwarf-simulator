using System;
using DwarfSimulator.Audio;
using DwarfSimulator.UI;
using NUnit.Framework;
using PurrNet.Voice;

namespace DwarfSimulator.Tests
{
    public class VoiceLevelTests
    {
        private const int Rate = 48000;

        private static float[] Tone(float amplitude, int count, int offset = 0, int rate = Rate)
        {
            var data = new float[count];
            for (int i = 0; i < count; i++)
                data[i] = amplitude * (float)Math.Sin(2 * Math.PI * 350 * (i + offset) / rate);
            return data;
        }

        private static float Rms(float[] data)
        {
            double sum = 0;
            foreach (float sample in data)
                sum += (double)sample * sample;
            return (float)Math.Sqrt(sum / data.Length);
        }

        private static float[] Settle(VoiceLevelProcessor processor, float amplitude, int rate = Rate, bool speech = true)
        {
            float[] last = null;
            for (int i = 0; i < 150; i++)
            {
                last = Tone(amplitude, rate / 50, i * (rate / 50), rate);
                processor.Process(new ArraySegment<float>(last), rate, speech);
            }
            return last;
        }

        [Test]
        public void QuietAndLoudMicrophonesConvergeToComparableSpeechLevels()
        {
            float quiet = Rms(Settle(new VoiceLevelProcessor(), 0.008f));
            float loud = Rms(Settle(new VoiceLevelProcessor(), 0.6f));
            Assert.That(quiet, Is.InRange(0.09f, 0.15f));
            Assert.That(loud, Is.InRange(0.09f, 0.15f));
            Assert.That(Math.Abs(20 * Math.Log10(quiet / loud)), Is.LessThan(2));
        }

        [Test]
        public void VeryWeakMicrophoneGetsABoundedBoost()
        {
            var processor = new VoiceLevelProcessor();
            float result = Rms(Settle(processor, 0.002f));
            Assert.That(result, Is.GreaterThan(0.025f));
            Assert.That(processor.GainDb, Is.InRange(25f, 30.01f));
        }

        [Test]
        public void SilenceDoesNotMakeGainClimbOrOpenTheGate()
        {
            var processor = new VoiceLevelProcessor();
            float[] result = Settle(processor, 0.00005f, speech: false);
            Assert.That(Rms(result), Is.LessThan(0.00001f));
            Assert.That(processor.GainDb, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void LoudSpeechAfterAWeakMicrophoneCannotClip()
        {
            var processor = new VoiceLevelProcessor();
            Settle(processor, 0.008f);
            for (int block = 0; block < 50; block++)
            {
                var data = Tone(0.95f, Rate / 50, block * Rate / 50);
                processor.Process(new ArraySegment<float>(data), Rate, true);
                foreach (float sample in data)
                {
                    Assert.IsTrue(float.IsFinite(sample));
                    Assert.That(Math.Abs(sample), Is.LessThanOrEqualTo(0.900001f));
                }
            }
        }

        [Test]
        public void DcOffsetIsRemovedWithoutAmplifyingIt()
        {
            var processor = new VoiceLevelProcessor();
            float[] last = null;
            for (int block = 0; block < 150; block++)
            {
                last = new float[Rate / 50];
                Array.Fill(last, 0.2f);
                processor.Process(new ArraySegment<float>(last), Rate, false);
            }
            Assert.That(Rms(last), Is.LessThan(0.00001f));
        }

        [Test]
        public void ProcessingRespectsOffsetsAndDisablingPreservesTheSignal()
        {
            var data = Tone(0.008f, 1000);
            var original = (float[])data.Clone();
            var processor = new VoiceLevelProcessor();
            processor.Process(new ArraySegment<float>(data, 10, 960), Rate, true);
            for (int i = 0; i < data.Length; i++)
                if (i < 10 || i >= 970)
                    Assert.AreEqual(original[i], data[i]);
            processor.Process(new ArraySegment<float>(original), Rate, false, false);
            CollectionAssert.AreEqual(Tone(0.008f, 1000), original);
        }

        [Test]
        public void DeviceSampleRateChangeResetsAndRecalibrates()
        {
            var processor = new VoiceLevelProcessor();
            Settle(processor, 0.008f);
            Assert.That(Rms(Settle(processor, 0.2f, 16000)), Is.InRange(0.09f, 0.15f));
        }

        [Test]
        public void InvalidSamplesDoNotPoisonTheFollowingSpeech()
        {
            var processor = new VoiceLevelProcessor();
            var invalid = new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0f };
            processor.Process(new ArraySegment<float>(invalid), Rate, true);
            foreach (float sample in invalid)
                Assert.IsTrue(float.IsFinite(sample));
            Assert.That(Rms(Settle(processor, 0.1f)), Is.InRange(0.09f, 0.15f));
        }

        [Test]
        public void ProcessedInputLeavesTheSharedDeviceBufferUntouched()
        {
            var device = new TestInput();
            var processed = new ProcessedMicrophoneInput(device, () => true, () => new TestSpeechDenoiser());
            float measured = 0f;
            processed.onSampleReady += samples => measured = Rms(samples.Array);
            processed.Start();
            try
            {
                for (int i = 0; i < 150; i++)
                {
                    var raw = Tone(0.008f, Rate / 50, i * Rate / 50);
                    var original = (float[])raw.Clone();
                    device.Emit(raw);
                    CollectionAssert.AreEqual(original, raw);
                }
                Assert.That(measured, Is.InRange(0.09f, 0.15f));
            }
            finally { processed.Stop(); }
        }

        [Test]
        public void StoppingThePreviewKeepsTheVoiceRecordingReference()
        {
            var device = new TestInput();
            var voice = new ProcessedMicrophoneInput(device, () => true, () => new TestSpeechDenoiser());
            var preview = new ProcessedMicrophoneInput(device, () => true, () => new TestSpeechDenoiser());
            voice.Start();
            preview.Start();
            preview.Stop();
            preview.Stop();
            Assert.AreEqual(1, device.Leases);
            Assert.IsTrue(voice.isRecording);
            Assert.IsFalse(preview.isRecording);
            voice.Stop();
            Assert.AreEqual(0, device.Leases);
            Assert.AreEqual(0, device.Subscribers);
        }

        [Test]
        public void FailedCaptureDoesNotKeepSubscriptionsOrReleaseOtherLeases()
        {
            var device = new TestInput { Denied = true };
            var processed = new ProcessedMicrophoneInput(device, () => true, () => new TestSpeechDenoiser());
            Assert.AreEqual(StartDeviceResult.NoPermission, processed.Start());
            processed.Stop();
            Assert.AreEqual(0, device.Subscribers);
            Assert.AreEqual(0, device.Stops);
        }

        private sealed class TestSpeechDenoiser : ISpeechFrameDenoiser
        {
            public bool IsAvailable => true;
            public float ProcessFrame(float[] input, float[] output)
            {
                Array.Copy(input, output, input.Length);
                return 1f; // These tests isolate level control after speech classification.
            }
            public void Dispose() { }
        }

        private sealed class TestInput : IAudioInputSource
        {
            private Action<ArraySegment<float>> _samples;
            public int Leases;
            public int Stops;
            public bool Denied;
            public int frequency => Rate;
            public bool isRecording => Leases > 0;
            public int Subscribers => _samples?.GetInvocationList().Length ?? 0;
            public event Action<ArraySegment<float>> onSampleReady
            {
                add => _samples += value;
                remove => _samples -= value;
            }
            public StartDeviceResult Start() => Denied ? StartDeviceResult.NoPermission :
                Leases++ == 0 ? StartDeviceResult.Success : StartDeviceResult.AlreadyRecording;
            public void Stop() { Stops++; Leases--; }
            public void Emit(float[] samples) => _samples?.Invoke(new ArraySegment<float>(samples));
        }
    }
}
