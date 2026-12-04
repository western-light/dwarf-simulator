using System;
using System.Collections.Generic;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Player
{
    [RequireComponent(typeof(PlayerSpawner))]
    public sealed class JourneyTeams : MonoBehaviour, IProvideSpawnPoints, IProvidePrefabInstantiated
    {
        public const int PlayersPerTeam = 2;
        public const int TeamCount = 4;
        public const int PlayerCount = PlayersPerTeam * TeamCount;

        private static readonly Color[] Colors =
        {
            new(1f, .43f, .24f), new(.32f, .77f, 1f), new(1f, .82f, .33f), new(.65f, .86f, .40f)
        };

        private readonly SpawnPoint[] _starts = new SpawnPoint[PlayerCount];
        private readonly Dictionary<PlayerID, int> _localSlots = new();
        private readonly List<int>[] _checkpoints = { new(), new(), new(), new() };

        // EOS supplies the lobby slot for the authenticated transport peer.
        public Func<PlayerID, int> ResolveSlot { private get; set; }
        public static Color TeamColor(int team) => Colors[team - 1];

        private void Awake()
        {
            var spawner = GetComponent<PlayerSpawner>();
            spawner.SetRespawnPointProvider(this);
            spawner.SetPrefabInstantiatedProvider(this);
        }

        public void SetStart(int slot, Vector3 position, Quaternion rotation)
        {
            _starts[slot] = new SpawnPoint { position = position, rotation = rotation };
        }

        public SpawnPoint NextSpawnPoint(PlayerID player, SceneID scene)
        {
            int slot = GetSlot(player);
            var start = _starts[slot];
            var visited = Checkpoints(slot / PlayersPerTeam + 1);
            if (visited.Count > 0 && CampfireCheckpoint.Find(visited[^1]) is { } camp)
            {
                return new SpawnPoint
                {
                    position = camp.RespawnPosition(slot, false),
                    rotation = camp.RespawnRotation(slot, false, start.rotation)
                };
            }
            return start;
        }

        public void OnPrefabInstantiated(GameObject instance, PlayerID player, SceneID scene)
        {
            instance.GetComponent<Player>().AssignJourneyTeam(this, GetSlot(player) / PlayersPerTeam + 1);
        }

        internal IReadOnlyList<int> Checkpoints(int team) => _checkpoints[team - 1];

        internal void Visit(int team, int checkpoint) => _checkpoints[team - 1].Add(checkpoint);

        private int GetSlot(PlayerID player)
        {
            if (ResolveSlot != null)
                return ResolveSlot(player);

            // Direct editor play uses the LocalTransport and has no lobby roster.
            if (!_localSlots.TryGetValue(player, out int slot))
            {
                slot = _localSlots.Count % PlayerCount;
                _localSlots.Add(player, slot);
            }
            return slot;
        }
    }
}
