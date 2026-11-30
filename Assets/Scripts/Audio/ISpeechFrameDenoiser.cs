using System;

namespace DwarfSimulator.Audio
{
    public interface ISpeechFrameDenoiser : IDisposable
    {
        bool IsAvailable { get; }
        // Exactly 480 mono samples at 48kHz, in PCM16 float scale.
        // Returns the model's probability of speech, independent of the sound level.
        float ProcessFrame(float[] input, float[] output);
    }
}
