using System;
using PurrNet.Voice;

namespace DwarfSimulator.UI
{
    // Holds its own recording reference so closing settings leaves voice chat running.
    public sealed class MicrophonePreview : IDisposable
    {
        private IAudioInputSource _input;
        private bool _started;
        private float _peak;
        private bool _receivedSamples;

        public StartDeviceResult Result { get; private set; }
        public bool IsRecording => _started && _input?.isRecording == true;

        public void SetInput(IAudioInputSource input)
        {
            if (ReferenceEquals(_input, input) && IsRecording)
                return;

            Dispose();
            if (input == null)
                return;

            Result = input.Start();
            _started = Result == StartDeviceResult.Success || Result == StartDeviceResult.AlreadyRecording;
            if (!_started)
                return;

            _input = input;
            _input.onSampleReady += OnSamples;
        }

        public float ReadPeak(out bool receivedSamples)
        {
            float peak = _peak;
            receivedSamples = _receivedSamples;
            _peak = 0f;
            _receivedSamples = false;
            return peak;
        }

        private void OnSamples(ArraySegment<float> samples)
        {
            if (samples.Array == null || samples.Count == 0)
                return;

            _receivedSamples = true;
            for (int i = samples.Offset; i < samples.Offset + samples.Count; i++)
                _peak = Math.Max(_peak, Math.Abs(samples.Array[i]));
        }

        public void Dispose()
        {
            if (_input != null)
            {
                _input.onSampleReady -= OnSamples;
                if (_started)
                    _input.Stop();
            }
            _input = null;
            _started = false;
            _peak = 0f;
            _receivedSamples = false;
        }
    }
}
