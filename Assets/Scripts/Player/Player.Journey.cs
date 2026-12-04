using System.Collections;
using DwarfSimulator.Player.Interactor;
using DwarfSimulator.UI;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Player
{
    public partial class Player
    {
        private readonly SyncVar<int> _journeyTeam = new();
        private JourneyTeams _teams;
        private readonly SyncList<int> _visitedCamps = new();
        private readonly SyncVar<int> _lastCheckpoint = new();
        private Vector3 _initialSpawn;
        private Quaternion _initialRotation;
        private bool _journeyTransition, _journeyCovered;
        private int _journeyTicket;
        private float _spawnProtection;
        private Interactable _lastJourneyVehicle;
        public int JourneyTeam => _journeyTeam.value;
        public bool IsCrewmate(Player other) => other && other.gameObject.scene == gameObject.scene &&
            other.JourneyTeam == JourneyTeam;
        public bool HasVisitedCheckpoint(int key) => _visitedCamps.Contains(key);
        public int LastCheckpoint => _lastCheckpoint.value;
        /// <summary>Server: raised once per crew member when a crew lights the finish fire (argument: team).</summary>
        public static event System.Action<int> JourneyFinished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetJourneyEvents() => JourneyFinished = null;
        public bool JourneyTransition => _journeyTransition;
        public bool JourneyCovered => _journeyCovered;

        private void InitializeJourney()
        {
            _initialSpawn = transform.position;
            _initialRotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            _spawnProtection = Time.unscaledTime + 3;
            if (isServer && !FindAnyObjectByType<JourneyTeams>())
            {
                foreach (var other in FindObjectsByType<Player>())
                {
                    if (other == this || !other.isSpawned || !IsCrewmate(other)) continue;
                    foreach (int key in other._visitedCamps) if (!_visitedCamps.Contains(key)) _visitedCamps.Add(key);
                    if (other.LastCheckpoint != 0) _lastCheckpoint.value = other.LastCheckpoint;
                }
            }
            _visitedCamps.onChanged += OnCampsChanged;
            ApplyCampfires();
        }
        internal void AssignJourneyTeam(JourneyTeams teams, int team)
        {
            _teams = teams;
            _journeyTeam.value = team;
            foreach (int key in teams.Checkpoints(team))
            {
                _visitedCamps.Add(key);
                _lastCheckpoint.value = key;
            }
        }

        private void OnCampsChanged(SyncListChange<int> change) => ApplyCampfires();

        internal void ApplyCampfires()
        {
            if (!isOwner) return;
            foreach (var camp in CampfireCheckpoint.All)
                if (camp && !camp.IsLobby && camp.gameObject.scene == gameObject.scene)
                    camp.SetLit(HasVisitedCheckpoint(camp.Key));
        }

        public void RequestCheckpoint(int key) { if (isOwner && isSpawned) ActivateCheckpointRpc(key); }

        [ServerRpc]
        private void ActivateCheckpointRpc(int key)
        {
            var camp = CampfireCheckpoint.Find(key);
            if (!camp || camp.IsLobby || camp.gameObject.scene != gameObject.scene || _journeyTransition ||
                HasVisitedCheckpoint(key) || (transform.position - camp.transform.position).sqrMagnitude > (camp.Radius + 1) * (camp.Radius + 1)) return;

            string blockReason = camp.ActivationBlock?.Invoke(this);
            if (blockReason != null)
            {
                if (owner.HasValue)
                    CheckpointLockedRpc(owner.Value, blockReason);
                return;
            }

            if (_teams)
                _teams.Visit(JourneyTeam, key);
            if (camp.IsJourneyFinish && JourneyTeam > 0)
                JourneyFinished?.Invoke(JourneyTeam);
            foreach (var player in FindObjectsByType<Player>())
            {
                if (!player.isSpawned || !IsCrewmate(player)) continue;
                if (!player.HasVisitedCheckpoint(key)) player._visitedCamps.Add(key);
                player._lastCheckpoint.value = key;
                if (player.owner.HasValue)
                    player.CheckpointActivatedRpc(player.owner.Value, camp.DisplayName, camp.IsJourneyFinish, key);
            }
        }

        [TargetRpc]
        private void CheckpointLockedRpc(PlayerID target, string reason) =>
            FindAnyObjectByType<InteractorUI>()?.ShowMessage(reason);

        [TargetRpc]
        private void CheckpointActivatedRpc(PlayerID target, string checkpointName, bool finish, int key)
        {
            if (finish && JourneyCinematic.BeginFinale(this, CampfireCheckpoint.Find(key)))
                return;
            string message = finish
                ? "Journey complete!\nYour crew reached " + checkpointName
                : checkpointName + " lit\nRespawn point saved for the crew";
            FindAnyObjectByType<InteractorUI>()?.ShowMessage(message);
        }

        /// <summary>Entry point for future health/combat systems, hazards and falling out of the world.</summary>
        public void Kill()
        {
            if (!isSpawned) return;
            if (isServer) KillServer();
            else if (isOwner) RequestDeathRpc();
        }
        [ServerRpc] private void RequestDeathRpc() => KillServer();
        private void KillServer()
        {
            if (_dead || _journeyTransition || Time.unscaledTime < _spawnProtection) return;
            if (IsSeated && SeatInteractable && SeatInteractable.TryGetComponent<IJourneyVehicle>(out var vehicle))
            { vehicle.RecoverJourney(); return; }
            PrepareJourneyTransition();
            StartCoroutine(RespawnRoutine());
        }
        private IEnumerator RespawnRoutine()
        {
            float deadline = Time.unscaledTime + 10;
            while (!_journeyCovered && Time.unscaledTime < deadline) yield return null;
            if (!isSpawned) yield break;

            // A crewmate who is still alive is the best place to come back: the duo needs both players to drive,
            // so the fallen gnome rejoins them (straight into the free seat of their car) instead of a far campfire.
            if (TryFindCrewmateSpawn(out var beside, out var ride))
            {
                TeleportJourneyRpc(beside.position, beside.rotation);
                if (ride != null)
                {
                    yield return new WaitForSecondsRealtime(.25f);
                    if (isSpawned && !ride.TryAdmitCrewmate(this) && owner.HasValue)
                        CheckpointLockedRpc(owner.Value, "Your crewmate's car is full: hop in when it stops.");
                }
                FinishJourneyTransition();
                yield break;
            }

            var camp = CampfireCheckpoint.Find(LastCheckpoint);
            int index = owner.HasValue ? (int)(owner.Value.id % 8) : 0;
            Vector3 position = camp ? camp.RespawnPosition(index, false) : _initialSpawn;
            if (camp)
                EnsureCheckpointVehicle(camp);
            TeleportJourneyRpc(position, camp ? camp.RespawnRotation(index, false, _initialRotation) : _initialRotation);
            FinishJourneyTransition();
        }

        private bool TryFindCrewmateSpawn(out Pose pose, out IJourneyVehicle vehicle)
        {
            pose = default;
            vehicle = null;
            if (JourneyTeam <= 0) return false;
            foreach (var other in FindObjectsByType<Player>())
            {
                if (other == this || !other.isSpawned || !IsCrewmate(other) || other.IsDead || other._journeyTransition)
                    continue;
                if (other.IsSeated)
                {
                    var seat = other.SeatInteractable;
                    if (!seat || !seat.TryGetComponent<IJourneyVehicle>(out var ride) || !ride.CanRecoverFor(JourneyTeam) ||
                        !ride.HasFreeCrewSeat)
                        continue;
                    vehicle = ride;
                    if (!TryGroundBeside(seat.transform, 2.8f, out pose))
                        pose = new Pose(seat.transform.position + Vector3.up * 2.5f, Quaternion.Euler(0f, seat.transform.eulerAngles.y, 0f));
                    return true;
                }
                if (TryGroundBeside(other.transform, 1.6f, out pose))
                    return true;
            }
            return false;
        }

        // A safe standing spot right next to an anchor (a crewmate or their car), never on water or a ledge.
        private static bool TryGroundBeside(Transform anchor, float distance, out Pose pose)
        {
            pose = default;
            Vector3 forward = Vector3.ProjectOnPlane(anchor.forward, Vector3.up);
            forward = forward.sqrMagnitude < .01f ? Vector3.forward : forward.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3[] around = { -right, right, -forward, forward };
            foreach (var direction in around)
            {
                Vector3 origin = anchor.position + direction * distance + Vector3.up * 2.5f;
                if (!Physics.Raycast(origin, Vector3.down, out var hit, 7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.rigidbody || hit.normal.y < .6f || Mathf.Abs(hit.point.y - anchor.position.y) > 3f)
                    continue;
                Vector3 at = hit.point + Vector3.up * .2f;
                if (Physics.CheckCapsule(at + Vector3.up * .45f, at + Vector3.up * 1.4f, .3f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore))
                    continue;
                bool hazard = false;
                foreach (var trigger in Physics.OverlapSphere(at + Vector3.up * .5f, .4f, Physics.DefaultRaycastLayers,
                             QueryTriggerInteraction.Collide))
                    if (trigger.GetComponentInParent<JourneyHazard>()) hazard = true;
                if (hazard) continue;
                pose = new Pose(at, Quaternion.LookRotation(forward));
                return true;
            }
            return false;
        }

        public void RememberJourneyVehicle(Interactable vehicle)
        {
            if (isServer)
                _lastJourneyVehicle = vehicle;
        }

        private void EnsureCheckpointVehicle(CampfireCheckpoint checkpoint)
        {
            if (_lastJourneyVehicle && _lastJourneyVehicle.gameObject.scene == checkpoint.gameObject.scene &&
                _lastJourneyVehicle.TryGetComponent<IJourneyVehicle>(out var previous) && previous.CanRecoverFor(JourneyTeam) && previous.TryRecoverToCheckpoint(checkpoint))
                return;

            var available = FindObjectsByType<Interactable>();
            foreach (var item in available)
                if (item.gameObject.scene == checkpoint.gameObject.scene &&
                    item.TryGetComponent<IJourneyVehicle>(out var vehicle) && vehicle.CanRecoverFor(JourneyTeam) && vehicle.IsAvailableAtCheckpoint(checkpoint))
                    return;

            // When the previous vehicle still has living occupants, offer a spare.
            System.Array.Sort(available, (a, b) => (a.transform.position - checkpoint.transform.position).sqrMagnitude
                .CompareTo((b.transform.position - checkpoint.transform.position).sqrMagnitude));
            foreach (var item in available)
                if (item.gameObject.scene == checkpoint.gameObject.scene &&
                    item.TryGetComponent<IJourneyVehicle>(out var vehicle) && vehicle.CanRecoverFor(JourneyTeam) && vehicle.TryRecoverToCheckpoint(checkpoint))
                    return;
        }

        public void PrepareJourneyTransition()
        {
            if (!isServer || _journeyTransition) return;
            _journeyTransition = true;
            _journeyCovered = false;
            _journeyTicket++;
            if (owner.HasValue) BeginJourneyLoadingRpc(owner.Value, _journeyTicket);
        }
        [TargetRpc]
        private async void BeginJourneyLoadingRpc(PlayerID target, int ticket)
        {
            _journeyTransition = true;
            GetComponent<PlayerInteract>()?.CloseForPause();
            var theme = Resources.Load<MenuTheme>("DwarfMenuTheme");
            if (!theme) { JourneyCoveredRpc(ticket); return; }
            var screen = GameLoadingScreen.Show(theme, "Back on your feet… regrouping with your crew");
            await screen.WaitUntilCoveredAsync();
            if (this && isSpawned && isOwner) JourneyCoveredRpc(ticket);
            else if (screen) screen.Dismiss();
        }
        [ServerRpc]
        private void JourneyCoveredRpc(int ticket)
        {
            if (_journeyTransition && ticket == _journeyTicket) _journeyCovered = true;
        }
        [ObserversRpc(runLocally: true)]
        private void TeleportJourneyRpc(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            _rigidbody.position = position;
            _rigidbody.rotation = rotation;
            Physics.SyncTransforms();
            _networkTransform.ClearInterpolation(position, rotation, null);
            Revive();
            _rigidbody.linearVelocity = Vector3.zero;
            _rigidbody.angularVelocity = Vector3.zero;
            _rigidbody.Sleep();
        }
        public void FinishJourneyTransition()
        {
            if (!isServer) return;
            _journeyTransition = false;
            _journeyCovered = false;
            _spawnProtection = Time.unscaledTime + 3;
            if (owner.HasValue) EndJourneyLoadingRpc(owner.Value);
        }
        [TargetRpc]
        private void EndJourneyLoadingRpc(PlayerID target)
        {
            _journeyTransition = false;
            GameLoadingScreen.Current?.Dismiss();
        }
    }
}
