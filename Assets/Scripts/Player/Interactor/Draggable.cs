using System.Collections.Generic;
using DwarfSimulator.UI;
using PurrNet;
using PurrNet.Packing;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace DwarfSimulator.Player.Interactor
{
    [RequireComponent(typeof(Interactable), typeof(Rigidbody), typeof(NetworkTransform))]
    public class Draggable : NetworkBehaviour, IInteractionAvailability, IInteractionLabel
    {
        public struct HoldState : IPackedAuto
        {
            public PlayerID? Holder;
        }

        private static readonly List<Draggable> Instances = new List<Draggable>();

        [Header("Body")]
        [SerializeField, Min(1f)] private float mass = 150f;
        [SerializeField] private bool freezeRotation = true;
        [SerializeField, Range(0f, 1f)] private float slideFriction = 0.02f;

        [Header("Drag")]
        [SerializeField, Min(0.1f)] private float maxSpeed = 4f;
        [SerializeField, Min(0.1f)] private float acceleration = 10f;
        [SerializeField, Min(0.1f)] private float followGain = 6f;
        [SerializeField, Range(0.05f, 1f)] private float holderSpeedMultiplier = 0.5f;

        [SerializeField, Min(0f)] private float gripGap = 0.24f;
        [SerializeField, Min(0f)] private float approachSeconds = 3f;

        [Header("Release")]
        [SerializeField, Min(0.1f)] private float breakDistance = 1.6f;
        [SerializeField, Min(0.05f)] private float breakDelay = 0.5f;
        [SerializeField, Min(0f)] private float reachTolerance = 1.5f;

        private readonly SyncVar<HoldState> _state = new();

        private Interactable _interactable;
        private Rigidbody _body;
        private Collider[] _colliders;
        private InputAction _releaseAction;
        private Vector3 _grabOffset;
        private float _strainedFor;
        private float _approachUntil;
        private Player _ignoredPlayer;
        private Collider[] _ignoredColliders;

        public static IReadOnlyList<Draggable> All => Instances;

        public float HolderSpeedMultiplier => holderSpeedMultiplier;
        public Vector3 FocusPoint => _body.worldCenterOfMass;
        public bool IsHeld => _state.value.Holder.HasValue;

        public static Draggable FindHeldBy(PlayerID player)
        {
            foreach (Draggable item in Instances)
                if (item != null && item._state.value.Holder == player)
                    return item;
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instances.Clear();

        public static Vector3 DriveVelocityChange(Vector3 error, Vector3 velocity, float gain, float speedLimit,
            float accelerationLimit, float deltaTime)
        {
            error.y = 0f;
            Vector3 wanted = Vector3.ClampMagnitude(error * gain, speedLimit);
            Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
            return Vector3.ClampMagnitude(wanted - horizontal, accelerationLimit * deltaTime);
        }

        private void Awake()
        {
            Instances.Add(this);
            _interactable = GetComponent<Interactable>();
            _body = GetComponent<Rigidbody>();
            _body.mass = mass;
            _body.isKinematic = true;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (freezeRotation)
                _body.constraints = RigidbodyConstraints.FreezeRotation;

            var slide = new PhysicsMaterial("Draggable Slide")
            {
                dynamicFriction = slideFriction,
                staticFriction = slideFriction,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            _colliders = GetComponentsInChildren<Collider>(true);
            foreach (Collider collider in _colliders)
            {
                if (collider is MeshCollider mesh && !mesh.convex)
                    mesh.convex = true;
                if (!collider.isTrigger)
                    collider.sharedMaterial = slide;
            }

            var grab = new Choice
            {
                Name = "Grab",
                Color = Color.white,
                Default = true,
                OnInteract = new UnityEvent<Player>()
            };
            grab.OnInteract.AddListener(Toggle);
            _interactable.AddChoice(grab);
        }

        protected override void OnDestroy()
        {
            Instances.Remove(this);
            base.OnDestroy();
        }

        protected override void OnSpawned()
        {
            base.OnSpawned();
            _releaseAction = InputSystem.actions?.FindAction("Crouch");
            _state.onChanged += OnStateChanged;
            OnStateChanged(_state.value);
        }

        protected override void OnDespawned()
        {
            _state.onChanged -= OnStateChanged;
            base.OnDespawned();
        }

        private void OnStateChanged(HoldState state)
        {
            _interactable.SetGlowSuppressed(state.Holder.HasValue);
            bool simulated = isServer && state.Holder.HasValue;
            if (_body.isKinematic != !simulated)
            {
                if (simulated)
                {
                    _body.isKinematic = false;
                    _body.linearVelocity = Vector3.zero;
                    _body.angularVelocity = Vector3.zero;
                }
                else
                    _body.isKinematic = true;
            }
        }

        public string UnavailableReason(int choiceIndex, Player player)
        {
            if (!isSpawned)
                return "Unavailable";
            PlayerID? holder = _state.value.Holder;
            if (!holder.HasValue || (player != null && player.owner == holder))
                return null;
            return "Already being moved";
        }

        public string ChoiceName(int choiceIndex, Player player, string defaultName) =>
            player != null && player.owner.HasValue && _state.value.Holder == player.owner ? "Release" : defaultName;

        private void Toggle(Player player)
        {
            if (player == null || !player.isOwner || !isSpawned)
                return;
            if (_state.value.Holder == player.owner)
                ReleaseRpc();
            else
                GrabRpc();
        }

        private void Update()
        {
            if (isSpawned)
                SyncHolderCollision();
            if (!isSpawned || LocalGameplayInput.Blocked || _releaseAction == null ||
                !_releaseAction.WasPressedThisFrame())
                return;
            PlayerID? holder = _state.value.Holder;
            if (holder.HasValue && Player.TryGetPlayer(holder.Value, out Player player) && player.isOwner &&
                !player.IsSeated)
                ReleaseRpc();
        }

        [ServerRpc(requireOwnership: false)]
        private void GrabRpc(RPCInfo info = default)
        {
            if (_state.value.Holder.HasValue || !Player.TryGetPlayer(info.sender, out Player player))
                return;
            if (player.IsSeated || player.IsDead || !IsInReach(player))
                return;

            Draggable previous = FindHeldBy(info.sender);
            if (previous != null)
                previous.ServerRelease();

            Vector3 origin = player.transform.position;
            Vector3 chest = origin + Vector3.up * 0.2f;
            Vector3 toSurface = ClosestSurfacePoint(chest) - chest;
            toSurface.y = 0f;
            float distance = toSurface.magnitude;
            Vector3 offset = _body.position - origin;
            offset.y = 0f;
            if (distance > 0.001f)
                offset -= toSurface / distance * (distance - gripGap);
            _grabOffset = offset;
            _strainedFor = 0f;
            _approachUntil = Time.time + approachSeconds;
            _state.value = new HoldState { Holder = info.sender };
        }

        [ServerRpc(requireOwnership: false)]
        private void ReleaseRpc(RPCInfo info = default)
        {
            if (_state.value.Holder == info.sender)
                ServerRelease();
        }

        public void ServerRelease()
        {
            if (!isServer || !_state.value.Holder.HasValue)
                return;
            _body.linearVelocity = Vector3.zero;
            _state.value = new HoldState();
        }

        private void FixedUpdate()
        {
            if (!isSpawned || !isServer)
                return;
            PlayerID? holder = _state.value.Holder;
            if (!holder.HasValue)
                return;

            if (!Player.TryGetPlayer(holder.Value, out Player player) || !player.isSpawned || player.IsSeated ||
                player.IsDead)
            {
                ServerRelease();
                return;
            }

            Vector3 target = player.transform.position + _grabOffset;
            Vector3 error = target - _body.position;
            error.y = 0f;

            if (error.magnitude > breakDistance && Time.time >= _approachUntil)
            {
                _strainedFor += Time.fixedDeltaTime;
                if (_strainedFor >= breakDelay)
                {
                    ServerRelease();
                    return;
                }
            }
            else
                _strainedFor = 0f;

            Vector3 change = DriveVelocityChange(error, _body.linearVelocity, followGain, maxSpeed, acceleration,
                Time.fixedDeltaTime);
            _body.AddForce(change, ForceMode.VelocityChange);
        }

        public Vector3 ClosestSurfacePoint(Vector3 from)
        {
            Vector3 best = from;
            float bestSqr = float.PositiveInfinity;
            foreach (Collider collider in _colliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger)
                    continue;
                Vector3 point = collider.ClosestPoint(from);
                float sqr = (point - from).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = point;
                }
            }
            return best;
        }

        public Vector3 GripPoint(Vector3 from)
        {
            Vector3 surface = ClosestSurfacePoint(from);
            Vector3 away = from - surface;
            return away.sqrMagnitude > 1e-6f ? surface + away.normalized * 0.02f : surface;
        }

        private void SyncHolderCollision()
        {
            Player wanted = null;
            PlayerID? holder = _state.value.Holder;
            if (holder.HasValue)
                Player.TryGetPlayer(holder.Value, out wanted);
            if (wanted == _ignoredPlayer)
                return;
            SetHolderCollision(false);
            _ignoredPlayer = wanted;
            SetHolderCollision(true);
        }

        private void SetHolderCollision(bool ignore)
        {
            if (ignore)
                _ignoredColliders = _ignoredPlayer != null ? _ignoredPlayer.GetComponentsInChildren<Collider>(true) : null;
            if (_ignoredColliders == null)
                return;
            foreach (Collider theirs in _ignoredColliders)
            {
                if (theirs == null)
                    continue;
                foreach (Collider mine in _colliders)
                    if (mine != null)
                        Physics.IgnoreCollision(mine, theirs, ignore);
            }
            if (!ignore)
                _ignoredColliders = null;
        }

        private bool IsInReach(Player player)
        {
            if (!player.TryGetComponent(out PlayerInteract interaction))
                return false;
            Vector3 origin = player.transform.position + Vector3.up * 0.8f;
            float best = float.PositiveInfinity;
            foreach (Collider collider in _colliders)
                if (collider != null && collider.enabled && !collider.isTrigger)
                    best = Mathf.Min(best, Vector3.Distance(origin, collider.ClosestPoint(origin)));
            return best <= interaction.InteractDistance + reachTolerance;
        }
    }
}
