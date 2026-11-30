using System;
using DwarfSimulator.Audio;
using PurrNet.Voice;

namespace DwarfSimulator.UI
{
    // Keeps the device's shared buffer untouched, so preview and voice capture can coexist.
    public sealed class ProcessedMicrophoneInput : IAudioInputSource
    {
        public IAudioInputSource Device { get; }
        private readonly Func<bool> _readEnabled;
        private readonly SpeechVoiceProcessor _processor;
        private float[] _buffer = Array.Empty<float>();
        private int _starts;
        private volatile bool _automaticLevel;

        public int frequency => Device.frequency;
        public bool isRecording => _starts > 0 && Device.isRecording;
        public float GainDb => _processor.GainDb;
        public bool? NoiseReductionAvailable => _processor.NoiseReductionAvailable;
        public bool SpeechDetected => _processor.SpeechDetected;
        public event Action<ArraySegment<float>> onSampleReady;

        public ProcessedMicrophoneInput(IAudioInputSource device, Func<bool> readEnabled = null,
            Func<ISpeechFrameDenoiser> createDenoiser = null)
        {
            Device = device ?? throw new ArgumentNullException(nameof(device));
            _readEnabled = readEnabled ?? (() => GamePreferences.AutomaticMicrophoneLevel);
            _processor = new SpeechVoiceProcessor(createDenoiser ?? (() => new RnNoiseSpeechDenoiser()));
        }

        public StartDeviceResult Start()
        {
            if (_starts == 0)
            {
                _processor.Reset();
                Refresh();
                GamePreferences.VoiceChanged += Refresh;
                Device.onSampleReady += OnSamples;
            }
            var result = Device.Start();
            if (result == StartDeviceResult.Success || result == StartDeviceResult.AlreadyRecording)
                _starts++;
            else if (_starts == 0)
                Unsubscribe();
            return result;
        }

        public void Stop()
        {
            if (_starts == 0)
                return;
            if (--_starts == 0)
                Unsubscribe();
            Device.Stop();
        }

        private void Unsubscribe()
        {
            Device.onSampleReady -= OnSamples;
            GamePreferences.VoiceChanged -= Refresh;
            _processor.Reset();
        }

        private void Refresh() => _automaticLevel = _readEnabled();

        private void OnSamples(ArraySegment<float> samples)
        {
            if (samples.Array == null || samples.Count == 0)
                return;
            if (_buffer.Length < samples.Count)
                _buffer = new float[samples.Count];
            Array.Copy(samples.Array, samples.Offset, _buffer, 0, samples.Count);
            var output = new ArraySegment<float>(_buffer, 0, samples.Count);
            _processor.Process(output, frequency, _automaticLevel);
            onSampleReady?.Invoke(output);
        }

        public override string ToString() => Device.ToString();
    }
}
