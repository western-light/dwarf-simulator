using System;
using DwarfSimulator.Car.Controller;
using DwarfSimulator.Player.Interactor;
using PurrNet;
using PurrNet.Packing;
using UnityEngine;
using DwarfSimulator.Audio;
using UnityEngine.InputSystem;
using DwarfSimulator.UI;

namespace DwarfSimulator.Car
{
    [RequireComponent(typeof(CarControllerBase), typeof(Interactable))]
    public partial class CarPlace : NetworkBehaviour, IInteractionAvailability, IInteractionLabel, IInteractionVisibility
    {
        public struct SeatAssignments : IPackedAuto
        {
            public PlayerID? Top;
            public PlayerID? Bottom;
            public PlayerID? Passenger1;
            public PlayerID? Passenger2;
            public PlayerID? SwapRequester;

            public const int TopSeat = 0;
            public const int BottomSeat = 1;
            public const int FirstPassengerSeat = 2;
            public const int PassengerCapacity = 2;
            public const int SeatCount = FirstPassengerSeat + PassengerCapacity;

            public PlayerID? Occupant(int seat)
            {
                switch (seat)
                {
                    case TopSeat: return Top;
                    case BottomSeat: return Bottom;
                    case FirstPassengerSeat: return Passenger1;
                    case FirstPassengerSeat + 1: return Passenger2;
                    default: return null;
                }
            }

            public void SetOccupant(int seat, PlayerID? player)
            {
                switch (seat)
                {
                    case TopSeat: Top = player; break;
                    case BottomSeat: Bottom = player; break;
                    case FirstPassengerSeat: Passenger1 = player; break;
                    case FirstPassengerSeat + 1: Passenger2 = player; break;
                }
            }

            public bool IsPassenger(PlayerID player) => Passenger1 == player || Passenger2 == player;

            public bool Contains(PlayerID player) => Top == player || Bottom == player || IsPassenger(player);

            public SeatAssignments Without(PlayerID player)
            {
                SeatAssignments result = this;
                for (int seat = 0; seat < SeatCount; seat++)
                    if (result.Occupant(seat) == player)
                        result.SetOccupant(seat, null);
                result.SwapRequester = null;
                return result;
            }

            public bool HasFreePassengerSeat(int availableSeats)
            {
                return FirstFreePassengerSeat(availableSeats) >= 0;
            }

            private int FirstFreePassengerSeat(int availableSeats)
            {
                for (int i = 0; i < Math.Min(availableSeats, PassengerCapacity); i++)
                    if (!Occupant(FirstPassengerSeat + i).HasValue)
                        return FirstPassengerSeat + i;
                return -1;
            }

            public bool TryAssignPassenger(PlayerID player, int availableSeats, out SeatAssignments result)
            {
                result = this;
                if (IsPassenger(player))
                    return false;
                int seat = FirstFreePassengerSeat(availableSeats);
                if (seat < 0)
                    return false;

                result = Without(player);
                result.SetOccupant(seat, player);
                return true;
            }

            public bool IsSwap(PlayerID player, bool onTop)
            {
                PlayerID? destination = onTop ? Top : Bottom;
                PlayerID? source = onTop ? Bottom : Top;
                return destination.HasValue && destination != player && source == player;
            }

            public bool TryAssign(PlayerID player, bool onTop, out SeatAssignments result)
            {
                result = this;
                result.SwapRequester = null;
                PlayerID? destination = onTop ? Top : Bottom;
                PlayerID? source = onTop ? Bottom : Top;
                if (destination == player || (destination.HasValue && source != player))
                    return false;

                if (Passenger1 == player)
                    result.Passenger1 = null;
                if (Passenger2 == player)
                    result.Passenger2 = null;

                if (onTop)
                {
                    result.Top = player;
                    if (source == player)
                        result.Bottom = destination;
                }
                else
                {
                    result.Bottom = player;
                    if (source == player)
                        result.Top = destination;
                }
                return true;
            }
        }

        [SerializeField] private Transform top;
        [SerializeField] private Transform bottom;
        [SerializeField] private Transform[] passengers;
        [SerializeField] private float exitDistance = 2.2f;
        [SerializeField, Min(1f)] private float blackoutSeconds = 90f;
        [SerializeField, Min(1f)] private float recoverySeconds = 30f;

        public int JourneyTeam { get; set; }
        public bool CanRecoverFor(int team) => JourneyTeam == team;
        private bool CanUseCar(Player.Player player) => JourneyTeam == 0 || (player && player.JourneyTeam == JourneyTeam);

        private readonly SyncVar<SeatAssignments> _seats = new();
        private SyncVar<float> _steer = new();
        private readonly SyncVar<float> _throttle = new();
        private readonly SyncVar<float> _brake = new();
        private readonly Player.Player[] _occupants = new Player.Player[SeatAssignments.SeatCount];
        private readonly Player.Player[] _resolved = new Player.Player[SeatAssignments.SeatCount];
        private bool _inputNeedsSending = true;
        private CarControllerBase _car;
        private PlayerCarControl _driver;
        private CarCockpit _cockpit;
        private CarTireTracks _tireTracks;
        private Interactable _interactable;
        private InputAction _leaveAction;
        private (float steer, float throttle, float brake) _lastInput;

        private void Awake()
        {
            _car = GetComponent<CarControllerBase>();
            _interactable = GetComponent<Interactable>();
            if (!TryGetComponent(out _driver))
                _driver = gameObject.AddComponent<PlayerCarControl>();
            _driver.UseRemoteInput = true;
            if (!TryGetComponent(out _cockpit))
                _cockpit = gameObject.AddComponent<CarCockpit>();
            _cockpit.Build(bottom);
            InitializeJourneyInteractions();
            InitializeUpgrades();
            InitializeDamage();
            InitializeSignals();
            if (!TryGetComponent(out _soundEmitter))
                _soundEmitter = gameObject.AddComponent<CarSoundEmitter>();
            if (!TryGetComponent(out _tireTracks))
                _tireTracks = gameObject.AddComponent<CarTireTracks>();
        }

        protected override void OnSpawned()
        {
            _soundEmitter.enabled = true;
            _engineWasRunning = false;
            _nextAudioState = 0f;
            _car.Rigidbody.isKinematic = !isServer;
            _car.enabled = isServer;
            _driver.enabled = isServer;
            _leaveAction = InputSystem.actions.FindAction("Jump");

            _loadout.onChanged += OnLoadoutChanged;
            OnLoadoutChanged(_loadout.value);
            SpawnLoot();
            SubscribeDamage();
            SubscribeSignals();

            _recovering = false;
            _awaitingRecovery = false;
            _journeyStart = transform.position;
            _journeyRotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            _journeyStartSaved = true;
            _lastJourneyDriver = null;
            _recoveryCheckpoint = null;
            _seats.onChanged += OnAssignmentsChanged;
            OnAssignmentsChanged(_seats.value);
        }

        protected override void OnDespawned()
        {
            _soundEmitter.enabled = false;
            UnsubscribeDamage();
            UnsubscribeSignals();
            _loadout.onChanged -= OnLoadoutChanged;
            _seats.onChanged -= OnAssignmentsChanged;
            for (int seat = 0; seat < _occupants.Length; seat++)
            {
                OnSeatChanged(_occupants[seat], null, SeatTransform(seat));
                _occupants[seat] = null;
            }
            _upgrades.SetWearer(null);
            base.OnDespawned();
        }

        private void Update()
        {
            UpdateJourneyState();
            if (!isSpawned)
                return;

            ReconcileSeats();
            float visualSteer;
            float visualThrottle;
            float visualBrake;
            if (isServer)
            {
                RemoveDisconnectedPlayers();
                TrackServerVelocity();
                UpdateServerSignals();
                visualSteer = _car.SteerInput;
                visualThrottle = _driver.RemoteThrottle;
                visualBrake = _driver.RemoteBrake;
                _steer.value = visualSteer;
                _throttle.value = visualThrottle;
                _brake.value = visualBrake;
            }
            else
            {
                visualSteer = _steer.value;
                visualThrottle = _throttle.value;
                visualBrake = _brake.value;
                TurnWheels();
            }
            _cockpit.SetInputs(visualSteer, visualThrottle, visualBrake);
            UpdateAudio();

            bool onTop = IsLocalOccupant(SeatAssignments.TopSeat);
            bool onBottom = IsLocalOccupant(SeatAssignments.BottomSeat);
            bool onPassenger = false;
            for (int seat = SeatAssignments.FirstPassengerSeat; seat < SeatAssignments.SeatCount; seat++)
                onPassenger |= IsLocalOccupant(seat);
            _interactable.SetGlowSuppressed(onTop || onBottom || onPassenger);
            ReadSignalInput(onTop || onBottom || onPassenger);
            if (!onTop && !onBottom && !onPassenger)
                return;

            if (!LocalGameplayInput.Blocked && _leaveAction.WasPressedThisFrame())
            {
                LeaveSeatRpc();
                return;
            }

            if (!onTop && !onBottom)
                return;

            Player.Player localPlayer = onTop ? _occupants[SeatAssignments.TopSeat]
                : _occupants[SeatAssignments.BottomSeat];
            bool menuOpen = LocalGameplayInput.Blocked ||
                            (localPlayer.TryGetComponent(out Player.PlayerInteract interaction) && interaction.IsInteractionOpen);
            (float steer, float throttle, float brake) input = (
                onTop && !menuOpen ? _driver.ReadSteerInput() : 0f,
                onBottom && !menuOpen ? _driver.ReadThrottleInput() : 0f,
                onBottom && !menuOpen ? _driver.ReadBrakeInput() : 0f);

            if (!_inputNeedsSending && input == _lastInput)
                return;

            _lastInput = input;
            _inputNeedsSending = false;
            SendInputRpc(input.steer, input.throttle, input.brake);
        }

        public void PlaceTop(Player.Player player)
        {
            if (player.isOwner)
                RequestSeatRpc(true);
        }

        public void PlaceBottom(Player.Player player)
        {
            if (player.isOwner)
                RequestSeatRpc(false);
        }

        public void PlacePassenger(Player.Player player)
        {
            if (player.isOwner)
                RequestPassengerSeatRpc();
        }

        public string UnavailableReason(int choiceIndex, Player.Player player)
        {
            if (!isSpawned)
                return "Unavailable";
            if (!CanUseCar(player))
                return $"Team {JourneyTeam} vehicle";
            if (choiceIndex == _exitChoice)
                return player != null && player.IsSeated && player.SeatInteractable == _interactable ? null : "Already outside";
            if (choiceIndex == _repairChoice)
                return RepairUnavailableReason(player);
            if (IsUpgradeChoice(choiceIndex))
                return UpgradeUnavailableReason(choiceIndex, player);
            if (choiceIndex < 0 || choiceIndex > 2)
                return "Unavailable";
            PlayerID? owner = player != null ? player.owner : null;
            SeatAssignments seats = _seats.value;
            if (choiceIndex == 2)
            {
                if (JourneyTeam > 0) return "Two-seat crew";
                if (owner.HasValue && seats.IsPassenger(owner.Value))
                    return "Current seat";
                return seats.HasFreePassengerSeat(PassengerSeatCount) ? null : "Vehicle full";
            }
            PlayerID? seat = choiceIndex == 0 ? seats.Top : seats.Bottom;
            PlayerID? otherSeat = choiceIndex == 0 ? seats.Bottom : seats.Top;
            if (owner.HasValue && seat == owner)
                return "Current seat";
            return seat.HasValue && (!owner.HasValue || otherSeat != owner) ? "Seat taken" : null;
        }

        public string ChoiceName(int choiceIndex, Player.Player player, string defaultName)
        {
            if (choiceIndex == _repairChoice)
                return RepairChoiceName(defaultName);
            if (IsUpgradeChoice(choiceIndex))
                return UpgradeChoiceName(choiceIndex, player, defaultName);
            if (choiceIndex < 0 || choiceIndex > 1 || player == null || !player.owner.HasValue)
                return defaultName;
            SeatAssignments seats = _seats.value;
            PlayerID self = player.owner.Value;
            if (!seats.IsSwap(self, choiceIndex == 0))
                return defaultName;
            if (seats.SwapRequester == self)
                return $"{defaultName} (cancel swap request)";
            if (seats.SwapRequester.HasValue)
                return $"{defaultName} (accept seat swap)";
            return $"{defaultName} (request seat swap)";
        }

        private void OnAssignmentsChanged(SeatAssignments seats)
        {
            if (isServer)
            {
                _driver.SetRemoteSteer(0f);
                _driver.SetRemotePedals(0f, 0f);
                RefreshControlMode();
            }
            _inputNeedsSending = true;
            if (isServer) _driverFatigue.value = 0;
            ReconcileSeats();
        }

        private int PassengerSeatCount =>
            passengers != null ? Mathf.Min(passengers.Length, SeatAssignments.PassengerCapacity) : 0;

        private Transform SeatTransform(int seat)
        {
            if (seat == SeatAssignments.TopSeat)
                return top;
            if (seat == SeatAssignments.BottomSeat)
                return bottom;
            int index = seat - SeatAssignments.FirstPassengerSeat;
            return index >= 0 && index < PassengerSeatCount ? passengers[index] : null;
        }

        private bool IsLocalOccupant(int seat)
        {
            return _occupants[seat] != null && _occupants[seat].isOwner;
        }

        private void ReconcileSeats()
        {
            SeatAssignments seats = _seats.value;
            bool changed = false;
            for (int seat = 0; seat < _resolved.Length; seat++)
            {
                _resolved[seat] = SeatTransform(seat) != null ? ResolvePlayer(seats.Occupant(seat)) : null;
                changed |= _resolved[seat] != _occupants[seat];
            }
            if (!changed)
                return;

            Player.Player[] previous = (Player.Player[])_occupants.Clone();
            Array.Copy(_resolved, _occupants, _occupants.Length);

            for (int seat = 0; seat < _occupants.Length; seat++)
            {
                Player.Player old = previous[seat];
                if (old != null && Array.IndexOf(_occupants, old) < 0)
                    OnSeatChanged(old, null, SeatTransform(seat));
            }
            for (int seat = 0; seat < _occupants.Length; seat++)
            {
                if (_occupants[seat] != null && _occupants[seat] != previous[seat])
                    OnSeatChanged(null, _occupants[seat], SeatTransform(seat));
            }
            _upgrades.SetWearer(_occupants[SeatAssignments.TopSeat]);
            _inputNeedsSending = true;
        }

        private static Player.Player ResolvePlayer(PlayerID? id)
        {
            return id.HasValue && Player.Player.TryGetPlayer(id.Value, out var player) && player.isSpawned
                ? player : null;
        }

        private void RemoveDisconnectedPlayers()
        {
            SeatAssignments seats = _seats.value;
            bool changed = false;
            for (int seat = 0; seat < _occupants.Length; seat++)
            {
                if (!seats.Occupant(seat).HasValue || _occupants[seat] != null)
                    continue;
                seats.SetOccupant(seat, null);
                changed = true;
            }
            if (changed)
            {
                seats.SwapRequester = null;
                _seats.value = seats;
            }
        }

        private void OnSeatChanged(Player.Player oldPlayer, Player.Player newPlayer, Transform seat)
        {
            if (oldPlayer != null && oldPlayer.Seat == seat)
            {
                float side = transform.InverseTransformPoint(seat.position).x >= 0f ? 1f : -1f;
                oldPlayer.GetOut(transform.position + transform.right * (side * exitDistance) + Vector3.up * 0.5f,
                    Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
                if (oldPlayer.isOwner)
                {
                    DriverVision.SetDriving(false, BlackoutSeconds, RecoverySeconds);
                    if (oldPlayer.TryGetComponent(out Player.CameraSync oldCamera))
                        oldCamera.UnlockView();
                }
            }

            if (newPlayer != null)
            {
                string description = seat == top ? "Steering" : seat == bottom ? "Pedals" : "Passenger";
                newPlayer.SitIn(seat, _interactable, description);
                if (isServer)
                {
                    if (seat == top || !_lastJourneyDriver)
                        _lastJourneyDriver = newPlayer;
                    newPlayer.RememberJourneyVehicle(_interactable);
                }
                if (seat == top)
                    newPlayer.SetLimbTargets(_cockpit.LeftGrip, _cockpit.RightGrip, null, null);
                else if (seat == bottom)
                    newPlayer.SetLimbTargets(null, null, _cockpit.BrakeFoot, _cockpit.ThrottleFoot);
                else
                    newPlayer.SetLimbTargets(null, null, null, null);
                if (newPlayer.isOwner)
                    DriverVision.SetDriving(seat == top, BlackoutSeconds, RecoverySeconds);
                if (newPlayer.isOwner && newPlayer.TryGetComponent(out Player.CameraSync newCamera))
                {
                    if (seat == top)
                        newCamera.LockThirdPerson();
                    else
                        newCamera.LockFirstPersonStabilized(seat);
                }
            }
        }

        private void TurnWheels()
        {
            float angle = _car.MaxSteerAngle * _steer.value;
            foreach (var wheel in _car.SteerableWheels)
                wheel.SteerAngle = angle;
        }

        [ServerRpc(requireOwnership: false)]
        private void RequestSeatRpc(bool onTop, RPCInfo info = default)
        {
            if (_awaitingRecovery) { SeatRequestFailed(info.sender, "Vehicle is recovering"); return; }
            if (!Player.Player.TryGetPlayer(info.sender, out var player))
            {
                SeatRequestFailed(info.sender, "Player unavailable");
                return;
            }
            SeatAssignments seats = _seats.value;
            if (!seats.TryAssign(info.sender, onTop, out SeatAssignments updated))
            {
                SeatRequestFailed(info.sender, "Seat taken or already selected");
                return;
            }
            if (seats.IsSwap(info.sender, onTop))
            {
                PlayerID other = (onTop ? seats.Top : seats.Bottom).Value;
                if (seats.SwapRequester != other)
                {
                    bool cancelling = seats.SwapRequester == info.sender;
                    seats.SwapRequester = cancelling ? null : info.sender;
                    _seats.value = seats;
                    if (cancelling)
                    {
                        SeatRequestFailed(info.sender, "Seat swap cancelled");
                        return;
                    }
                    SeatRequestFailed(info.sender, "Seat swap requested");
                    SeatRequestFailed(other, "Your partner wants to swap seats");
                    return;
                }
            }
            if (!seats.Contains(info.sender) && !CanEnter(info.sender, player))
                return;

            _seats.value = updated;
            PlayCarSound(GameSound.SeatEnter, transform.position);
        }

        [ServerRpc(requireOwnership: false)]
        private void RequestPassengerSeatRpc(RPCInfo info = default)
        {
            if (JourneyTeam > 0) { SeatRequestFailed(info.sender, "Two-seat crew"); return; }
            if (_awaitingRecovery) { SeatRequestFailed(info.sender, "Vehicle is recovering"); return; }
            if (!Player.Player.TryGetPlayer(info.sender, out var player))
            {
                SeatRequestFailed(info.sender, "Player unavailable");
                return;
            }
            SeatAssignments seats = _seats.value;
            if (seats.IsPassenger(info.sender))
            {
                SeatRequestFailed(info.sender, "Already a passenger");
                return;
            }
            if (!seats.TryAssignPassenger(info.sender, PassengerSeatCount, out SeatAssignments updated))
            {
                SeatRequestFailed(info.sender, "No passenger seat available");
                return;
            }
            if (!seats.Contains(info.sender) && !CanEnter(info.sender, player))
                return;

            _seats.value = updated;
            PlayCarSound(GameSound.SeatEnter, transform.position);
        }

        private bool CanEnter(PlayerID sender, Player.Player player)
        {
            if (!CanUseCar(player))
            {
                SeatRequestFailed(sender, $"Team {JourneyTeam} vehicle");
                return false;
            }
            if (player.IsSeated)
            {
                SeatRequestFailed(sender, "Already seated");
                return false;
            }
            var interaction = player.GetComponent<Player.PlayerInteract>();
            if (interaction == null)
            {
                Debug.LogError("Cannot validate a seat request without a player interaction component.", this);
                SeatRequestFailed(sender, "Unavailable");
                return false;
            }
            if (!TryGetInteractionDistance(player.transform.position + Vector3.up * 0.8f, out float distance))
            {
                Debug.LogError("Cannot validate a seat request without an active car collider.", this);
                SeatRequestFailed(sender, "Unavailable");
                return false;
            }
            if (distance > interaction.InteractDistance)
            {
                SeatRequestFailed(sender, "Too far away");
                return false;
            }
            return true;
        }

        private bool TryGetInteractionDistance(Vector3 origin, out float distance)
        {
            distance = float.PositiveInfinity;
            Interactable interactable = GetComponent<Interactable>();
            foreach (Collider body in GetComponentsInChildren<Collider>())
            {
                if (!body.enabled || body.isTrigger ||
                    (Physics.DefaultRaycastLayers & (1 << body.gameObject.layer)) == 0 ||
                    body.GetComponentInParent<Interactable>() != interactable)
                    continue;

                distance = Mathf.Min(distance, Vector3.Distance(origin, body.ClosestPoint(origin)));
            }
            return !float.IsPositiveInfinity(distance);
        }

        [TargetRpc]
        private void SeatRequestFailed(PlayerID target, string message)
        {
            InteractorUI ui = FindAnyObjectByType<InteractorUI>();
            if (ui != null)
                ui.ShowMessage(message);
            else
                Debug.LogWarning(message, this);
        }

        [ServerRpc(requireOwnership: false)]
        private void LeaveSeatRpc(RPCInfo info = default)
        {
            if (_awaitingRecovery) return;
            SeatAssignments seats = _seats.value;
            if (!seats.Contains(info.sender))
                return;
            _seats.value = seats.Without(info.sender);
            PlayCarSound(GameSound.SeatExit, transform.position);
        }

        [ServerRpc(requireOwnership: false)]
        private void SendInputRpc(float steer, float throttle, float brake, RPCInfo info = default)
        {
            if (_awaitingRecovery) return;
            if (_seats.value.Top == info.sender)
                _driver.SetRemoteSteer(steer);
            if (_seats.value.Bottom == info.sender)
                _driver.SetRemotePedals(throttle, brake);
        }

        private void RefreshControlMode()
        {
            var mode = PlayerCarControl.ControlMode.None;
            if (_seats.value.Top.HasValue)
                mode |= PlayerCarControl.ControlMode.Steering;
            if (_seats.value.Bottom.HasValue)
                mode |= PlayerCarControl.ControlMode.Speed;
            _driver.SetControlMode(mode);
        }
    }
}
