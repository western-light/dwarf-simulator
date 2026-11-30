using DwarfSimulator.Audio;
using UnityEngine;

namespace DwarfSimulator.Car
{
    [DisallowMultipleComponent]
    public sealed class CarSoundEmitter : MonoBehaviour
    {
        private CarPlace _car;
        private GameAudio.Loop _engine;
        private GameAudio.Loop _rolling;
        private GameAudio.Loop _skid;

        private void Awake() => _car = GetComponent<CarPlace>();

        public void SetState(CarPlace.CarAudioState state, float throttle)
        {
            if (!isActiveAndEnabled)
                return;
            _engine ??= GameAudio.CreateLoop(GameSound.EngineLoop, transform);
            _rolling ??= GameAudio.CreateLoop(GameSound.RollingLoop, transform);
            _skid ??= GameAudio.CreateLoop(GameSound.SkidLoop, transform);
            float speed = state.Speed * 0.5f;
            float revs = state.Revs / 255f;
            _engine?.Set(state.Running ? 0.3f + throttle * 0.45f + revs * 0.25f : 0f, 0.65f + revs * 1.65f);
            _rolling?.Set(state.Grounded ? Mathf.InverseLerp(0.5f, 24f, speed) : 0f, 0.7f + Mathf.Clamp01(speed / 35f));
            _skid?.Set(state.Skid / 255f, 0.85f + Mathf.Clamp01(speed / 45f) * 0.3f);
        }

        private void OnCollisionEnter(Collision collision) => _car.OnCarCollision(collision);

        private void OnDisable()
        {
            _engine?.Dispose();
            _rolling?.Dispose();
            _skid?.Dispose();
            _engine = _rolling = _skid = null;
        }
    }
}
