using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using DwarfSimulator.Player;
using PurrNet.Modules;
using PurrNet;
using PurrNet.Lobby;
using PurrNet.Logging;
using UnityEngine;

namespace DwarfSimulator.Lobby.EOS
{
    /// <summary>
    /// Game allocator for EOS peer-to-peer sessions: the lobby owner hosts, and clients
    /// connect to the owner's ProductUserId through the EOS transport (EOS relays when
    /// a direct connection is not possible).
    /// </summary>
    [ProviderDependency("com.playeveryware.eos", "EOS Plugin for Unity")]
    [CreateAssetMenu(menuName = "PurrLobby/EOS/Game Allocator", fileName = "EOS Game Allocator", order = -204)]
    public class EOSGameAllocator : GameAllocatorProvider
    {
        [SerializeField, PurrScene] private string _gameScene;

        private Dictionary<string, int> _roster;

        public override Task LoadGame(ILobby lobby)
        {
            return LoadGameScene(_gameScene);
        }

        public override Task<GameStartResponse> AllocateGame(ILobby lobby)
        {
            if (!EOSLobbyApi.isReady)
                return Task.FromResult(GameStartResponse.Failure(EOSLobbyApi.NotLoggedIn));

            var hostId = lobby?.owner?.id;
            if (string.IsNullOrEmpty(hostId))
                return Task.FromResult(GameStartResponse.Failure("The lobby has no owner to host the game."));

            var members = lobby.players.Select(player => player.id)
                .OrderBy(id => id == hostId ? 0 : 1)
                .ThenBy(id => id, StringComparer.Ordinal)
                .ToArray();
            // The lobby view enforces its own minimum; here only the seats of the journey are a hard limit.
            if (members.Length == 0 || members.Length > JourneyTeams.PlayerCount)
                return Task.FromResult(GameStartResponse.Failure($"The journey takes 1 to {JourneyTeams.PlayerCount} players."));
            _roster = members.Select((id, slot) => (id, slot)).ToDictionary(member => member.id, member => member.slot);

            return Task.FromResult(GameStartResponse.Success(new ConnectionInfo
            {
                serverAddress = hostId,
                hostId = hostId,
                connectionToken = Guid.NewGuid().ToString("N"),
            }));
        }

        protected override bool ConfigureTransport(NetworkManager manager, ConnectionInfo connection, bool asHost)
        {
            if (string.IsNullOrEmpty(connection.serverAddress))
            {
                PurrLogger.LogError("Connection info has no host ProductUserId.");
                return false;
            }

            var transport = manager.transport as PurrNet.EOSTransport.EOSTransport
                            ?? GetOrAddComponent<PurrNet.EOSTransport.EOSTransport>(manager.gameObject);
            manager.transport = transport;

            transport.remoteProductUserId = connection.serverAddress;
            transport.socketName = connection.connectionToken;
            if (asHost)
            {
                var roster = _roster;
                var teams = UnityEngine.Object.FindAnyObjectByType<JourneyTeams>();
                if (!teams || roster == null)
                    return false;

                transport.acceptPeer = roster.ContainsKey;
                teams.ResolveSlot = player =>
                {
                    if (manager.TryGetModule(out PlayersManager players, true) &&
                        players.TryGetConnection(player, out var peer) &&
                        transport.TryGetPeerUserId(peer, out var userId) &&
                        roster.TryGetValue(userId, out int slot))
                        return slot;

                    throw new InvalidOperationException($"Player {player} has no slot in the journey roster.");
                };
            }
            return true;
        }
    }
}
