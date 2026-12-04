using UnityEngine;

namespace DwarfSimulator.Player
{
    /// <summary>Local checkpoint approach detection; all activation and recovery decisions are server validated.</summary>
    public sealed class JourneyPlayer : MonoBehaviour
    {
        [SerializeField] private float fallDeathHeight = -30;
        private Player _player;
        private float _nextCheck;
        private int _lastLockedCamp;
        private void Awake() => _player = GetComponent<Player>();
        public string CheckpointHint
        {
            get
            {
                var camp = CampfireCheckpoint.Find(_player.LastCheckpoint);
                string checkpoint = camp ? "Respawn: " + camp.DisplayName : "Find a campfire";
                return _player.JourneyTeam > 0 ? $"Team {_player.JourneyTeam} · {checkpoint}" : checkpoint;
            }
        }
        private void Update()
        {
            if (!_player || !_player.isSpawned || !_player.isOwner || _player.JourneyTransition || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + .3f;
            if (transform.position.y < fallDeathHeight) { _player.Kill(); return; }
            foreach (var camp in CampfireCheckpoint.All)
            {
                if (!camp || camp.IsLobby || camp.gameObject.scene != gameObject.scene ||
                    _player.HasVisitedCheckpoint(camp.Key) ||
                    (camp.transform.position - transform.position).sqrMagnitude > camp.Radius * camp.Radius)
                    continue;

                bool locked = camp.ActivationBlock?.Invoke(_player) != null;
                if (!locked || _lastLockedCamp != camp.Key)
                    _player.RequestCheckpoint(camp.Key);
                _lastLockedCamp = locked ? camp.Key : 0;
                return;
            }
            _lastLockedCamp = 0;
        }
    }

    public interface IJourneyVehicle
    {
        void RecoverJourney();
        bool CanRecoverFor(int team);
        bool IsAvailableAtCheckpoint(CampfireCheckpoint checkpoint);
        bool TryRecoverToCheckpoint(CampfireCheckpoint checkpoint);
        /// <summary>True when one of the two driving seats is free for a crewmate coming back from a respawn.</summary>
        bool HasFreeCrewSeat { get; }
        /// <summary>Server only: seats a respawning crewmate directly in the free driving seat.</summary>
        bool TryAdmitCrewmate(Player player);
    }
}
