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
        [SerializeField] private Transform vehicleRespawnPoint;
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => All.Clear();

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
            Gizmos.DrawWireCube(transform.position + Vector3.forward * 7 + Vector3.up, new Vector3(3, 2, 5));
        }
    }
}
