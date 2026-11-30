using DwarfSimulator.Audio;
using UnityEngine;

namespace DwarfSimulator.Player
{
    [DisallowMultipleComponent]
    public sealed class PlayerSoundEmitter : MonoBehaviour
    {
        private Player _player;
        private PlayerMouvement _movement;
        private Rigidbody _body;
        private GnomeAvatar _avatar;
        private readonly FootstepCadence _cadence = new();
        private Vector3 _lastPosition;
        private bool _initialized;
        private bool _wasGrounded;
        private float _airTime;
        private float _fallSpeed;
        private float _nextImpact;

        private void Awake()
        {
            _player = GetComponent<Player>();
            _movement = GetComponent<PlayerMouvement>();
            _body = GetComponent<Rigidbody>();
            _avatar = GetComponent<GnomeAvatar>();
        }

        private void FixedUpdate()
        {
            if (!_player.isSpawned || !_player.isOwner || !_movement || !_movement.enabled || _player.IsSeated)
            {
                _initialized = false;
                _cadence.Reset();
                return;
            }
            Vector3 position = transform.position;
            bool grounded = _movement.CheckGround(out var normal) && _body.linearVelocity.y < 1f;
            if (!_initialized)
            {
                _initialized = true;
                _lastPosition = position;
                _wasGrounded = grounded;
                _airTime = 0f;
                _fallSpeed = 0f;
                return;
            }

            Vector3 delta = position - _lastPosition;
            _lastPosition = position;
            if (delta.sqrMagnitude > 4f)
            {
                _cadence.Reset();
                _wasGrounded = grounded;
                _airTime = 0f;
                _fallSpeed = 0f;
                return;
            }
            var surface = SurfaceAudio.Resolve(_movement.GroundCollider);
            if (!grounded)
            {
                if (_wasGrounded && _body.linearVelocity.y > 1f)
                    _player.PlayMovementSound(GameSound.Jump, position, 0.65f);
                _airTime += Time.fixedDeltaTime;
                _fallSpeed = Mathf.Max(_fallSpeed, -_body.linearVelocity.y);
            }
            else
            {
                if (!_wasGrounded && _airTime > 0.12f && _fallSpeed > 1.5f)
                {
                    _player.PlayMovementSound(GameSound.Land, position, Mathf.Clamp(_fallSpeed / 10f, 0.35f, 1f));
                    _cadence.Reset();
                }
                _airTime = 0f;
                _fallSpeed = 0f;
            }
            bool walking = grounded && _wasGrounded && (!_avatar || !_avatar.IsRagdolled) &&
                Vector3.Angle(normal, Vector3.up) <= _movement.MaxWalkableSlopeAngle;
            if (_cadence.Advance(Vector3.ProjectOnPlane(delta, normal).magnitude,
                _movement.IsRunning, walking, Time.fixedDeltaTime))
                _player.PlayMovementSound(SurfaceAudio.Step(surface), position, _movement.IsRunning ? 1f : 0.7f);
            _wasGrounded = grounded;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!_player.isSpawned || !_player.isOwner || _player.IsSeated ||
                Time.unscaledTime < _nextImpact || collision.contactCount == 0)
                return;
            var contact = collision.GetContact(0);
            // Grounded walking and normal jump landings have their own quieter sounds.
            if (contact.normal.y > 0.6f && (!_avatar || !_avatar.IsRagdolled))
                return;
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (speed < 3f)
                return;
            _nextImpact = Time.unscaledTime + 0.35f;
            _player.PlayMovementSound(GameSound.BodyImpact, transform.position, Mathf.Clamp01(speed / 10f));
        }
    }
}
