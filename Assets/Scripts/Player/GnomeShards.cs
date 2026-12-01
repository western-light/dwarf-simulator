using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.Player
{
    internal sealed class GnomeShards
    {
        private const int HipsPiece = 0;
        private const int HatPiece = 1;
        private const int PieceCount = 12;
        private const string HatPrefix = "Hat_";
        private const string CullProperty = "_Cull";
        private const float Bounciness = 0.4f;
        private const float Friction = 0.55f;
        private const float MinColliderSize = 0.06f;
        private const float ColliderShrink = 0.8f;

        private readonly Transform _owner;
        private readonly Transform _model;
        private readonly Dictionary<Transform, int> _pieceRoots = new();
        private readonly List<GameObject> _roots = new();
        private readonly List<Collider> _colliders = new();
        private readonly List<Mesh> _meshes = new();
        private readonly List<Material> _materials = new();
        private readonly List<Renderer> _hidden = new();
        private PhysicsMaterial _porcelain;

        private sealed class PieceBuilder
        {
            public readonly Dictionary<int, int> Map = new();
            public readonly List<Vector3> Vertices = new();
            public readonly List<Vector3> Normals = new();
            public readonly List<Vector2> Uvs = new();
            public readonly List<Vector4> Tangents = new();
            public readonly List<int>[] Triangles;

            public PieceBuilder(int subMeshes)
            {
                Triangles = new List<int>[subMeshes];
                for (int i = 0; i < subMeshes; i++)
                    Triangles[i] = new List<int>();
            }
        }

        public GnomeShards(Transform owner, Transform model, Transform chest, Transform head, Transform leftArm,
            Transform leftForeArm, Transform rightArm, Transform rightForeArm, Transform leftLeg,
            Transform leftLowLeg, Transform rightLeg, Transform rightLowLeg)
        {
            _owner = owner;
            _model = model;
            Register(chest, 2);
            Register(head, 3);
            Register(leftArm, 4);
            Register(leftForeArm, 5);
            Register(rightArm, 6);
            Register(rightForeArm, 7);
            Register(leftLeg, 8);
            Register(leftLowLeg, 9);
            Register(rightLeg, 10);
            Register(rightLowLeg, 11);
        }

        private void Register(Transform bone, int piece)
        {
            if (bone != null)
                _pieceRoots[bone] = piece;
        }

        private int PieceOf(Transform bone)
        {
            for (Transform t = bone; t != null && t != _model; t = t.parent)
                if (_pieceRoots.TryGetValue(t, out int piece))
                    return piece;
            return HipsPiece;
        }

        public void Break(Vector3 velocity, Vector3 origin, float burst)
        {
            _porcelain = new PhysicsMaterial("Porcelain")
            {
                bounciness = Bounciness,
                dynamicFriction = Friction,
                staticFriction = Friction,
                bounceCombine = PhysicsMaterialCombine.Maximum
            };

            var pieces = new List<GameObject>[PieceCount];
            foreach (Renderer source in _owner.GetComponentsInChildren<Renderer>(false))
            {
                if (!source.enabled || (source is MeshRenderer && !source.transform.IsChildOf(_model)))
                    continue;
                bool added = source switch
                {
                    SkinnedMeshRenderer skinned => AddSkinned(skinned, pieces),
                    MeshRenderer meshRenderer => AddStatic(meshRenderer, pieces),
                    _ => false
                };
                if (!added)
                    continue;
                source.enabled = false;
                _hidden.Add(source);
            }

            for (int piece = 0; piece < PieceCount; piece++)
                if (pieces[piece] != null)
                    Assemble(pieces[piece], velocity, origin, burst);

            for (int i = 0; i < _colliders.Count; i++)
                for (int j = i + 1; j < _colliders.Count; j++)
                    Physics.IgnoreCollision(_colliders[i], _colliders[j], true);
        }

        private bool AddStatic(MeshRenderer source, List<GameObject>[] pieces)
        {
            MeshFilter filter = source.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
                return false;
            int piece = source.name.StartsWith(HatPrefix, System.StringComparison.Ordinal)
                ? HatPiece
                : PieceOf(source.transform);
            Transform t = source.transform;
            GameObject shard = NewShard(source, filter.sharedMesh, t.position, t.rotation, t.lossyScale);
            (pieces[piece] ??= new List<GameObject>()).Add(shard);
            return true;
        }

        private bool AddSkinned(SkinnedMeshRenderer source, List<GameObject>[] pieces)
        {
            if (source.sharedMesh == null)
                return false;
            var baked = new Mesh();
            source.BakeMesh(baked, false);
            Mesh[] split = Split(source, baked);
            Object.Destroy(baked);

            Transform t = source.transform;
            for (int piece = 0; piece < PieceCount; piece++)
            {
                if (split[piece] == null)
                    continue;
                _meshes.Add(split[piece]);
                GameObject shard = NewShard(source, split[piece], t.position, t.rotation, t.lossyScale);
                (pieces[piece] ??= new List<GameObject>()).Add(shard);
            }
            return true;
        }

        private Mesh[] Split(SkinnedMeshRenderer source, Mesh baked)
        {
            Vector3[] vertices = baked.vertices;
            Vector3[] normals = baked.normals;
            Vector2[] uvs = baked.uv;
            Vector4[] tangents = baked.tangents;
            int count = vertices.Length;
            bool hasNormals = normals.Length == count;
            bool hasUvs = uvs.Length == count;
            bool hasTangents = tangents.Length == count;

            bool hat = source.name.StartsWith(HatPrefix, System.StringComparison.Ordinal);
            BoneWeight[] weights = source.sharedMesh.boneWeights;
            Transform[] bones = source.bones;
            var bonePiece = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                bonePiece[i] = bones[i] != null ? PieceOf(bones[i]) : HipsPiece;

            var vertexPiece = new int[count];
            for (int v = 0; v < count; v++)
            {
                if (hat)
                    vertexPiece[v] = HatPiece;
                else if (weights.Length == count && weights[v].boneIndex0 < bonePiece.Length)
                    vertexPiece[v] = bonePiece[weights[v].boneIndex0];
                else
                    vertexPiece[v] = HipsPiece;
            }

            int subMeshes = baked.subMeshCount;
            var builders = new PieceBuilder[PieceCount];
            var corners = new int[3];
            for (int s = 0; s < subMeshes; s++)
            {
                int[] triangles = baked.GetTriangles(s);
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    corners[0] = triangles[i];
                    corners[1] = triangles[i + 1];
                    corners[2] = triangles[i + 2];
                    int piece = vertexPiece[corners[1]] == vertexPiece[corners[2]]
                        ? vertexPiece[corners[1]]
                        : vertexPiece[corners[0]];
                    PieceBuilder builder = builders[piece] ??= new PieceBuilder(subMeshes);
                    List<int> target = builder.Triangles[s];
                    foreach (int vertex in corners)
                    {
                        if (!builder.Map.TryGetValue(vertex, out int index))
                        {
                            index = builder.Vertices.Count;
                            builder.Map[vertex] = index;
                            builder.Vertices.Add(vertices[vertex]);
                            if (hasNormals) builder.Normals.Add(normals[vertex]);
                            if (hasUvs) builder.Uvs.Add(uvs[vertex]);
                            if (hasTangents) builder.Tangents.Add(tangents[vertex]);
                        }
                        target.Add(index);
                    }
                }
            }

            var result = new Mesh[PieceCount];
            for (int piece = 0; piece < PieceCount; piece++)
            {
                PieceBuilder builder = builders[piece];
                if (builder == null)
                    continue;
                var mesh = new Mesh { name = "GnomeShard" };
                if (builder.Vertices.Count > 65535)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(builder.Vertices);
                if (hasNormals) mesh.SetNormals(builder.Normals);
                if (hasUvs) mesh.SetUVs(0, builder.Uvs);
                if (hasTangents) mesh.SetTangents(builder.Tangents);
                mesh.subMeshCount = subMeshes;
                for (int s = 0; s < subMeshes; s++)
                    mesh.SetTriangles(builder.Triangles[s], s);
                if (!hasNormals)
                    mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                result[piece] = mesh;
            }
            return result;
        }

        private GameObject NewShard(Renderer source, Mesh mesh, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var shard = new GameObject("GnomeShard") { layer = source.gameObject.layer };
            shard.transform.SetPositionAndRotation(position, rotation);
            shard.transform.localScale = scale;
            shard.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = shard.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = DoubleSided(source.sharedMaterials);
            renderer.shadowCastingMode = source.shadowCastingMode;
            renderer.receiveShadows = source.receiveShadows;
            if (source.HasPropertyBlock())
            {
                var block = new MaterialPropertyBlock();
                source.GetPropertyBlock(block);
                renderer.SetPropertyBlock(block);
            }
            return shard;
        }

        private Material[] DoubleSided(Material[] shared)
        {
            var result = new Material[shared.Length];
            for (int i = 0; i < shared.Length; i++)
            {
                Material material = shared[i];
                if (material != null && material.HasProperty(CullProperty))
                {
                    material = new Material(material);
                    material.SetFloat(CullProperty, (float)UnityEngine.Rendering.CullMode.Off);
                    _materials.Add(material);
                }
                result[i] = material;
            }
            return result;
        }

        private void Assemble(List<GameObject> parts, Vector3 velocity, Vector3 origin, float burst)
        {
            Bounds bounds = parts[0].GetComponent<MeshRenderer>().bounds;
            for (int i = 1; i < parts.Count; i++)
                bounds.Encapsulate(parts[i].GetComponent<MeshRenderer>().bounds);

            var root = new GameObject("GnomePiece") { layer = parts[0].layer };
            root.transform.SetPositionAndRotation(bounds.center, Quaternion.identity);
            foreach (GameObject part in parts)
                part.transform.SetParent(root.transform, true);

            Vector3 size = Vector3.Max(bounds.size * ColliderShrink, Vector3.one * MinColliderSize);
            var box = root.AddComponent<BoxCollider>();
            box.size = size;
            box.sharedMaterial = _porcelain;
            _colliders.Add(box);

            var body = root.AddComponent<Rigidbody>();
            body.mass = Mathf.Clamp(size.x * size.y * size.z * 250f, 0.3f, 6f);
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            Vector3 outward = bounds.center - origin;
            outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : Random.onUnitSphere;
            body.linearVelocity = velocity + outward * (burst * Random.Range(0.6f, 1.4f))
                                           + Vector3.up * Random.Range(1.5f, 4f);
            body.angularVelocity = Random.onUnitSphere * Random.Range(3f, 9f);
            _roots.Add(root);
        }

        public void Dispose()
        {
            foreach (GameObject root in _roots)
                if (root != null)
                    Object.Destroy(root);
            foreach (Mesh mesh in _meshes)
                if (mesh != null)
                    Object.Destroy(mesh);
            foreach (Material material in _materials)
                if (material != null)
                    Object.Destroy(material);
            if (_porcelain != null)
                Object.Destroy(_porcelain);
            foreach (Renderer renderer in _hidden)
                if (renderer != null)
                    renderer.enabled = true;
            _roots.Clear();
            _colliders.Clear();
            _meshes.Clear();
            _materials.Clear();
            _hidden.Clear();
        }
    }
}
