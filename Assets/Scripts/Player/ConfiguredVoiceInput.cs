using System;
using DwarfSimulator.UI;
using PurrNet.Voice;

namespace DwarfSimulator.Player
{
    public sealed class ConfiguredVoiceInput : InputProvider
    {
        private IAudioInputSource _input;
        public override IAudioInputSource input => _input;
        public override event Action onDeviceChanged;

        public static IAudioInputSource SelectedInput()
        {
            if (!GamePreferences.MicrophoneEnabled)
                return null;

            var devices = AudioDevices.devices;
            foreach (var device in devices)
                if (device.device.id == GamePreferences.Microphone)
                    return device;

            return devices.Count > 0 ? devices[0] : null;
        }

        public override void Init(PurrVoicePlayer voice) => ChangeInput(SelectedInput());

        public override void ChangeInput(IAudioInputSource newInput)
        {
            if (ReferenceEquals(input, newInput))
                return;
            _input = newInput;
            onDeviceChanged?.Invoke();
        }

        public override void Cleanup()
        {
            input?.Stop();
            ChangeInput(null);
        }
    }
}
