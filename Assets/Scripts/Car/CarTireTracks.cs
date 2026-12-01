using DwarfSimulator.Audio;
using DwarfSimulator.Car.Controller;
using DwarfSimulator.Visuals;
using UnityEngine;

namespace DwarfSimulator.Car
{
    [DisallowMultipleComponent]
    public sealed class CarTireTracks : MonoBehaviour
    {
        private const int SegmentsPerWheel = 400;
        private const float Lifetime = 60f;
        private const float MinSegment = 0.3f;
        private const float MaxSegment = 3f;
        private const float Lift = 0.05f;
        private const float TileLength = 0.6f;
        private const float MinSpeed = 0.4f;

        private sealed class Trail
        {
            public Wheel Wheel;
            public bool HasPoint;
            public bool HasEdges;
            public Vector3 Point;
            public Vector3 Left;
            public Vector3 Right;
            public float V;
            public float Time;
        }

        private Trail[] _trails;
        private GroundMarkBuffer _buffer;
        private float _brake;

        public void SetBrake(float brake) => _brake = brake;

        private void Awake()
        {
            var wheels = GetComponentsInChildren<Wheel>();
            _trails = new Trail[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
                _trails[i] = new Trail { Wheel = wheels[i] };
            _buffer = GroundMarkBuffer.Create(
                "Tire Tracks",
                GroundMarkTextures.Tread(),
                new Color32(8, 6, 5, 255),
                Mathf.Max(1, wheels.Length) * SegmentsPerWheel,
                Lifetime);
        }

        private void OnDestroy()
        {
            if (_buffer != null)
                Destroy(_buffer.gameObject);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;
            foreach (var trail in _trails)
                Step(trail);
        }

        private void Step(Trail trail)
        {
            Wheel wheel = trail.Wheel;
            if (wheel == null || !wheel.Grounded || !Probe(wheel, out RaycastHit hit))
            {
                Break(trail);
                return;
            }

            Vector3 normal = hit.normal;
            Vector3 point = hit.point;

            if (!trail.HasPoint)
            {
                trail.HasPoint = true;
                trail.Point = point;
                trail.Time = Time.time;
                return;
            }

            Vector3 travel = point - trail.Point;
            float distance = travel.magnitude;
            if (distance > MaxSegment)
            {
                Break(trail);
                trail.HasPoint = true;
                trail.Point = point;
                trail.Time = Time.time;
                return;
            }
            if (distance < MinSegment)
                return;

            Vector3 direction = Vector3.ProjectOnPlane(travel, normal);
            if (direction.sqrMagnitude < 0.0001f)
                return;
            direction.Normalize();

            float speed = distance / Mathf.Max(Time.time - trail.Time, 0.0001f);
            trail.Time = Time.time;
            float alpha = Intensity(wheel, hit, direction, speed);
            if (alpha <= 0f)
            {
                Break(trail);
                trail.HasPoint = true;
                trail.Point = point;
                trail.Time = Time.time;
                return;
            }

            Vector3 side = Vector3.Cross(normal, direction);
            float half = Mathf.Max(0.11f, wheel.Width * Mathf.Abs(wheel.transform.lossyScale.x) * 0.6f);
            Vector3 lift = normal * Lift;
            Vector3 left = point + lift - side * half;
            Vector3 right = point + lift + side * half;

            if (!trail.HasEdges)
            {
                Vector3 start = trail.Point + lift;
                trail.Left = start - side * half;
                trail.Right = start + side * half;
                trail.HasEdges = true;
            }

            float v1 = trail.V + distance / TileLength;
            _buffer.AddQuad(trail.Left, trail.Right, left, right, trail.V, v1, (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255));
            trail.V = v1;
            trail.Left = left;
            trail.Right = right;
            trail.Point = point;
        }

        private static bool Probe(Wheel wheel, out RaycastHit hit)
        {
            Transform mount = wheel.transform;
            float reach = wheel.SuspensionStroke + wheel.WorldRadius + 0.5f;
            return Physics.Raycast(mount.position, -mount.up, out hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        private float Intensity(Wheel wheel, RaycastHit hit, Vector3 direction, float speed)
        {
            if (speed < MinSpeed)
                return 0f;
            Vector3 forward = Vector3.ProjectOnPlane(wheel.Forward, hit.normal).normalized;
            float slip = 1f - Mathf.Abs(Vector3.Dot(forward, direction));
            float skid = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, 0.2f, slip)) * Mathf.InverseLerp(2f, 6f, speed);
            skid = Mathf.Max(skid, _brake * Mathf.InverseLerp(3f, 12f, speed));
            switch (SurfaceAudio.Resolve(hit.collider))
            {
                case FootstepSurface.Dirt:
                    return Mathf.Lerp(0.7f, 1f, skid);
                case FootstepSurface.Stone:
                case FootstepSurface.Wood:
                case FootstepSurface.Metal:
                    return Mathf.Lerp(0.3f, 0.85f, skid);
                default:
                    return 0f;
            }
        }

        private static void Break(Trail trail)
        {
            trail.HasPoint = false;
            trail.HasEdges = false;
            trail.V = 0f;
        }
    }
}
