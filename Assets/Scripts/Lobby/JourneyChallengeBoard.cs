using System.Collections.Generic;
using DwarfSimulator.Car;
using DwarfSimulator.Player;
using DwarfSimulator.Player.Interactor;
using PurrNet;
using UnityEngine;
using Gnome = DwarfSimulator.Player.Player;

namespace DwarfSimulator.Lobby
{
    internal sealed class JourneyChallengeBoard : NetworkBehaviour
    {
        private const int RelayOffset = 12;
        private readonly SyncList<int> _progress = new();
        private readonly SyncList<int> _finishOrder = new();
        private readonly Dictionary<(int stage, int part), Collider> _stations = new();
        private readonly List<Gate> _gates = new();
        private readonly Dictionary<(int stage, int team), DriveAttempt> _attempts = new();
        private readonly Dictionary<(int stage, int team), float> _relayDeadlines = new();
        private readonly Dictionary<(int stage, int team), int> _lanterns = new();
        private readonly Dictionary<(int stage, int part), Lantern> _lanternViews = new();
        private readonly List<(int stage, int team)> _expired = new();
        private JourneyRoute _route;
        private CarPlace[] _cars;
        private float _nextCollisionSync;

        private sealed class Gate
        {
            public int Stage;
            public Collider Barrier;
            public Transform Door;
            public Vector3 ClosedPosition;
            public Vector3 OpeningOffset;
            public Quaternion ClosedRotation, OpenRotation;
            public float Openness;
        }

        private sealed class Lantern
        {
            public Renderer Glass;
            public Material Dark, Lit;
        }

        private const float LanternWindow = 75f;

        private struct DriveAttempt
        {
            public float Started;
            public int Next;
        }

        internal void Configure(JourneyRoute route, CarPlace[] cars)
        {
            _route = route;
            _cars = cars;
            // Editor previews regenerate the world on the same board.
            _stations.Clear();
            _gates.Clear();
            _lanternViews.Clear();
        }

        protected override void OnSpawned(bool asServer)
        {
            if (asServer && _progress.Count == 0)
                for (int i = 0; i < JourneyTeams.TeamCount; i++)
                    _progress.Add(0);
            if (asServer)
                Gnome.JourneyFinished += RecordFinish;
        }

        protected override void OnDespawned()
        {
            Gnome.JourneyFinished -= RecordFinish;
        }

        /// <summary>Team on the given podium step (0 = winner), or 0 while nobody has finished there.</summary>
        internal int FinishedTeam(int place) => place >= 0 && place < _finishOrder.Count ? _finishOrder[place] : 0;

        private void RecordFinish(int team)
        {
            if (!isServer || team <= 0 || _finishOrder.Contains(team)) return;
            _finishOrder.Add(team);
            string place = _finishOrder.Count switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => _finishOrder.Count + "th" };
            TeamMessage(team, $"You finished {place}! Climb onto the podium.");
        }

        internal void RegisterGate(int stage, Collider barrier, Transform door, Vector3 openingOffset)
        {
            _gates.Add(new Gate
            {
                Stage = stage, Barrier = barrier, Door = door, ClosedPosition = door.localPosition,
                OpeningOffset = openingOffset, ClosedRotation = door.localRotation, OpenRotation = door.localRotation
            });
        }

        /// <summary>A gate that swings open (drawbridge leaf) instead of sliding.</summary>
        internal void RegisterGate(int stage, Collider barrier, Transform door, Quaternion openingTurn)
        {
            _gates.Add(new Gate
            {
                Stage = stage, Barrier = barrier, Door = door, ClosedPosition = door.localPosition,
                ClosedRotation = door.localRotation, OpenRotation = door.localRotation * openingTurn
            });
        }

        internal void RegisterLantern(int stage, int part, Renderer glass, Material lit)
        {
            _lanternViews[(stage, part)] = new Lantern { Glass = glass, Dark = glass.sharedMaterial, Lit = lit };
        }

        internal void RegisterStation(int stage, int part, Collider station, Interactable interaction, string action)
        {
            _stations.Add((stage, part), station);
            var choice = new Choice { Name = action, Default = true, Color = Color.white, OnInteract = new() };
            choice.OnInteract.AddListener(player =>
            {
                if (player.isOwner && isSpawned)
                    UseStationRpc(stage, part);
            });
            interaction.AddChoice(choice);
        }

        private int Progress(int team) => team > 0 && team <= _progress.Count ? _progress[team - 1] : 0;
        internal bool IsComplete(int team, int stage) => (Progress(team) & Bit(stage)) != 0;
        private bool IsPowered(int team, int stage) => (Progress(team) & (Bit(stage) << RelayOffset)) != 0;
        private static int Bit(int stage) => 1 << (stage - 1);

        internal string MissingObjective(int team, int checkpoint)
        {
            if (_route == null || team <= 0) return null;
            for (int i = 1; i < checkpoint; i++)
            {
                if (!IsComplete(team, i))
                    return $"Clear stage {i}: {Title(_route.Sections[i].Event)}";
            }
            return null;
        }

        [ServerRpc(requireOwnership: false)]
        private void UseStationRpc(int stage, int part, RPCInfo info = default)
        {
            if (!_stations.TryGetValue((stage, part), out var station) ||
                !Gnome.TryGetPlayer(info.sender, out var player) || !player || player.JourneyTeam <= 0 ||
                player.IsDead || player.IsSeated || player.JourneyTransition ||
                player.gameObject.scene != gameObject.scene || !player.TryGetComponent(out PlayerInteract input))
                return;

            Vector3 eye = player.transform.position + Vector3.up * .8f;
            if ((eye - station.ClosestPoint(eye)).sqrMagnitude > Mathf.Pow(input.InteractDistance + .35f, 2))
                return;

            int team = player.JourneyTeam;
            if (IsComplete(team, stage))
            {
                ReportRpc(info.sender, "Your crew already opened this gate.");
                return;
            }

            if (_route.Sections[stage].Event == RoadEvent.LanternHunt)
            {
                LightLantern(stage, part, team, info.sender);
                return;
            }

            if (_route.Sections[stage].Event == RoadEvent.Drawbridge)
            {
                Complete(team, stage, "The drawbridge comes down for your crew! Drive across and pick up your jumper.");
                return;
            }

            bool flood = _route.Sections[stage].Event == RoadEvent.Floodgate;
            var key = (stage, team);
            int relay = Bit(stage) << RelayOffset;
            if (part == 0)
            {
                _progress[team - 1] = Progress(team) | relay;
                if (flood)
                {
                    _relayDeadlines[key] = Time.time + 24f;
                    TeamMessage(team, "Relay powered for 24 seconds. Use the winch now.");
                }
                else
                    TeamMessage(team, "First chain released. Follow the markers to the second chain.");
                return;
            }

            if (!IsPowered(team, stage))
                ReportRpc(info.sender, flood ? "Start the relay before using the winch." : "Release the first chain before the second.");
            else if (flood && (!_relayDeadlines.TryGetValue(key, out float expiry) || expiry < Time.time))
            {
                _progress[team - 1] = Progress(team) & ~relay;
                ReportRpc(info.sender, "The relay lost power. Restart it and coordinate with your partner.");
            }
            else
            {
                _relayDeadlines.Remove(key);
                Complete(team, stage, flood ? "Floodgate open for your crew." : "Timber moved. Your crew can pass.");
            }
        }

        private void LightLantern(int stage, int part, int team, PlayerID sender)
        {
            var key = (stage, team);
            _lanterns.TryGetValue(key, out int lit);
            if ((lit & (1 << part)) != 0)
            {
                ReportRpc(sender, "This lantern already burns. Find the others!");
                return;
            }
            if (lit == 0)
                _relayDeadlines[key] = Time.time + LanternWindow;
            lit |= 1 << part;
            _lanterns[key] = lit;
            int count = (lit & 1) + (lit >> 1 & 1) + (lit >> 2 & 1);
            ShowLanterns(team, stage, lit);
            if (count < 3)
            {
                float left = _relayDeadlines.TryGetValue(key, out float expiry) ? expiry - Time.time : LanternWindow;
                TeamMessage(team, $"Lantern {count}/3 lit. Light the others within {Mathf.CeilToInt(left)} seconds!");
                return;
            }
            _relayDeadlines.Remove(key);
            Complete(team, stage, "All three lanterns burn. The roots sink away for your crew!");
        }

        private void ShowLanterns(int team, int stage, int lit)
        {
            foreach (var player in FindObjectsByType<Gnome>())
                if (player.isSpawned && player.JourneyTeam == team && player.owner.HasValue &&
                    player.gameObject.scene == gameObject.scene)
                    LanternRpc(player.owner.Value, stage, lit);
        }

        [TargetRpc]
        private void LanternRpc(PlayerID target, int stage, int lit)
        {
            for (int part = 0; part < 3; part++)
                if (_lanternViews.TryGetValue((stage, part), out var lantern) && lantern.Glass)
                    lantern.Glass.sharedMaterial = (lit & (1 << part)) != 0 ? lantern.Lit : lantern.Dark;
        }

        private void ExpireLanterns()
        {
            _expired.Clear();
            foreach (var pair in _lanterns)
                if (pair.Value != 0 && !IsComplete(pair.Key.team, pair.Key.stage) &&
                    (!_relayDeadlines.TryGetValue(pair.Key, out float expiry) || expiry < Time.time))
                    _expired.Add(pair.Key);
            foreach (var key in _expired)
            {
                _lanterns[key] = 0;
                _relayDeadlines.Remove(key);
                ShowLanterns(key.team, key.stage, 0);
                TeamMessage(key.team, "The lanterns flickered out. Split up and light all three together!");
            }
        }

        internal void DriveThrough(CarPlace car, int stage, int part, bool jump, Vector3 forward)
        {
            if (!isServer || !car.IsServerSimulated || !car.HasDrivingCrew || car.JourneyTeam <= 0)
                return;
            float speed = Vector3.Dot(car.Body.linearVelocity, forward);
            bool bounce = _route.Sections[stage].Event == RoadEvent.MushroomBounce;
            if (speed < (jump && part == 0 ? bounce ? 5f : 7.5f : 1.5f))
                return;

            int team = car.JourneyTeam;
            var key = (stage, team);
            _attempts.TryGetValue(key, out var state);
            bool alreadyCleared = IsComplete(team, stage);
            if (jump && part == 0)
            {
                // A failed jump can be retried after recovery, and completed jumps remain traversable.
                if (state.Next == 1 && Time.time - state.Started < 2.5f) return;
                _attempts[key] = new DriveAttempt { Started = Time.time, Next = 1 };
                // The mushroom cap throws cars high over the fallen giant; the ravine ramp sends them long.
                car.Body.linearVelocity = bounce
                    ? forward * Mathf.Clamp(speed + 1f, 11f, 14f) + Vector3.up * 10.5f
                    : forward * Mathf.Clamp(speed + 2.5f, 12f, 17f) + Vector3.up * 5.7f;
                return;
            }
            if (alreadyCleared) return;

            if (!jump && part == 0)
            {
                _attempts[key] = new DriveAttempt { Started = Time.time, Next = 1 };
                return;
            }
            if (state.Next != part) return;
            if (jump && Time.time - state.Started > 6f) return;

            if (jump || part == 2)
            {
                _attempts.Remove(key);
                Complete(team, stage, Title(_route.Sections[stage].Event) + " cleared.");
            }
            else
                _attempts[key] = new DriveAttempt { Started = state.Started, Next = part + 1 };
        }

        private void Complete(int team, int stage, string message)
        {
            _progress[team - 1] = Progress(team) | Bit(stage);
            _nextCollisionSync = 0;
            TeamMessage(team, message);
        }

        private void TeamMessage(int team, string message)
        {
            foreach (var player in FindObjectsByType<Gnome>())
                if (player.isSpawned && player.JourneyTeam == team && player.owner.HasValue &&
                    player.gameObject.scene == gameObject.scene)
                    ReportRpc(player.owner.Value, message);
        }

        [TargetRpc]
        private void ReportRpc(PlayerID target, string message) => FindAnyObjectByType<InteractorUI>()?.ShowMessage(message);

        private void Update()
        {
            if (!isSpawned || _route == null) return;

            int viewTeam = Gnome.TryGetLocal(out var local) && local ? local.JourneyTeam : 0;
            foreach (var gate in _gates)
            {
                if (viewTeam <= 0) continue;
                float target = IsComplete(viewTeam, gate.Stage) ? 1f : 0f;
                if (Mathf.Approximately(gate.Openness, target)) continue;
                gate.Openness = Mathf.MoveTowards(gate.Openness, target, Time.deltaTime * .68f);
                float eased = Mathf.SmoothStep(0f, 1f, gate.Openness);
                gate.Door.localPosition = gate.ClosedPosition + gate.OpeningOffset * eased;
                gate.Door.localRotation = Quaternion.Slerp(gate.ClosedRotation, gate.OpenRotation, eased);
            }

            if (Time.unscaledTime < _nextCollisionSync) return;
            _nextCollisionSync = Time.unscaledTime + .3f;
            if (isServer) ExpireLanterns();
            var players = FindObjectsByType<Gnome>();
            foreach (var gate in _gates)
            {
                if (isServer)
                    foreach (var car in _cars)
                        if (IsComplete(car.JourneyTeam, gate.Stage))
                            IgnoreBarrier(gate.Barrier, car.GetComponentsInChildren<Collider>());

                // Owned player movement is simulated locally. Apply the same rule on the server for recovery.
                foreach (var player in players)
                    if (player.isSpawned && (isServer || player.isOwner) && player.gameObject.scene == gameObject.scene &&
                        IsComplete(player.JourneyTeam, gate.Stage))
                        IgnoreBarrier(gate.Barrier, player.GetComponents<Collider>());
            }
        }

        private static void IgnoreBarrier(Collider barrier, Collider[] colliders)
        {
            foreach (var collider in colliders)
                if (collider.enabled && !Physics.GetIgnoreCollision(barrier, collider))
                    Physics.IgnoreCollision(barrier, collider);
        }

        internal static string Title(RoadEvent roadEvent) => roadEvent switch
        {
            RoadEvent.LoggingGate => "Logging blockade",
            RoadEvent.Floodgate => "Floodgate",
            RoadEvent.RavineJump => "Ravine jump",
            RoadEvent.QuarrySlalom => "Quarry slalom",
            RoadEvent.SheepDrive => "Stockyard slalom",
            RoadEvent.RopeBridge => "Rope bridge",
            RoadEvent.LanternHunt => "Lantern hunt",
            RoadEvent.MushroomBounce => "Mushroom bounce",
            RoadEvent.Drawbridge => "Drawbridge",
            _ => "Road"
        };
    }
}
