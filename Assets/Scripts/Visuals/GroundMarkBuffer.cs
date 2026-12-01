using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Visuals
{
    public sealed class GroundMarkBuffer : MonoBehaviour
    {
        private const float FadeInterval = 0.5f;
        private const float FadeStart = 0.65f;

        private Mesh _mesh;
        private Vector3[] _vertices;
        private Vector2[] _uvs;
        private Color32[] _colors;
        private float[] _born;
        private byte[] _alpha;
        private Color32 _tint;
        private int _capacity;
        private int _head;
        private float _lifetime;
        private float _nextFade;
        private bool _dirty;

        public static GroundMarkBuffer Create(string name, Texture2D texture, Color32 tint, int capacity, float lifetime)
        {
            var root = new GameObject(name);
            var buffer = root.AddComponent<GroundMarkBuffer>();
            buffer.Build(texture, tint, capacity, lifetime);
            return buffer;
        }

        private void Build(Texture2D texture, Color32 tint, int capacity, float lifetime)
        {
            _tint = tint;
            _capacity = capacity;
            _lifetime = lifetime;
            _vertices = new Vector3[capacity * 4];
            _uvs = new Vector2[capacity * 4];
            _colors = new Color32[capacity * 4];
            _born = new float[capacity];
            _alpha = new byte[capacity];
            var triangles = new int[capacity * 6];
            for (int i = 0; i < capacity; i++)
            {
                int vertex = i * 4;
                int index = i * 6;
                triangles[index] = vertex;
                triangles[index + 1] = vertex + 1;
                triangles[index + 2] = vertex + 2;
                triangles[index + 3] = vertex + 2;
                triangles[index + 4] = vertex + 1;
                triangles[index + 5] = vertex + 3;
            }
            for (int i = 0; i < _colors.Length; i++)
                _colors[i] = new Color32(tint.r, tint.g, tint.b, 0);

            _mesh = new Mesh { name = gameObject.name };
            _mesh.MarkDynamic();
            _mesh.indexFormat = IndexFormat.UInt32;
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_colors);
            _mesh.SetIndices(triangles, MeshTopology.Triangles, 0, false);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 20000f);

            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var meshRenderer = gameObject.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            meshRenderer.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = gameObject.name, mainTexture = texture };
        }

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float v0, float v1, byte alpha)
        {
            int vertex = _head * 4;
            _vertices[vertex] = a;
            _vertices[vertex + 1] = b;
            _vertices[vertex + 2] = c;
            _vertices[vertex + 3] = d;
            _uvs[vertex] = new Vector2(0f, v0);
            _uvs[vertex + 1] = new Vector2(1f, v0);
            _uvs[vertex + 2] = new Vector2(0f, v1);
            _uvs[vertex + 3] = new Vector2(1f, v1);
            _born[_head] = Time.time;
            _alpha[_head] = alpha;
            SetSlotAlpha(_head, alpha);
            _head = (_head + 1) % _capacity;
            _dirty = true;
        }

        private void SetSlotAlpha(int slot, byte alpha)
        {
            var color = new Color32(_tint.r, _tint.g, _tint.b, alpha);
            int vertex = slot * 4;
            _colors[vertex] = color;
            _colors[vertex + 1] = color;
            _colors[vertex + 2] = color;
            _colors[vertex + 3] = color;
        }

        private void LateUpdate()
        {
            if (Time.time >= _nextFade)
            {
                _nextFade = Time.time + FadeInterval;
                Fade();
            }
            if (!_dirty)
                return;
            _dirty = false;
            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            _mesh.SetVertices(_vertices, 0, _vertices.Length, flags);
            _mesh.SetUVs(0, _uvs, 0, _uvs.Length, flags);
            _mesh.SetColors(_colors, 0, _colors.Length, flags);
        }

        private void Fade()
        {
            float now = Time.time;
            for (int i = 0; i < _capacity; i++)
            {
                if (_alpha[i] == 0)
                    continue;
                float age = (now - _born[i]) / _lifetime;
                if (age < FadeStart)
                    continue;
                float remaining = 1f - Mathf.InverseLerp(FadeStart, 1f, age);
                byte alpha = (byte)Mathf.RoundToInt(_alpha[i] * Mathf.Clamp01(remaining));
                SetSlotAlpha(i, alpha);
                if (age >= 1f)
                    _alpha[i] = 0;
                _dirty = true;
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null)
                Destroy(_mesh);
            var meshRenderer = GetComponent<MeshRenderer>();
            if (meshRenderer != null && meshRenderer.sharedMaterial != null)
                Destroy(meshRenderer.sharedMaterial);
        }
    }
}
