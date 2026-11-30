using System;

namespace DwarfSimulator.Audio
{
    // Sender-side processing: removes low rumble, levels speech, then limits peaks.
    // No Unity calls or allocations; can also process the settings microphone preview.
    public sealed class VoiceLevelProcessor
    {
        private const float TargetRms = 0.12f;
        private const float MinimumSpeechRms = 0.000001f;
        private const float MaxGain = 31.6227766f; // +30 dB, bounded for very quiet microphones.
        private const float PeakCeiling = 0.9f;
        private float _gain = 1f;
        private float _gate;
        private float _level;
        private float _hold;
        private float _silence;
        private float _previousInput;
        private float _previousOutput;
        private int _frequency;
        private bool _hasSpeech;
        private bool _enabled = true;

        public float GainDb => (float)(20 * Math.Log10(Math.Max(_gain, 1e-10f)));
        public bool SpeechActive => _hold > 0f;

        public void Reset()
        {
            _gain = 1f;
            _gate = _level = _hold = _silence = 0f;
            _previousInput = _previousOutput = 0f;
            _frequency = 0;
            _hasSpeech = false;
        }

        public void Process(ArraySegment<float> samples, int frequency, bool speechDetected, bool enabled = true)
        {
            if (_enabled != enabled || _frequency != frequency)
            {
                Reset();
                _enabled = enabled;
                _frequency = frequency;
            }
            if (!enabled || samples.Array == null || samples.Count == 0 || frequency <= 0)
                return;

            var data = samples.Array;
            float highPass = (float)Math.Exp(-2 * Math.PI * 80 / frequency);
            int end = samples.Offset + samples.Count;
            int window = Math.Max(1, frequency / 100);
            for (int start = samples.Offset; start < end; start += window)
            {
                int count = Math.Min(window, end - start);
                double sum = 0;
                float peak = 0f;
                for (int i = start; i < start + count; i++)
                {
                    float input = float.IsFinite(data[i]) ? data[i] : 0f;
                    float clean = highPass * (_previousOutput + input - _previousInput);
                    _previousInput = input;
                    _previousOutput = clean;
                    data[i] = clean;
                    sum += (double)clean * clean;
                    peak = Math.Max(peak, Math.Abs(clean));
                }

                float rms = (float)Math.Sqrt(sum / count);
                float dt = count / (float)frequency;
                float desiredGain = _gain;
                if (speechDetected && rms >= MinimumSpeechRms)
                {
                    _hold = 0.18f;
                    _silence = 0f;
                    float follow = Smooth(dt, rms > _level ? 0.02f : 0.25f);
                    _level = _hasSpeech ? _level + (rms - _level) * follow : rms;
                    desiredGain = Math.Clamp(TargetRms / Math.Max(_level, MinimumSpeechRms), 0.1f, MaxGain);
                }
                else
                {
                    _hold = Math.Max(0f, _hold - dt);
                    _silence += dt;
                    // Freeze gain during pauses instead of boosting room noise.
                    if (_silence > 1f)
                    {
                        _hasSpeech = false;
                        desiredGain = 1f;
                    }
                }

                float gainTime = !_hasSpeech && speechDetected && rms >= MinimumSpeechRms ? 0.01f :
                    desiredGain < _gain ? 0.035f : 0.45f;
                float nextGain = _gain + (desiredGain - _gain) * Smooth(dt, gainTime);
                float headroom = peak > 0f ? PeakCeiling / peak : MaxGain;
                float previousGain = Math.Min(_gain, headroom);
                nextGain = Math.Min(nextGain, headroom);
                float nextGate = _gate + ((_hold > 0f ? 1f : 0f) - _gate) * Smooth(dt, _hold > 0f ? 0.005f : 0.08f);

                for (int i = 0; i < count; i++)
                {
                    float blend = (i + 1f) / count;
                    float gain = previousGain + (nextGain - previousGain) * blend;
                    float gate = _gate + (nextGate - _gate) * blend;
                    data[start + i] = Math.Clamp(data[start + i] * gain * gate, -PeakCeiling, PeakCeiling);
                }
                _gain = nextGain;
                _gate = nextGate;
                if (speechDetected && rms >= MinimumSpeechRms)
                    _hasSpeech = true;
            }
        }

        private static float Smooth(float dt, float seconds) => (float)(1 - Math.Exp(-dt / seconds));
    }
}
