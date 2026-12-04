using UnityEngine;

namespace DwarfSimulator.Lobby
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    internal sealed class JourneyBirdFlock : MonoBehaviour
    {
        private Mesh _mesh;
        private Vector3[] _vertices;
        private MeshRenderer _renderer;
        private int _count;
        private float _phase;

        internal void Configure(int count, float phase, Material material)
        {
            _count = count;
            _phase = phase;
            _vertices = new Vector3[count * 6];
            var triangles = new int[_vertices.Length * 2];
            for (int i = 0; i < _vertices.Length; i += 3)
            {
                triangles[i * 2] = i;
                triangles[i * 2 + 1] = i + 1;
                triangles[i * 2 + 2] = i + 2;
                triangles[i * 2 + 3] = i + 2;
                triangles[i * 2 + 4] = i + 1;
                triangles[i * 2 + 5] = i;
            }
            _mesh = new Mesh { name = "Animated bird flock", vertices = _vertices, triangles = triangles };
            _mesh.MarkDynamic();
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(150, 40, 125));
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = GetComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void Update()
        {
            if (!_mesh) return;
            // Far swarms are a few pixels wide: hide them instead of rebuilding their mesh every frame.
            bool near = (transform.position - JourneyCulling.Eye).sqrMagnitude < JourneyCulling.AmbienceRange * JourneyCulling.AmbienceRange;
            if (_renderer.forceRenderingOff == near) _renderer.forceRenderingOff = !near;
            if (!near || !_renderer.isVisible) return;
            float time = Time.time;
            for (int bird = 0; bird < _count; bird++)
            {
                float angle = time * .24f + _phase - bird * .16f;
                float radius = 31f + bird * 2.45f;
                float sin = Mathf.Sin(angle);
                float cos = Mathf.Cos(angle);
                var center = new Vector3(cos * radius, Mathf.Sin(angle * 2.0f + bird) * 2.6f, sin * radius * .7f);
                var direction = new Vector3(-sin, 0f, cos * .7f).normalized;
                var side = Vector3.Cross(Vector3.up, direction);
                float wing = Mathf.Sin(time * 10f + bird * .83f) * .55f;
                int index = bird * 6;
                _vertices[index] = center + direction * .43f;
                _vertices[index + 1] = center - direction * .59f;
                _vertices[index + 2] = center + side * 1.24f + Vector3.up * wing;
                _vertices[index + 3] = _vertices[index + 1];
                _vertices[index + 4] = _vertices[index];
                _vertices[index + 5] = center - side * 1.24f + Vector3.up * wing;
            }
            _mesh.SetVertices(_vertices, 0, _vertices.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
            _mesh.RecalculateNormals();
        }

        private void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
        }
    }
}
