using DwarfSimulator.Audio;
using PurrNet;
using PurrNet.Packing;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public partial class CarPlace
    {
        public struct CarAudioState : IPackedAuto
        {
            public byte Speed;
            public byte Revs;
            public byte Skid;
            public bool Running;
            public bool Grounded;
        }

        private readonly SyncVar<CarAudioState> _audioState = new();
        private CarSoundEmitter _soundEmitter;
        private float _nextAudioState;
        private float _nextCollisionSound;
        private bool _engineWasRunning;

        private void UpdateAudio()
        {
            bool engineStarted = false;
            if (isServer && Time.unscaledTime >= _nextAudioState)
            {
                _nextAudioState = Time.unscaledTime + 0.1f;
                float speed = _car.Velocity.magnitude;
                bool grounded = false;
                foreach (var wheel in _car.Wheels)
                    grounded |= wheel.Grounded;
                var seats = _seats.value;
                bool running = seats.Top.HasValue || seats.Bottom.HasValue || speed > 0.5f;
                float skid = grounded && speed > 2f
                    ? Mathf.Max(Mathf.InverseLerp(8f, 35f, Mathf.Abs(_car.SlipAngle)), _brake.value * Mathf.InverseLerp(3f, 12f, speed))
                    : 0f;
                _audioState.value = new CarAudioState
                {
                    Speed = (byte)Mathf.Clamp(Mathf.RoundToInt(speed * 2f), 0, 255),
                    Revs = (byte)Mathf.RoundToInt(Mathf.Clamp01(_car.MotorRevolutionRate) * 255f),
                    Skid = (byte)Mathf.RoundToInt(Mathf.Clamp01(skid) * 255f),
                    Running = running,
                    Grounded = grounded
                };
                engineStarted = running && !_engineWasRunning;
                _engineWasRunning = running;
            }
            _soundEmitter.SetState(_audioState.value, _throttle.value);
            _tireTracks.SetBrake(_brake.value);
            if (engineStarted)
                PlayCarSound(GameSound.EngineStart, transform.position);
        }

        internal void OnCarCollision(Collision collision)
        {
            if (!isSpawned || !isServer || collision.contactCount == 0)
                return;
            var contact = collision.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            CrushPlayer(collision, speed);
            if (speed >= CarDamage.IgnoreBelowSpeed)
                ApplyImpact(collision, speed);
            if (Time.unscaledTime < _nextCollisionSound || speed < 2.5f)
                return;
            _nextCollisionSound = Time.unscaledTime + 0.3f;
            PlayCarSound(GameSound.CarImpact, contact.point, Mathf.Clamp(speed / 14f, 0.3f, 1f));
        }

        private void CrushPlayer(Collision collision, float impactSpeed)
        {
            Player.Player victim = collision.collider.GetComponentInParent<Player.Player>();
            if (victim == null || victim.IsSeated || victim.IsDead || !Player.PlayerDeathRules.IsCrushing(impactSpeed))
                return;
            victim.Shatter(_lastFrameVelocity * 0.6f);
        }

        private void PlayCarSound(GameSound sound, Vector3 position, float strength = 1f)
        {
            if (isServer)
                CarSoundObserversRpc((byte)sound, position, (ushort)Random.Range(0, 65536), strength);
        }

        [ObserversRpc]
        private void CarSoundObserversRpc(byte soundId, Vector3 position, ushort seed, float strength)
        {
            GameAudio.Play((GameSound)soundId, position, seed, strength);
        }
    }
}
