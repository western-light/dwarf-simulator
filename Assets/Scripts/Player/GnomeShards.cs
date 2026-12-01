using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.Player
{
    internal sealed class GnomeShards
    {
        private const int TorsoPiece = 0;
        private const int HeadPiece = 1;
        private const int HatPiece = 2;
        private const int LeftArmPiece = 3;
        private const int RightArmPiece = 4;
        private const int LeftLegPiece = 5;
        private const int RightLegPiece = 6;
        private const int PieceCount = 7;
        private const string HatPrefix = "Hat_";

        private readonly Transform _model;
        private readonly Dictionary<Transform, int> _pieceRoots = new();
        private readonly List<GameObject> _roots = new();
        private readonly List<Mesh> _meshes = new();
        private readonly List<Renderer> _hidden = new();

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

        public GnomeShards(Transform model, Transform head, Transform leftArm, Transform rightArm,
            Transform leftLeg, Transform rightLeg)
        {
            _model = model;
            Register(head, HeadPiece);
            Register(leftArm, LeftArmPiece);
            Register(rightArm, RightArmPiece);
            Register(leftLeg, LeftLegPiece);
            Register(rightLeg, RightLegPiece);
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
            return TorsoPiece;
        }

        public void Break(Vector3 velocity, Vector3 origin, float burst)
        {
            var pieces = new List<GameObject>[PieceCount];
            foreach (Renderer source in _model.GetComponentsInChildren<Renderer>(false))
            {
                if (!source.enabled)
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
                bonePiece[i] = bones[i] != null ? PieceOf(bones[i]) : TorsoPiece;

            var vertexPiece = new int[count];
            for (int v = 0; v < count; v++)
            {
                if (hat)
                    vertexPiece[v] = HatPiece;
                else if (weights.Length == count && weights[v].boneIndex0 < bonePiece.Length)
                    vertexPiece[v] = bonePiece[weights[v].boneIndex0];
                else
                    vertexPiece[v] = TorsoPiece;
            }

            int subMeshes = baked.subMeshCount;
            var builders = new PieceBuilder[PieceCount];
            for (int s = 0; s < subMeshes; s++)
            {
                int[] triangles = baked.GetTriangles(s);
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    int piece = vertexPiece[b] == vertexPiece[c] ? vertexPiece[b] : vertexPiece[a];
                    PieceBuilder builder = builders[piece] ??= new PieceBuilder(subMeshes);
                    List<int> target = builder.Triangles[s];
                    foreach (int vertex in new[] { a, b, c })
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

        private static GameObject NewShard(Renderer source, Mesh mesh, Vector3 position, Quaternion rotation,
            Vector3 scale)
        {
            var shard = new GameObject("GnomeShard") { layer = source.gameObject.layer };
            shard.transform.SetPositionAndRotation(position, rotation);
            shard.transform.localScale = scale;
            shard.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = shard.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.sharedMaterials;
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

        private void Assemble(List<GameObject> parts, Vector3 velocity, Vector3 origin, float burst)
        {
            Bounds bounds = parts[0].GetComponent<MeshRenderer>().bounds;
            for (int i = 1; i < parts.Count; i++)
                bounds.Encapsulate(parts[i].GetComponent<MeshRenderer>().bounds);

            var root = new GameObject("GnomePiece") { layer = parts[0].layer };
            root.transform.SetPositionAndRotation(bounds.center, Quaternion.identity);
            foreach (GameObject part in parts)
                part.transform.SetParent(root.transform, true);

            Vector3 size = Vector3.Max(bounds.size * 0.85f, Vector3.one * 0.06f);
            root.AddComponent<BoxCollider>().size = size;
            var body = root.AddComponent<Rigidbody>();
            body.mass = Mathf.Clamp(size.x * size.y * size.z * 250f, 0.3f, 6f);
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;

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
            foreach (Renderer renderer in _hidden)
                if (renderer != null)
                    renderer.enabled = true;
            _roots.Clear();
            _meshes.Clear();
            _hidden.Clear();
        }
    }
}
