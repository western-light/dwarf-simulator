using DwarfSimulator.UI;
using PurrNet.Voice;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DwarfSimulator.Player
{
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerVoiceSettings : MonoBehaviour
    {
        [SerializeField] private PurrVoicePlayer _voice;
        [SerializeField] private ConfiguredVoiceInput _input;
        [SerializeField] private AudioSource _audio;
        private InputAction _talk;
        private bool _refreshDevice;

        private void OnEnable()
        {
            _talk = GamePreferences.Gameplay?.FindAction("PushToTalk");
            _voice.muted = true;
            GamePreferences.VoiceChanged += Refresh;
            AudioDevices.onDevicesChanged += Refresh;
            AudioDevices.onPermissionChanged += OnPermissionChanged;
            Refresh();
        }

        private void OnDisable()
        {
            GamePreferences.VoiceChanged -= Refresh;
            AudioDevices.onDevicesChanged -= Refresh;
            AudioDevices.onPermissionChanged -= OnPermissionChanged;
            _voice.muted = true;
        }

        private void OnPermissionChanged(bool _) => Refresh();

        private void Refresh()
        {
            _audio.volume = GamePreferences.VoiceVolume;
            _refreshDevice = true;
        }

        private void Update()
        {
            if (!_voice.isLocalVoiceOwner || !_voice.isController)
            {
                _voice.muted = false;
                return;
            }

            AudioDevices.QueryDevicesUnity();
            _voice.muted = !GamePreferences.MicrophoneEnabled ||
                (GamePreferences.PushToTalk && (LocalGameplayInput.Blocked || _talk?.IsPressed() != true));
            if (!_refreshDevice)
                return;

            _refreshDevice = false;
            var device = ConfiguredVoiceInput.SelectedInput();
            if (!ReferenceEquals(_input.input, device))
                _voice.ChangeMicrophone(device);
        }
    }
}
