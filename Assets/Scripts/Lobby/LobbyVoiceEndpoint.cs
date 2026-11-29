using System.Collections.Generic;
using PurrNet;
using PurrNet.Modules;
using PurrNet.Voice;
using UnityEngine;

namespace DwarfSimulator.Lobby
{
    public sealed class LobbyVoiceEndpoint : NetworkIdentity
    {
        public static IReadOnlyCollection<LobbyVoiceEndpoint> Active => _active;
        private static readonly HashSet<LobbyVoiceEndpoint> _active = new();

        private readonly SyncVar<string> _memberId = new("");
        public string MemberId => _memberId.value;
        public PurrVoicePlayer Voice { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEndpoints() => _active.Clear();

        private void Awake() => Voice = GetComponent<PurrVoicePlayer>();

        protected override void OnSpawned(bool asServer)
        {
            if (!asServer)
                _active.Add(this);
        }

        protected override void OnDespawned(bool asServer)
        {
            if (!asServer)
                _active.Remove(this);
        }

        protected override void OnDestroy()
        {
            _active.Remove(this);
            base.OnDestroy();
        }

        protected override void OnOwnerChanged(PlayerID? oldOwner, PlayerID? newOwner, bool asServer)
        {
            base.OnOwnerChanged(oldOwner, newOwner, asServer);
            if (!asServer)
                return;

            _memberId.value = newOwner.HasValue && networkManager.TryGetModule(out PlayersManager players, true) &&
                players.TryGetCookie(newOwner.Value, out string memberId) ? memberId : string.Empty;
        }
    }
}
