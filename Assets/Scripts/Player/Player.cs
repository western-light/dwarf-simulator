using PurrNet;
using UnityEngine;
using DwarfSimulator.Player.Interactor;
using DwarfSimulator.UI;

namespace DwarfSimulator.Player
{
    [RequireComponent(typeof(NetworkTransform), typeof(Rigidbody), typeof(Collider))]
    [RequireComponent(typeof(PlayerCustomisationLoader))]
    public partial class Player : PlayerIdentity<Player>
    {
        private Collider _collider;
        private Rigidbody _rigidbody;
        private NetworkTransform _networkTransform;
        private PlayerCustomisationLoader _customisationLoader;
        private GnomeAvatar _avatar;
        private readonly SyncVar<PlayerCustomisation> _customisation = new(ownerAuth: true);
        private readonly SyncVar<string> _displayName = new("", ownerAuth: true);

        /// <summary>Pseudo of the local player, set by the lobby; sent to everyone when the gnome spawns.</summary>
        public static string LocalDisplayName { get; set; }
        public string DisplayName => _displayName.value;

        public Transform Seat { get; private set; }
        public bool IsSeated => Seat != null;
        public Interactable SeatInteractable { get; private set; }
        public string SeatDescription { get; private set; }
        public Interactor.CarriedItemHud CarriedItem { get; set; }
        public Draggable Dragged => owner.HasValue ? Draggable.FindHeldBy(owner.Value) : null;

        private const float EjectWindow = 2f;
        private Vector3 _ejectVelocity;
        private float _ejectUntil;

        private void Awake()
        {
            if (!TryGetComponent<JourneyPlayer>(out _)) gameObject.AddComponent<JourneyPlayer>();
            _collider = GetComponent<Collider>();
            _rigidbody = GetComponent<Rigidbody>();
            _networkTransform = GetComponent<NetworkTransform>();
            _customisationLoader = GetComponent<PlayerCustomisationLoader>();
            _avatar = GetComponent<GnomeAvatar>();
            if (_avatar == null)
                _avatar = gameObject.AddComponent<GnomeAvatar>();
            if (!TryGetComponent<PlayerSoundEmitter>(out _))
                gameObject.AddComponent<PlayerSoundEmitter>();
            if (!TryGetComponent<PlayerFootprints>(out _))
                gameObject.AddComponent<PlayerFootprints>();
            if (!TryGetComponent<PlayerNameTag>(out _))
                gameObject.AddComponent<PlayerNameTag>();
        }

        public void NotifyInteract()
        {
            if (IsSeated)
                return;
            _avatar.PlayInteract();
            if (isSpawned && isOwner)
                InteractServerRpc();
        }

        [ServerRpc]
        private void InteractServerRpc() => InteractObserversRpc();

        [ObserversRpc(excludeOwner: true)]
        private void InteractObserversRpc() => _avatar.PlayInteract();

        protected override void OnSpawned()
        {
            base.OnSpawned();
            InitializeJourney();

            if (isOwner)
            {
                GamePreferences.Gameplay?.Enable();
                _customisation.value = PlayerCustomisationLoader.LoadLocal();
                _displayName.value = string.IsNullOrWhiteSpace(LocalDisplayName) ? "Gnome" : LocalDisplayName.Trim();
            }

            _customisation.onChanged += ApplyCustomisation;
            ApplyCustomisation(_customisation.value);
        }

        protected override void OnDespawned()
        {
            _visitedCamps.onChanged -= OnCampsChanged;
            if (isOwner && _journeyTransition) GameLoadingScreen.Current?.Dismiss();
            _customisation.onChanged -= ApplyCustomisation;
            base.OnDespawned();
        }

        protected override void OnOwnerChanged(PlayerID? oldOwner, PlayerID? newOwner, bool asServer)
        {
            base.OnOwnerChanged(oldOwner, newOwner, asServer);
            ApplyCampfires();
        }

        private void ApplyCustomisation(PlayerCustomisation data)
        {
            _customisationLoader.ApplyCustomisation(data);
        }

        public void SitIn(Transform seat, Interactable seatInteractable, string seatDescription)
        {
            Seat = seat;
            SeatInteractable = seatInteractable;
            SeatDescription = seatDescription;
            _networkTransform.enabled = false;
            _collider.enabled = false;
            _rigidbody.isKinematic = true;
            FollowSeat();
        }

        public void SetLimbTargets(Transform leftHand, Transform rightHand, Transform leftFoot, Transform rightFoot)
        {
            _avatar.SetLimbTargets(leftHand, rightHand, leftFoot, rightFoot);
        }

        public void GetOut(Vector3 position, Quaternion rotation)
        {
            _avatar.SetLimbTargets(null, null, null, null);
            Seat = null;
            SeatInteractable = null;
            SeatDescription = null;
            _collider.enabled = true;
            _rigidbody.isKinematic = false;
            transform.SetPositionAndRotation(position, rotation);
            _networkTransform.enabled = true;
            ApplyPendingEject();
        }

        public void Eject(Vector3 velocity)
        {
            _ejectVelocity = velocity;
            _ejectUntil = Time.time + EjectWindow;
            if (!IsSeated)
                ApplyPendingEject();
        }

        private void ApplyPendingEject()
        {
            if (Time.time > _ejectUntil)
                return;
            _ejectUntil = 0f;
            if (isOwner)
                _rigidbody.linearVelocity = _ejectVelocity;
            _avatar.SetRagdoll(true);
        }

        private void LateUpdate() => FollowSeat();

        private void FollowSeat()
        {
            if (Seat != null)
                transform.SetPositionAndRotation(Seat.position, Seat.rotation);
        }
    }
}
