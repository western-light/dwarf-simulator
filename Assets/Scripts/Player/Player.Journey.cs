using System.Collections;
using DwarfSimulator.Player.Interactor;
using DwarfSimulator.UI;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Player
{
    public partial class Player
    {
        private readonly SyncList<int> _visitedCamps = new();
        private readonly SyncVar<int> _lastCheckpoint = new();
        private Vector3 _initialSpawn;
        private Quaternion _initialRotation;
        private bool _journeyTransition, _journeyCovered;
        private int _journeyTicket;
        private float _spawnProtection;
        public int LastCheckpoint => _lastCheckpoint.value;
        public bool JourneyTransition => _journeyTransition;
        public bool JourneyCovered => _journeyCovered;

        private void InitializeJourney()
        {
            _initialSpawn = transform.position;
            _initialRotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            _spawnProtection = Time.unscaledTime + 3;
            if (isServer)
            {
                foreach (var other in FindObjectsByType<Player>())
                {
                    if (other == this || !other.isSpawned || other.gameObject.scene != gameObject.scene) continue;
                    foreach (int key in other._visitedCamps) if (!_visitedCamps.Contains(key)) _visitedCamps.Add(key);
                    if (other.LastCheckpoint != 0) _lastCheckpoint.value = other.LastCheckpoint;
                }
            }
            _visitedCamps.onChanged += OnCampsChanged;
            ApplyCampfires();
        }
        private void OnCampsChanged(SyncListChange<int> change) => ApplyCampfires();
        private void ApplyCampfires()
        {
            foreach (var camp in CampfireCheckpoint.All)
                if (camp && !camp.IsLobby && camp.gameObject.scene == gameObject.scene)
                    camp.SetLit(_visitedCamps.Contains(camp.Key));
        }
        public void RequestCheckpoint(int key) { if (isOwner && isSpawned) ActivateCheckpointRpc(key); }

        [ServerRpc]
        private void ActivateCheckpointRpc(int key)
        {
            var camp = CampfireCheckpoint.Find(key);
            if (!camp || camp.IsLobby || camp.gameObject.scene != gameObject.scene || _journeyTransition ||
                _visitedCamps.Contains(key) || (transform.position - camp.transform.position).sqrMagnitude > (camp.Radius + 1) * (camp.Radius + 1)) return;
            foreach (var player in FindObjectsByType<Player>())
            {
                if (!player.isSpawned || player.gameObject.scene != gameObject.scene) continue;
                if (!player._visitedCamps.Contains(key)) player._visitedCamps.Add(key);
                player._lastCheckpoint.value = key;
            }
            CheckpointActivatedRpc(camp.DisplayName, camp.IsJourneyFinish, key);
        }

        [ObserversRpc]
        private void CheckpointActivatedRpc(string checkpointName, bool finish, int key)
        {
            if (finish && TryGetLocal(out var local) && local && local.isSpawned &&
                JourneyCinematic.BeginFinale(local, CampfireCheckpoint.Find(key)))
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
            var camp = CampfireCheckpoint.Find(LastCheckpoint);
            int index = owner.HasValue ? (int)(owner.Value.id % 8) : 0;
            Vector3 position = camp ? camp.RespawnPosition(index, false) : _initialSpawn;
            TeleportJourneyRpc(position, camp ? camp.RespawnRotation(index, false, _initialRotation) : _initialRotation);
            FinishJourneyTransition();
        }

        public Vector3 JourneyReturnPosition(bool vehicle, int index = 0)
        {
            var camp = CampfireCheckpoint.Find(LastCheckpoint);
            return camp ? camp.RespawnPosition(index, vehicle) : _initialSpawn + Vector3.up;
        }

        public Quaternion JourneyReturnRotation(bool vehicle, Quaternion fallback)
        {
            var camp = CampfireCheckpoint.Find(LastCheckpoint);
            return camp ? camp.RespawnRotation(0, vehicle, fallback) : fallback;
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
            var screen = GameLoadingScreen.Show(theme, "Returning to the last campfire…");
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
