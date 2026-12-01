using DwarfSimulator.UI;
using PurrNet;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DwarfSimulator.Car
{
    public partial class CarPlace
    {
        private const float MaxHornSeconds = 8f;

        private readonly SyncVar<bool> _horn = new();
        private readonly SyncVar<bool> _lights = new();
        private CarHorn _hornEmitter;
        private CarHeadlights _headlights;
        private InputAction _hornAction;
        private InputAction _lightsAction;
        private bool _hornHeld;
        private PlayerID? _hornPlayer;
        private float _hornStartedAt;

        private void InitializeSignals()
        {
            if (!TryGetComponent(out _hornEmitter))
                _hornEmitter = gameObject.AddComponent<CarHorn>();
            if (!TryGetComponent(out _headlights))
                _headlights = gameObject.AddComponent<CarHeadlights>();
        }

        private void SubscribeSignals()
        {
            _headlights.Build(_car);
            _hornAction = InputSystem.actions?.FindAction("Horn");
            _lightsAction = InputSystem.actions?.FindAction("Headlights");
            _hornHeld = false;
            _hornPlayer = null;
            _horn.onChanged += OnHornChanged;
            _lights.onChanged += OnLightsChanged;
            OnHornChanged(_horn.value);
            OnLightsChanged(_lights.value);
        }

        private void UnsubscribeSignals()
        {
            _horn.onChanged -= OnHornChanged;
            _lights.onChanged -= OnLightsChanged;
            _hornEmitter.SetActive(false);
            _headlights.SetOn(false);
        }

        private void OnHornChanged(bool on)
        {
            _hornEmitter.SetActive(on);
        }

        private void OnLightsChanged(bool on)
        {
            _headlights.SetOn(on);
        }

        private void ReadSignalInput(bool seated)
        {
            bool usable = seated && !LocalGameplayInput.Blocked;
            bool wantHorn = usable && _hornAction != null && _hornAction.IsPressed();
            if (wantHorn != _hornHeld)
            {
                _hornHeld = wantHorn;
                SetHornRpc(wantHorn);
            }
            if (usable && _lightsAction != null && _lightsAction.WasPressedThisFrame())
                ToggleLightsRpc();
        }

        private void UpdateServerSignals()
        {
            if (!_horn.value)
                return;
            bool holderSeated = _hornPlayer.HasValue && _seats.value.Contains(_hornPlayer.Value);
            if (holderSeated && Time.time - _hornStartedAt <= MaxHornSeconds)
                return;
            _horn.value = false;
            _hornPlayer = null;
        }

        [ServerRpc(requireOwnership: false)]
        private void SetHornRpc(bool pressed, RPCInfo info = default)
        {
            if (pressed)
            {
                if (!_seats.value.Contains(info.sender) || _horn.value)
                    return;
                _hornPlayer = info.sender;
                _hornStartedAt = Time.time;
                _horn.value = true;
                return;
            }
            if (_horn.value && _hornPlayer == info.sender)
            {
                _horn.value = false;
                _hornPlayer = null;
            }
        }

        [ServerRpc(requireOwnership: false)]
        private void ToggleLightsRpc(RPCInfo info = default)
        {
            if (!_seats.value.Contains(info.sender))
                return;
            _lights.value = !_lights.value;
        }
    }
}
