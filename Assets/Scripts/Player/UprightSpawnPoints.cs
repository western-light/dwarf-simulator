using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Player
{
    [RequireComponent(typeof(PlayerSpawner))]
    public class UprightSpawnPoints : MonoBehaviour, IProvideSpawnPoints
    {
        private PlayerSpawner _spawner;
        private int _next;

        private void Awake()
        {
            _spawner = GetComponent<PlayerSpawner>();
            _spawner.SetRespawnPointProvider(this);
        }

        private void OnDestroy()
        {
            if (_spawner != null)
                _spawner.ResetSpawnPointProvider();
        }

        public SpawnPoint NextSpawnPoint(PlayerID player, SceneID scene)
        {
            var points = _spawner.SpawnPoints;
            if (points.Count == 0)
                return new SpawnPoint { position = transform.position, rotation = Quaternion.identity };

            Transform point = points[_next];
            _next = (_next + 1) % points.Count;

            Vector3 center = Vector3.zero;
            foreach (Transform other in points)
                center += other.position;
            center /= points.Count;

            Vector3 toCenter = Vector3.ProjectOnPlane(center - point.position, Vector3.up);
            if (toCenter.sqrMagnitude < 0.0001f)
                toCenter = Vector3.ProjectOnPlane(point.forward, Vector3.up);
            Quaternion rotation = toCenter.sqrMagnitude < 0.0001f
                ? Quaternion.identity
                : Quaternion.LookRotation(toCenter.normalized, Vector3.up);

            return new SpawnPoint { position = point.position, rotation = rotation };
        }
    }
}
