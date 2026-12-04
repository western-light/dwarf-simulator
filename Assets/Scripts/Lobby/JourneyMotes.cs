using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Lobby
{
    // Fireflies, butterflies and drifting spores: a handful of tiny diamonds animated in one dynamic mesh.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    internal sealed class JourneyMotes : MonoBehaviour
    {
        private Mesh _mesh;
        private Vector3[] _vertices;
        private Vector4[] _paths;
        private MeshRenderer _renderer;
        private Vector3 _extent;
        private float _size, _speed;
        private bool _flutter;

        internal void Configure(int count, Vector3 extent, float size, float speed, bool flutter, Material material, uint seed)
        {
            _extent = extent;
            _size = size;
            _speed = speed;
            _flutter = flutter;
            var random = new JourneyRandom(seed);
            _paths = new Vector4[count * 2];
            for (int i = 0; i < _paths.Length; i++)
                _paths[i] = new Vector4(random.Range(.3f, 1f), random.Range(.3f, 1f), random.Range(.3f, 1f),
                    random.Range(0f, 6.283f));

            _vertices = new Vector3[count * 8];
            var triangles = new int[count * 12];
            var normals = new Vector3[_vertices.Length];
            for (int i = 0; i < count * 2; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;

            _mesh = new Mesh { name = "Ambient motes", vertices = _vertices, normals = normals, triangles = triangles };
            _mesh.MarkDynamic();
            _mesh.bounds = new Bounds(Vector3.zero, extent * 2.4f + Vector3.one * 2f);
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = GetComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
        }

        private void Update()
        {
            if (!_mesh) return;
            // Far swarms are a few pixels wide: hide them instead of rebuilding their mesh every frame.
            bool near = (transform.position - JourneyCulling.Eye).sqrMagnitude < JourneyCulling.AmbienceRange * JourneyCulling.AmbienceRange;
            if (_renderer.forceRenderingOff == near) _renderer.forceRenderingOff = !near;
            if (!near || !_renderer.isVisible) return;
            float time = Time.time * _speed;
            int count = _vertices.Length / 8;
            for (int i = 0; i < count; i++)
            {
                Vector4 a = _paths[i * 2], b = _paths[i * 2 + 1];
                var center = new Vector3(
                    Mathf.Sin(time * a.x + a.w) * _extent.x * b.x,
                    Mathf.Sin(time * a.y * 1.3f + b.w) * _extent.y * b.y,
                    Mathf.Cos(time * a.z + a.w * 1.7f) * _extent.z * b.z);
                float pulse = _flutter ? 1f : .55f + .45f * Mathf.Sin(Time.time * (2f + a.x * 3f) + b.w);
                float size = _size * Mathf.Max(.05f, pulse);
                float wing = _flutter ? Mathf.Sin(Time.time * 14f + a.w) : 1f;
                int v = i * 8;
                // Two crossed diamonds read from every angle; butterflies fold them as wings.
                _vertices[v] = center + new Vector3(-size, size * .4f * wing, 0f);
                _vertices[v + 1] = center + new Vector3(0f, size, 0f);
                _vertices[v + 2] = center + new Vector3(size, size * .4f * wing, 0f);
                _vertices[v + 3] = center + new Vector3(0f, -size, 0f);
                _vertices[v + 4] = center + new Vector3(0f, size * .4f * wing, -size);
                _vertices[v + 5] = center + new Vector3(0f, size, 0f);
                _vertices[v + 6] = center + new Vector3(0f, size * .4f * wing, size);
                _vertices[v + 7] = center + new Vector3(0f, -size, 0f);
            }
            _mesh.SetVertices(_vertices, 0, _vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
        }

        private void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
        }
    }
}
