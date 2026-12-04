using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.Player
{
    /// <summary>Placed campfires are identified by their scene and position, not discovery order.</summary>
    public sealed class CampfireCheckpoint : MonoBehaviour
    {
        [SerializeField] private string checkpointName = "Campfire";
        [SerializeField, Min(1)] private float activationRadius = 6f;
        [SerializeField] private bool alwaysLit;
        [SerializeField] private bool journeyFinish;
        [SerializeField] private Transform[] respawnPoints;
        [Tooltip("Déplace et tourne ce repère pour choisir la position et le sens de la voiture.")]
        [SerializeField] private Transform vehicleRespawnPoint;
        [Tooltip("Une place par équipe (équipe 1 = première place). Vide : la voiture utilise le point de reprise ci-dessus.")]
        [SerializeField] private Transform[] vehicleBays;
        private ParticleSystem[] _flames;
        private Light[] _lights;
        private AudioSource[] _audio;
        private bool _lit;
        public static readonly List<CampfireCheckpoint> All = new();
        public int Key { get; private set; }
        public string DisplayName => checkpointName;
        public float Radius => activationRadius;
        public bool IsLobby => alwaysLit || gameObject.scene.name == "MenuScene";
        public bool Lit => _lit;
        public bool IsJourneyFinish => journeyFinish;
        public System.Func<Player, string> ActivationBlock { get; set; }
        public Transform VehicleRespawnPoint => vehicleRespawnPoint;

        public void Configure(int key, string label, Transform parking, bool finish, float radius,
            Transform[] bays = null, Transform[] spawns = null)
        {
            Key = key;
            checkpointName = label;
            vehicleRespawnPoint = parking;
            journeyFinish = finish;
            activationRadius = radius;
            vehicleBays = bays;
            if (spawns is { Length: > 0 }) respawnPoints = spawns;
        }

        public bool IsInVehicleParking(Vector3 position)
        {
            Vector3 offset = position - (vehicleRespawnPoint ? vehicleRespawnPoint.position : transform.position);
            return Mathf.Abs(offset.y) <= 4f && new Vector2(offset.x, offset.z).sqrMagnitude <= 16f * 16f;
        }

        /// <summary>Finds a free spot for a recovered vehicle, preferring the bay reserved for its team.</summary>
        public bool TryGetVehicleSpawn(Transform vehicle, Quaternion fallback, out Pose pose, int team = 0)
        {
            if (vehicleBays is { Length: > 0 })
            {
                int preferred = team > 0 ? (team - 1) % vehicleBays.Length : 0;
                for (int i = 0; i < vehicleBays.Length; i++)
                {
                    var bay = vehicleBays[(preferred + i) % vehicleBays.Length];
                    if (!bay) continue;
                    var bayRotation = Quaternion.Euler(0f, bay.eulerAngles.y, 0f);
                    if (!IsVehicleSpawnClear(bay.position, bayRotation, vehicle)) continue;
                    pose = new Pose(bay.position, bayRotation);
                    return true;
                }
            }

            Vector3 position = RespawnPosition(0, true);
            Quaternion rotation = RespawnRotation(0, true, fallback);
            if (IsVehicleSpawnClear(position, rotation, vehicle))
            {
                pose = new Pose(position, rotation);
                return true;
            }

            // Give independently recovered cars space if the authored bay is already occupied.
            float baseY = position.y;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float distance = attempt < 4 ? 4.5f : 8f;
                Vector3 side = Quaternion.Euler(0, 90f * (attempt % 4), 0) * Vector3.forward;
                Vector3 candidate = position + rotation * side * distance;
                if (!Physics.Raycast(candidate + Vector3.up * 3f, Vector3.down, out var hit, 8f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.rigidbody || hit.normal.y < .8f || Mathf.Abs(baseY - hit.point.y) > 2.5f)
                    continue;
                candidate.y = hit.point.y + .5f;
                if (IsVehicleSpawnClear(candidate, rotation, vehicle))
                {
                    pose = new Pose(candidate, rotation);
                    return true;
                }
            }

            pose = default;
            return false;
        }

        private static bool IsVehicleSpawnClear(Vector3 position, Quaternion rotation, Transform vehicle)
        {
            var halfExtents = new Vector3(1.25f, .52f, 2.2f);
            var overlaps = Physics.OverlapBox(position + Vector3.up * .74f, halfExtents, rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            foreach (var collider in overlaps)
            {
                if (vehicle && collider.transform.IsChildOf(vehicle))
                    continue;
                if (!collider.isTrigger || collider.GetComponentInParent<JourneyHazard>())
                    return false;
            }
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => All.Clear();

        private void Awake()
        {
            Key = StableKey(gameObject.scene.path, transform.position);
            _flames = GetComponentsInChildren<ParticleSystem>(true);
            _lights = GetComponentsInChildren<Light>(true);
            _audio = GetComponentsInChildren<AudioSource>(true);
            SetLit(IsLobby);
        }
        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() => All.Remove(this);

        public static int StableKey(string scene, Vector3 position)
        {
            unchecked
            {
                int hash = 17;
                foreach (char c in scene) hash = hash * 31 + c;
                hash = hash * 31 + Mathf.RoundToInt(position.x * 100);
                hash = hash * 31 + Mathf.RoundToInt(position.y * 100);
                hash = hash * 31 + Mathf.RoundToInt(position.z * 100);
                return hash == 0 ? 1 : hash;
            }
        }

        public static CampfireCheckpoint Find(int key)
        {
            foreach (var camp in All) if (camp && camp.Key == key && !camp.IsLobby) return camp;
            return null;
        }

        public void SetLit(bool lit)
        {
            _lit = lit;
            if (_flames != null) foreach (var flame in _flames)
            {
                if (lit) { if (!flame.isPlaying) flame.Play(); }
                else flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (_lights != null) foreach (var light in _lights) light.enabled = lit;
            if (_audio != null) foreach (var source in _audio)
            {
                if (lit && source.loop && !source.isPlaying) source.Play();
                else if (!lit) source.Stop();
            }
        }

        public Vector3 RespawnPosition(int index, bool vehicle)
        {
            if (vehicle && vehicleRespawnPoint) return vehicleRespawnPoint.position;
            if (!vehicle && respawnPoints != null && respawnPoints.Length > 0 && respawnPoints[index % respawnPoints.Length])
                return respawnPoints[index % respawnPoints.Length].position;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float angle = (index * 137.5f + attempt * 45f) * Mathf.Deg2Rad;
                Vector3 offset = vehicle ? new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * 7f :
                    new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 3f;
                Vector3 position = transform.position + offset;
                // The supplied fire root is rotated; recovery always uses world-up.
                var hits = Physics.RaycastAll(position + Vector3.up * 12, Vector3.down, 40f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                bool grounded = false;
                foreach (var hit in hits)
                {
                    if (hit.rigidbody || hit.collider.GetComponentInParent<JourneyHazard>() || hit.normal.y < .65f) continue;
                    position.y = hit.point.y + (vehicle ? 1.2f : .8f);
                    grounded = true; break;
                }
                if (!grounded) continue;
                Vector3 half = vehicle ? new Vector3(1.3f, .65f, 2.4f) : new Vector3(.35f, .5f, .35f);
                var overlaps = Physics.OverlapBox(position + Vector3.up * .5f, half, Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                bool safe = true;
                foreach (var collider in overlaps)
                {
                    if (collider.GetComponentInParent<JourneyHazard>() || !collider.isTrigger) { safe = false; break; }
                }
                if (safe) return position;
            }
            // A designer can set exact spawn transforms for narrow roads or unusual terrain.
            return transform.position + Vector3.up * (vehicle ? 2f : 1f);
        }

        public Quaternion RespawnRotation(int index, bool vehicle, Quaternion fallback)
        {
            Transform point = vehicle ? vehicleRespawnPoint : respawnPoints != null && respawnPoints.Length > 0
                ? respawnPoints[index % respawnPoints.Length] : null;
            return point ? Quaternion.Euler(0, point.eulerAngles.y, 0) : fallback;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, .65f, .2f, .7f);
            Gizmos.DrawWireSphere(transform.position, activationRadius);
            Gizmos.color = Color.cyan;
            Vector3 position = vehicleRespawnPoint ? vehicleRespawnPoint.position : transform.position + Vector3.forward * 7f;
            Quaternion rotation = RespawnRotation(0, true, Quaternion.identity);
            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(position, rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.up * .7f, new Vector3(2.5f, 1.4f, 4.4f));
            Gizmos.DrawLine(Vector3.up * .7f, new Vector3(0, .7f, 3.2f));
            Gizmos.DrawLine(new Vector3(0, .7f, 3.2f), new Vector3(.45f, .7f, 2.65f));
            Gizmos.DrawLine(new Vector3(0, .7f, 3.2f), new Vector3(-.45f, .7f, 2.65f));
            Gizmos.matrix = previous;
            if (vehicleBays == null) return;
            Gizmos.color = new Color(.4f, 1f, .5f, .8f);
            foreach (var bay in vehicleBays)
            {
                if (!bay) continue;
                Gizmos.matrix = Matrix4x4.TRS(bay.position, Quaternion.Euler(0f, bay.eulerAngles.y, 0f), Vector3.one);
                Gizmos.DrawWireCube(Vector3.up * .7f, new Vector3(2.3f, 1.4f, 4.3f));
            }
            Gizmos.matrix = previous;
        }
    }
}
