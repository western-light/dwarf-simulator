using System;

namespace DwarfSimulator.Audio
{
    public sealed class SpeechVoiceProcessor : IDisposable
    {
        private const int ModelRate = 48000;
        private const int FrameSize = 480;
        private readonly Func<ISpeechFrameDenoiser> _createDenoiser;
        private readonly VoiceLevelProcessor _level = new();
        private readonly float[] _inputFrame = new float[FrameSize];
        private readonly float[] _cleanFrame = new float[FrameSize];
        private ISpeechFrameDenoiser _denoiser;
        private Resampler _toModel;
        private Resampler _fromModel;
        private float[] _queue = Array.Empty<float>();
        private int _queued, _read, _write, _framePosition, _frequency;
        private bool _enabled;

        public float GainDb => _level.GainDb;
        public float SpeechProbability { get; private set; }
        public bool SpeechDetected => _level.SpeechActive;
        public bool? NoiseReductionAvailable { get; private set; }

        public SpeechVoiceProcessor(Func<ISpeechFrameDenoiser> createDenoiser) =>
            _createDenoiser = createDenoiser ?? throw new ArgumentNullException(nameof(createDenoiser));

        public void Reset()
        {
            _denoiser?.Dispose();
            _denoiser = null;
            _level.Reset();
            _queued = _read = _write = _framePosition = _frequency = 0;
            _enabled = false;
            NoiseReductionAvailable = null;
            SpeechProbability = 0f;
            Array.Clear(_inputFrame, 0, FrameSize);
            Array.Clear(_cleanFrame, 0, FrameSize);
        }

        public void Dispose() => Reset();

        public void Process(ArraySegment<float> samples, int frequency, bool enabled = true)
        {
            if (samples.Array == null || samples.Count == 0 || frequency <= 0)
                return;
            if (_frequency != frequency || _enabled != enabled)
            {
                Reset();
                _frequency = frequency;
                _enabled = enabled;
                if (enabled)
                {
                    _denoiser = _createDenoiser();
                    NoiseReductionAvailable = _denoiser?.IsAvailable == true;
                    _queue = new float[Math.Max(1024, frequency / 25 + 16)];
                    _toModel = new Resampler(frequency, ModelRate, PushModelSample);
                    _fromModel = new Resampler(ModelRate, frequency, QueueSample);
                }
            }
            if (!enabled)
                return;

            for (int i = samples.Offset; i < samples.Offset + samples.Count; i++)
            {
                float input = float.IsFinite(samples.Array[i]) ? Math.Clamp(samples.Array[i], -1f, 1f) : 0f;
                if (NoiseReductionAvailable != true)
                {
                    // Never silently revert to boosting background noise without a speech detector.
                    samples.Array[i] = Math.Clamp(input, -0.9f, 0.9f);
                    continue;
                }
                _toModel.Push(input);
                if (_queued == 0)
                    samples.Array[i] = 0f; // Initial model framing delay, approximately 10ms.
                else
                {
                    samples.Array[i] = _queue[_read];
                    _read = (_read + 1) % _queue.Length;
                    _queued--;
                }
            }
        }

        private void PushModelSample(float sample)
        {
            _inputFrame[_framePosition++] = sample * 32768f;
            if (_framePosition != FrameSize)
                return;
            _framePosition = 0;
            SpeechProbability = Math.Clamp(_denoiser.ProcessFrame(_inputFrame, _cleanFrame), 0f, 1f);
            for (int i = 0; i < FrameSize; i++)
                _cleanFrame[i] = float.IsFinite(_cleanFrame[i]) ? _cleanFrame[i] / 32768f : 0f;

            bool speech = SpeechProbability >= 0.6f || (_level.SpeechActive && SpeechProbability >= 0.3f);
            _level.Process(new ArraySegment<float>(_cleanFrame), ModelRate, speech);
            for (int i = 0; i < FrameSize; i++)
                _fromModel.Push(_cleanFrame[i]);
        }

        private void QueueSample(float sample)
        {
            if (_queued == _queue.Length)
                throw new InvalidOperationException("Microphone processing queue overflow.");
            _queue[_write] = sample;
            _write = (_write + 1) % _queue.Length;
            _queued++;
        }

        // Continuous phase across callbacks; avoids restarting resampling for every microphone chunk.
        private sealed class Resampler
        {
            private readonly double _step;
            private readonly Action<float> _output;
            private double _next;
            private long _index;
            private float _previous;
            private bool _started;

            public Resampler(int inputRate, int outputRate, Action<float> output)
            {
                _step = inputRate / (double)outputRate;
                _output = output;
            }

            public void Push(float value)
            {
                if (!_started)
                {
                    _started = true;
                    _previous = value;
                    _output(value);
                    _next = _step;
                    return;
                }
                _index++;
                while (_next <= _index + 1e-9)
                {
                    float blend = (float)Math.Clamp(_next - (_index - 1), 0d, 1d);
                    _output(_previous + (value - _previous) * blend);
                    _next += _step;
                }
                _previous = value;
            }
        }
    }
}
