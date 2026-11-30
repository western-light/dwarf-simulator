using System;
using DwarfSimulator.Audio;
using PurrNet.Voice;

namespace DwarfSimulator.UI
{
    public sealed class RnNoiseSpeechDenoiser : ISpeechFrameDenoiser
    {
        private IntPtr _state;
        public bool IsAvailable => _state != IntPtr.Zero;

        public RnNoiseSpeechDenoiser()
        {
            try { _state = RNNoiseNative.Create(); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (BadImageFormatException) { }
        }

        public float ProcessFrame(float[] input, float[] output) =>
            RNNoiseNative.ProcessFrame(_state, output, input);

        public void Dispose()
        {
            if (_state == IntPtr.Zero)
                return;
            RNNoiseNative.Destroy(_state);
            _state = IntPtr.Zero;
            GC.SuppressFinalize(this);
        }

        ~RnNoiseSpeechDenoiser() => Dispose();
    }
}
