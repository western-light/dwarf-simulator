using DwarfSimulator.Audio;
using DwarfSimulator.Visuals;
using UnityEngine;

namespace DwarfSimulator.Player
{
    [DisallowMultipleComponent]
    public sealed class PlayerFootprints : MonoBehaviour
    {
        private const int Capacity = 300;
        private const float Lifetime = 60f;
        private const float Length = 0.4f;
        private const float Width = 0.22f;
        private const float StepOffset = 0.12f;
        private const float Stride = 0.5f;
        private const float Lift = 0.025f;
        private const float RayHeight = 0.6f;
        private const float RayLength = 1.4f;
        private const float MinGroundNormalY = 0.6f;

        private static GroundMarkBuffer _buffer;

        private float _stride;
        private Player _player;
        private Vector3 _lastPosition;
        private bool _initialized;
        private bool _leftFoot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _buffer = null;

        private void Awake()
        {
            _player = GetComponent<Player>();
        }

        private void Update()
        {
            if (!_player.isSpawned || _player.IsSeated)
            {
                _initialized = false;
                _stride = 0f;
                return;
            }
            float dt = Time.deltaTime;
            Vector3 position = transform.position;
            if (!_initialized)
            {
                _initialized = true;
                _lastPosition = position;
                return;
            }
            if (dt <= 0f)
                return;

            Vector3 delta = position - _lastPosition;
            _lastPosition = position;
            bool onDirt = TryGround(position, out RaycastHit hit);
            Vector3 flat = Vector3.ProjectOnPlane(delta, hit.normal);
            float moved = flat.magnitude;
            if (!onDirt || moved > 2f || float.IsNaN(moved))
            {
                _stride = 0f;
                return;
            }
            _stride += moved;
            if (_stride < Stride || flat.sqrMagnitude < 0.00001f)
                return;
            _stride %= Stride;
            Place(hit, flat.normalized);
        }

        private bool TryGround(Vector3 position, out RaycastHit hit)
        {
            Vector3 origin = position + Vector3.up * RayHeight;
            if (Physics.Raycast(origin, Vector3.down, out hit, RayLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.normal.y >= MinGroundNormalY
                && hit.collider.transform.root != transform.root)
                return SurfaceAudio.Resolve(hit.collider) == FootstepSurface.Dirt;
            return false;
        }

        private void Place(RaycastHit hit, Vector3 forward)
        {
            if (_buffer == null)
                _buffer = GroundMarkBuffer.Create(
                    "Footprints",
                    GroundMarkTextures.Footprint(),
                    new Color32(10, 7, 5, 255),
                    Capacity,
                    Lifetime);

            float scale = Mathf.Max(0.5f, Mathf.Abs(transform.lossyScale.y));
            Vector3 normal = hit.normal;
            Vector3 side = Vector3.Cross(normal, forward);
            _leftFoot = !_leftFoot;
            float sign = _leftFoot ? -1f : 1f;
            Vector3 center = hit.point + normal * Lift + side * (sign * StepOffset * scale);
            Vector3 along = forward * (Length * 0.5f * scale);
            Vector3 across = side * (sign * Width * 0.5f * scale);
            _buffer.AddQuad(
                center - along - across,
                center - along + across,
                center + along - across,
                center + along + across,
                0f,
                1f,
                225);
        }
    }
}
