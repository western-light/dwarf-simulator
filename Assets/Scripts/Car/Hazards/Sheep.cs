using DwarfSimulator.Audio;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Car
{
    [RequireComponent(typeof(Rigidbody), typeof(Collider), typeof(NetworkTransform))]
    public sealed class Sheep : NetworkBehaviour
    {
        private enum State { Graze, Wander, Flee, Knocked }

        [Header("Wandering")]
        [SerializeField, Min(0.5f)] private float wanderRadius = 10f;
        [SerializeField, Min(0f)] private float walkSpeed = 1.1f;
        [SerializeField] private Vector2 grazeSeconds = new Vector2(2f, 6f);

        [Header("Panic")]
        [SerializeField, Min(0f)] private float fleeSpeed = 5.5f;
        [SerializeField, Min(0f)] private float carFearRadius = 16f;
        [SerializeField, Min(0f)] private float carFearSpeed = 3f;
        [SerializeField, Min(0f)] private float hornFearRadius = 30f;
        [SerializeField, Min(0f)] private float playerFearRadius = 5f;
        [SerializeField, Min(0.1f)] private float calmSeconds = 2.5f;

        [Header("Impact")]
        [SerializeField, Min(0.5f)] private float mass = 40f;
        [SerializeField, Min(0f)] private float hitSpeed = 3f;
        [SerializeField, Min(0f)] private float knockSeconds = 2.5f;
        [SerializeField, Min(0f)] private float launchBoost = 1.4f;
        [SerializeField, Min(0f)] private float turnSpeed = 240f;
        [SerializeField, Min(0.1f)] private float acceleration = 8f;

        private const float ThreatScanInterval = 0.4f;

        private static readonly int IdleState = Animator.StringToHash("idle");
        private static readonly int WalkState = Animator.StringToHash("walk_forward");
        private static readonly int RunState = Animator.StringToHash("run_forward");

        private Rigidbody _body;
        private Animator _animator;
        private Vector3 _lastPosition;
        private float _visualSpeed;
        private int _playing;
        private Vector3 _home;
        private Vector3 _target;
        private Vector3 _threat;
        private State _state;
        private float _stateUntil;
        private float _nextScan;
        private float _panicUntil;
        private static CarPlace[] _cars = new CarPlace[0];
        private static Player.Player[] _players = new Player.Player[0];
        private static float _nextRefresh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _cars = new CarPlace[0];
            _players = new Player.Player[0];
            _nextRefresh = 0f;
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.mass = mass;
            _animator = GetComponentInChildren<Animator>();
            if (_animator != null)
                _animator.applyRootMotion = false;
        }

        private void Update()
        {
            if (_animator == null || !isSpawned)
                return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            _lastPosition = transform.position;
            _visualSpeed = Mathf.Lerp(_visualSpeed, delta.magnitude / dt, 1f - Mathf.Exp(-8f * dt));

            int wanted = _visualSpeed < 0.25f ? IdleState : _visualSpeed < 3f ? WalkState : RunState;
            if (wanted == _playing)
                return;
            _playing = wanted;
            _animator.CrossFadeInFixedTime(wanted, 0.2f);
        }

        protected override void OnSpawned()
        {
            _body.isKinematic = !isServer;
            _body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            _home = transform.position;
            _lastPosition = transform.position;
            Enter(State.Graze);
        }

        private void FixedUpdate()
        {
            if (!isSpawned || !isServer)
                return;

            float now = Time.time;
            if (now >= _nextScan)
            {
                _nextScan = now + ThreatScanInterval;
                ScanThreats();
            }

            if (_state == State.Knocked)
            {
                if (now >= _stateUntil)
                    Recover();
                return;
            }

            if (now < _panicUntil && _state != State.Flee)
                Enter(State.Flee);
            else if (now >= _panicUntil && _state == State.Flee)
                Enter(State.Graze);

            switch (_state)
            {
                case State.Graze:
                    Steer(Vector3.zero, 0f);
                    if (now >= _stateUntil)
                        Enter(State.Wander);
                    break;
                case State.Wander:
                    Vector3 toTarget = _target - transform.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude < 1f || now >= _stateUntil)
                        Enter(State.Graze);
                    else
                        Steer(toTarget.normalized, walkSpeed);
                    break;
                case State.Flee:
                    Vector3 away = transform.position - _threat;
                    away.y = 0f;
                    if (away.sqrMagnitude < 0.01f)
                        away = transform.forward;
                    Steer(away.normalized, fleeSpeed);
                    break;
            }
        }

        private void Enter(State state)
        {
            _state = state;
            switch (state)
            {
                case State.Graze:
                    _stateUntil = Time.time + Random.Range(grazeSeconds.x, grazeSeconds.y);
                    break;
                case State.Wander:
                    Vector2 offset = Random.insideUnitCircle * wanderRadius;
                    _target = _home + new Vector3(offset.x, 0f, offset.y);
                    _stateUntil = Time.time + 12f;
                    break;
            }
        }

        private void Steer(Vector3 direction, float speed)
        {
            Vector3 velocity = _body.linearVelocity;
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            Vector3 wanted = direction * speed;
            flat = Vector3.MoveTowards(flat, wanted, acceleration * Time.fixedDeltaTime);
            _body.linearVelocity = new Vector3(flat.x, velocity.y, flat.z);

            if (direction.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(direction, Vector3.up);
                _body.MoveRotation(Quaternion.RotateTowards(_body.rotation, look, turnSpeed * Time.fixedDeltaTime));
            }
        }

        private void ScanThreats()
        {
            if (Time.time >= _nextRefresh)
            {
                _nextRefresh = Time.time + 1f;
                _cars = FindObjectsByType<CarPlace>();
                _players = FindObjectsByType<Player.Player>();
            }

            Vector3 position = transform.position;
            bool scared = false;
            foreach (CarPlace car in _cars)
            {
                if (car == null)
                    continue;
                Vector3 offset = position - car.transform.position;
                float distance = offset.magnitude;
                bool moving = car.Body.linearVelocity.magnitude >= carFearSpeed;
                bool honking = car.TryGetComponent(out CarHorn horn) && horn.Sounding;
                if ((moving && distance <= carFearRadius) || (honking && distance <= hornFearRadius))
                {
                    _threat = car.transform.position;
                    scared = true;
                }
            }
            foreach (Player.Player player in _players)
            {
                if (player == null || player.IsSeated)
                    continue;
                if ((position - player.transform.position).sqrMagnitude <= playerFearRadius * playerFearRadius)
                {
                    _threat = player.transform.position;
                    scared = true;
                }
            }
            if (scared)
                _panicUntil = Time.time + calmSeconds;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!isSpawned || !isServer || _state == State.Knocked)
                return;
            Rigidbody other = collision.rigidbody;
            if (other == null || !other.TryGetComponent(out CarPlace car))
                return;
            float speed = collision.relativeVelocity.magnitude;
            if (speed < hitSpeed)
                return;

            Vector3 direction = (transform.position - car.transform.position);
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.01f ? direction.normalized : car.transform.forward;
            Knock(direction, speed);
        }

        private void Knock(Vector3 direction, float speed)
        {
            _state = State.Knocked;
            _stateUntil = Time.time + knockSeconds;
            _body.constraints = RigidbodyConstraints.None;
            _body.linearDamping = 0.6f;
            _body.angularDamping = 0.5f;
            _body.linearVelocity = direction * speed * launchBoost + Vector3.up * Mathf.Clamp(speed * 0.45f, 2f, 8f);
            _body.angularVelocity = Random.insideUnitSphere * Mathf.Clamp(speed, 3f, 12f);
            KnockObserversRpc(transform.position, (ushort)Random.Range(0, 65536), Mathf.Clamp01(speed / 14f));
        }

        private void Recover()
        {
            Vector3 euler = _body.rotation.eulerAngles;
            _body.linearDamping = 0f;
            _body.angularDamping = 0.05f;
            _body.angularVelocity = Vector3.zero;
            _body.rotation = Quaternion.Euler(0f, euler.y, 0f);
            _body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            _home = transform.position;
            _panicUntil = Time.time + calmSeconds;
            Enter(State.Graze);
        }

        [ObserversRpc]
        private void KnockObserversRpc(Vector3 position, ushort seed, float strength)
        {
            GameAudio.Play(GameSound.BodyImpact, position, seed, Mathf.Max(0.4f, strength));
        }
    }
}
