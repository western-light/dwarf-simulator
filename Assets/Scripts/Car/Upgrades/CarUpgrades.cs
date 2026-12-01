using System.Collections.Generic;
using DwarfSimulator.Car.Controller;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public class CarUpgrades : MonoBehaviour
    {
        private const float DesignWheelRadius = 0.3f;
        private const float HoodSampleStep = 0.2f;
        private const float HoodRiseThreshold = 0.4f;
        private const float HoodReferenceDistance = 1f;
        private const float HoodFallbackLength = 2.5f;
        private const float EngineScaleRatio = 0.8f;
        private const float EngineBuriedFraction = 0.55f;
        private const float GogglesScale = 1.15f;
        private const float GogglesFrontOffset = 0.045f;

        private sealed class SlotVisual
        {
            public readonly List<GameObject> Instances = new List<GameObject>();
            public readonly List<Renderer> Hidden = new List<Renderer>();
        }

        private readonly SlotVisual[] _visuals = new SlotVisual[CarUpgradeSlots.Count];
        private readonly int[] _applied = new int[CarUpgradeSlots.Count];
        private readonly HashSet<GameObject> _instances = new HashSet<GameObject>();
        private CarControllerBase _car;
        private CarCockpit _cockpit;
        private bool _measured;
        private float _carScale = 1f;
        private Vector3 _hoodAnchor;
        private CarUpgradeDefinition _vision;
        private CarUpgradeDefinition _gogglesDefinition;
        private Player.Player _wearer;
        private Player.Player _gogglesWearer;
        private GameObject _goggles;
        private bool _gogglesWarned;

        private CarUpgradeStats _damagePenalty;

        public CarUpgradeStats Stats { get; private set; }

        public void Initialize(CarControllerBase car, CarCockpit cockpit)
        {
            _car = car;
            _cockpit = cockpit;
            for (int i = 0; i < _visuals.Length; i++)
            {
                _visuals[i] = new SlotVisual();
                _applied[i] = -1;
            }
        }

        public void SetDamagePenalty(CarUpgradeStats penalty)
        {
            _damagePenalty = penalty;
            _car.ApplyUpgrades(Stats + _damagePenalty);
        }

        public void SetWearer(Player.Player player)
        {
            _wearer = player;
        }

        public void Apply(CarLoadout loadout)
        {
            EnsureMeasured();
            Stats = loadout.Stats();
            var wheels = CarUpgradeCatalog.Get(loadout.Get(CarUpgradeSlot.Wheels));
            _car.SetTireTread(wheels != null ? wheels.Tread : TireTread.Road);
            _car.ApplyUpgrades(Stats + _damagePenalty);

            for (int i = 0; i < CarUpgradeSlots.Count; i++)
            {
                int id = loadout.Get((CarUpgradeSlot)i);
                if (_applied[i] == id)
                    continue;
                _applied[i] = id;
                RebuildVisual((CarUpgradeSlot)i, CarUpgradeCatalog.Get(id));
            }
        }

        private void Update()
        {
            bool wanted = _vision != null && _vision.VisualPrefab != null && _wearer != null;
            if (_goggles != null && (!wanted || _gogglesWearer != _wearer || _gogglesDefinition != _vision))
                DestroyGoggles();
            if (wanted && _goggles == null)
                AttachGoggles();
        }

        private void OnDestroy()
        {
            DestroyGoggles();
        }

        private void EnsureMeasured()
        {
            if (_measured)
                return;
            _measured = true;

            float radiusSum = 0f;
            int count = 0;
            if (_car.Wheels != null)
            {
                foreach (Wheel wheel in _car.Wheels)
                {
                    if (wheel == null)
                        continue;
                    radiusSum += wheel.WorldRadius;
                    count++;
                }
            }
            _carScale = count > 0 ? radiusSum / count / DesignWheelRadius : 1f;
            _hoodAnchor = FindHoodAnchor();
        }

        private void RebuildVisual(CarUpgradeSlot slot, CarUpgradeDefinition definition)
        {
            SlotVisual visual = _visuals[(int)slot];
            foreach (GameObject instance in visual.Instances)
            {
                if (instance == null)
                    continue;
                _instances.Remove(instance);
                Destroy(instance);
            }
            visual.Instances.Clear();
            foreach (Renderer renderer in visual.Hidden)
                if (renderer != null)
                    renderer.enabled = true;
            visual.Hidden.Clear();

            if (slot == CarUpgradeSlot.Vision)
            {
                _vision = definition;
                return;
            }

            if (definition == null || definition.VisualPrefab == null)
                return;

            switch (slot)
            {
                case CarUpgradeSlot.Wheels:
                    foreach (Wheel wheel in _car.Wheels)
                    {
                        if (wheel.Model == null)
                            continue;
                        bool mirror = definition.MirrorOnLeftSide &&
                                      transform.InverseTransformPoint(wheel.transform.position).x < 0f;
                        HideRenderers(visual, wheel.Model);
                        wheel.Model.SetPositionAndRotation(wheel.Center, wheel.Rotation);
                        Vector3 axle = wheel.Rotation * (mirror ? Vector3.left : Vector3.right);
                        visual.Instances.Add(SpawnDisc(definition, wheel.Model, wheel.Rotation, wheel.Center, axle,
                            wheel.WorldRadius, 0f));
                    }
                    break;
                case CarUpgradeSlot.Brakes:
                    foreach (Wheel wheel in _car.Wheels)
                    {
                        if (wheel.Model == null)
                            continue;
                        wheel.Model.SetPositionAndRotation(wheel.Center, wheel.Rotation);
                        visual.Instances.Add(SpawnDisc(definition, wheel.Model, wheel.Rotation, wheel.Center,
                            wheel.Rotation * Vector3.right, 0f, wheel.WorldRadius / DesignWheelRadius));
                    }
                    break;
                case CarUpgradeSlot.SteeringWheel:
                    if (_cockpit != null && _cockpit.SteeringWheel != null)
                    {
                        HideRenderers(visual, _cockpit.SteeringWheel);
                        visual.Instances.Add(SpawnDisc(definition, _cockpit.SteeringWheel, transform.rotation,
                            _cockpit.SteeringCenter, _cockpit.SteeringAxis, _cockpit.SteeringRim, 0f));
                    }
                    break;
                case CarUpgradeSlot.Engine:
                    visual.Instances.Add(SpawnOnHood(definition));
                    break;
            }
        }

        private void HideRenderers(SlotVisual visual, Transform target)
        {
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || IsUpgradeInstance(renderer.transform))
                    continue;
                renderer.enabled = false;
                visual.Hidden.Add(renderer);
            }
        }

        private bool IsUpgradeInstance(Transform candidate)
        {
            for (Transform current = candidate; current != null; current = current.parent)
                if (_instances.Contains(current.gameObject))
                    return true;
            return false;
        }

        private GameObject Spawn(CarUpgradeDefinition definition, Transform parent, Quaternion frame)
        {
            GameObject instance = Instantiate(definition.VisualPrefab, parent);
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>())
                Destroy(collider);
            foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>())
                Destroy(body);

            Transform t = instance.transform;
            t.rotation = frame * definition.VisualPrefab.transform.localRotation;
            SetWorldScale(t, Vector3.one);
            _instances.Add(instance);
            return instance;
        }

        private GameObject SpawnDisc(CarUpgradeDefinition definition, Transform parent, Quaternion frame,
            Vector3 center, Vector3 axis, float fitRadius, float fixedScale)
        {
            GameObject instance = Spawn(definition, parent, frame);
            Transform t = instance.transform;
            if (!TryMeasure(t, out Bounds bounds))
            {
                t.position = center;
                return instance;
            }

            int thin = ThinnestAxis(bounds.size);
            Vector3 face = Vector3.zero;
            face[thin] = -1f;
            Quaternion inversePrefab = Quaternion.Inverse(definition.VisualPrefab.transform.localRotation);
            Vector3 localUp = inversePrefab * Vector3.up;
            if (Mathf.Abs(Vector3.Dot(localUp, face)) > 0.99f)
                localUp = inversePrefab * Vector3.forward;
            Vector3 worldUp = Vector3.ProjectOnPlane(frame * Vector3.up, axis);
            if (worldUp.sqrMagnitude < 1e-4f)
                worldUp = Vector3.ProjectOnPlane(frame * Vector3.forward, axis);
            t.rotation = Quaternion.LookRotation(axis, worldUp) *
                         Quaternion.Inverse(Quaternion.LookRotation(face, localUp));

            float radius = Mathf.Max(bounds.extents[(thin + 1) % 3], bounds.extents[(thin + 2) % 3]);
            float scale = fitRadius > 0f && radius > 0f ? fitRadius / radius : fixedScale;
            SetWorldScale(t, definition.VisualScale * scale);
            t.rotation *= Quaternion.Euler(definition.VisualEuler);
            t.position = center + transform.TransformVector(definition.VisualPosition) - t.TransformVector(bounds.center);
            return instance;
        }

        private GameObject SpawnOnHood(CarUpgradeDefinition definition)
        {
            GameObject instance = Spawn(definition, transform, transform.rotation);
            Transform t = instance.transform;
            SetWorldScale(t, definition.VisualScale * (_carScale * EngineScaleRatio));
            t.rotation *= Quaternion.Euler(definition.VisualEuler);
            if (!TryMeasure(t, out Bounds bounds))
            {
                t.position = transform.TransformPoint(_hoodAnchor);
                return instance;
            }

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            foreach (Vector3 corner in Corners(bounds))
            {
                Vector3 p = transform.InverseTransformPoint(t.TransformPoint(corner));
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }

            Vector3 anchor = _hoodAnchor + definition.VisualPosition;
            var delta = new Vector3(
                anchor.x - (min.x + max.x) * 0.5f,
                anchor.y - EngineBuriedFraction * (max.y - min.y) - min.y,
                anchor.z - (min.z + max.z) * 0.5f);
            t.position += transform.TransformVector(delta);
            return instance;
        }

        private void AttachGoggles()
        {
            Player.GnomeAvatar avatar = _wearer.GetComponentInChildren<Player.GnomeAvatar>();
            if (avatar == null || !avatar.HasModel)
            {
                WarnGoggles("Goggles waiting: the driver has no gnome avatar model yet.");
                return;
            }
            Transform head = avatar.HeadBone;
            if (head == null || !avatar.TryGetEyeCenter(out Vector3 eyes))
            {
                WarnGoggles("Goggles cannot attach: the gnome head bone was not found.");
                return;
            }

            CarUpgradeDefinition definition = _vision;
            float headScale = avatar.ModelScale;
            Quaternion facing = head.rotation;
            Vector3 forward = facing * Vector3.forward;
            GameObject instance = Spawn(definition, head, facing);
            Transform t = instance.transform;
            SetWorldScale(t, definition.VisualScale * (GogglesScale * headScale));
            t.rotation *= Quaternion.Euler(definition.VisualEuler);

            if (TryMeasure(t, out Bounds bounds))
            {
                float front = float.MinValue;
                foreach (Vector3 corner in Corners(bounds))
                    front = Mathf.Max(front, Vector3.Dot(t.TransformPoint(corner) - eyes, forward));
                Vector3 center = t.TransformPoint(bounds.center);
                Vector3 shift = Vector3.ProjectOnPlane(eyes - center, forward) +
                                forward * (GogglesFrontOffset * headScale - front);
                t.position += shift + facing * (definition.VisualPosition * headScale);
            }
            else
            {
                t.position = eyes;
            }

            _goggles = instance;
            _gogglesWarned = false;
            _gogglesDefinition = definition;
            _gogglesWearer = _wearer;
        }

        private void WarnGoggles(string message)
        {
            if (_gogglesWarned)
                return;
            _gogglesWarned = true;
            Debug.LogWarning(message, this);
        }

        private void DestroyGoggles()
        {
            if (_goggles != null)
            {
                _instances.Remove(_goggles);
                Destroy(_goggles);
            }
            _goggles = null;
            _gogglesDefinition = null;
            _gogglesWearer = null;
        }

        private Vector3 FindHoodAnchor()
        {
            var triangles = new List<Vector3>();
            var wheelModels = new List<Transform>();
            if (_car.Wheels != null)
                foreach (Wheel wheel in _car.Wheels)
                    if (wheel != null && wheel.Model != null)
                        wheelModels.Add(wheel.Model);

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = filter.sharedMesh;
                MeshRenderer meshRenderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || !mesh.isReadable || meshRenderer == null || !meshRenderer.enabled ||
                    IsUpgradeInstance(filter.transform) || filter.GetComponentInParent<Player.Player>() != null ||
                    IsUnderAny(filter.transform, wheelModels))
                    continue;

                Matrix4x4 toCar = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Vector3[] vertices = mesh.vertices;
                var points = new Vector3[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    points[i] = toCar.MultiplyPoint3x4(vertices[i]);
                    min = Vector3.Min(min, points[i]);
                    max = Vector3.Max(max, points[i]);
                }
                int[] indices = mesh.triangles;
                for (int i = 0; i < indices.Length; i++)
                    triangles.Add(points[indices[i]]);
            }

            if (triangles.Count == 0)
            {
                Debug.LogWarning("Car body mesh is not readable, engine upgrades fall back to the car origin.", this);
                return Vector3.up;
            }

            float centerX = (min.x + max.x) * 0.5f;
            float front = max.z;
            float referenceZ = front - HoodReferenceDistance;
            float hoodHeight = TopAt(triangles, centerX, referenceZ);
            if (float.IsNegativeInfinity(hoodHeight))
            {
                Debug.LogWarning("Could not locate the car hood, engine upgrades fall back to the car front.", this);
                return new Vector3(centerX, max.y * 0.6f, front - HoodFallbackLength * 0.5f);
            }

            float cowlZ = front - HoodFallbackLength;
            for (float z = referenceZ; z > min.z; z -= HoodSampleStep)
            {
                float height = TopAt(triangles, centerX, z);
                if (float.IsNegativeInfinity(height) || height <= hoodHeight + HoodRiseThreshold)
                    continue;
                cowlZ = z;
                break;
            }

            float anchorZ = (front + cowlZ) * 0.5f;
            float anchorHeight = TopAt(triangles, centerX, anchorZ);
            return new Vector3(centerX, float.IsNegativeInfinity(anchorHeight) ? hoodHeight : anchorHeight, anchorZ);
        }

        private static float TopAt(List<Vector3> triangles, float x, float z)
        {
            float top = float.NegativeInfinity;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = triangles[i];
                Vector3 b = triangles[i + 1];
                Vector3 c = triangles[i + 2];
                float denominator = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(denominator) < 1e-8f)
                    continue;
                float wa = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / denominator;
                float wb = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / denominator;
                float wc = 1f - wa - wb;
                if (wa < -1e-5f || wb < -1e-5f || wc < -1e-5f)
                    continue;
                top = Mathf.Max(top, wa * a.y + wb * b.y + wc * c.y);
            }
            return top;
        }

        private static bool IsUnderAny(Transform candidate, List<Transform> parents)
        {
            foreach (Transform parent in parents)
                if (candidate == parent || candidate.IsChildOf(parent))
                    return true;
            return false;
        }

        private static bool TryMeasure(Transform root, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>())
                Encapsulate(root, filter.transform, filter.sharedMesh, ref bounds, ref hasBounds);
            foreach (SkinnedMeshRenderer skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>())
                Encapsulate(root, skinned.transform, skinned.sharedMesh, ref bounds, ref hasBounds);
            return hasBounds;
        }

        private static void Encapsulate(Transform root, Transform source, Mesh mesh, ref Bounds bounds,
            ref bool hasBounds)
        {
            if (mesh == null)
                return;
            foreach (Vector3 corner in Corners(mesh.bounds))
            {
                Vector3 point = root.InverseTransformPoint(source.TransformPoint(corner));
                if (!hasBounds)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(point);
                }
            }
        }

        private static IEnumerable<Vector3> Corners(Bounds bounds)
        {
            Vector3 c = bounds.center;
            Vector3 e = bounds.extents;
            for (int i = 0; i < 8; i++)
                yield return c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y,
                    (i & 4) == 0 ? -e.z : e.z);
        }

        private static int ThinnestAxis(Vector3 size)
        {
            int thin = 0;
            for (int i = 1; i < 3; i++)
                if (size[i] < size[thin])
                    thin = i;
            return thin;
        }

        private static void SetWorldScale(Transform t, Vector3 world)
        {
            Vector3 parent = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(Divide(world.x, parent.x), Divide(world.y, parent.y), Divide(world.z, parent.z));
        }

        private static float Divide(float value, float divisor)
        {
            return Mathf.Abs(divisor) > 1e-6f ? value / divisor : value;
        }
    }
}
