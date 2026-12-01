using UnityEngine;

namespace DwarfSimulator.Player
{
    /// <summary>Local checkpoint approach detection; all activation and recovery decisions are server validated.</summary>
    public sealed class JourneyPlayer : MonoBehaviour
    {
        [SerializeField] private float fallDeathHeight = -30;
        private Player _player;
        private float _nextCheck;
        private void Awake() => _player = GetComponent<Player>();
        public string CheckpointHint
        {
            get
            {
                var camp = CampfireCheckpoint.Find(_player.LastCheckpoint);
                return camp ? "Respawn: " + camp.DisplayName + "" : "Find a campfire";
            }
        }
        private void Update()
        {
            if (!_player || !_player.isSpawned || !_player.isOwner || _player.JourneyTransition || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + .3f;
            if (transform.position.y < fallDeathHeight) { _player.Kill(); return; }
            foreach (var camp in CampfireCheckpoint.All)
                if (camp && !camp.IsLobby && camp.gameObject.scene == gameObject.scene &&
                    !camp.Lit && (camp.transform.position - transform.position).sqrMagnitude <= camp.Radius * camp.Radius)
                { _player.RequestCheckpoint(camp.Key); break; }
        }
    }

    public interface IJourneyVehicle
    {
        void RecoverJourney();
        bool IsAvailableAtCheckpoint(CampfireCheckpoint checkpoint);
        bool TryRecoverToCheckpoint(CampfireCheckpoint checkpoint);
    }
}
