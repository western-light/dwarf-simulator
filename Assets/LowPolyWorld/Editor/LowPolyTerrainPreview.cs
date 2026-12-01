using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    // Editor-only chunks are prepared while idle. A brush only rebuilds touched chunks;
    // the persistent mesh, colliders and dependent objects are updated after the gesture.
    [InitializeOnLoad]
    internal static class LowPolyTerrainPreview
    {
        private sealed class Cache
        {
            internal GameObject root;
            internal MeshFilter[] chunks;
            internal Mesh[] meshes;
            internal int baseCells, side;
            internal LowPolyTerrainPaint paint;
            internal bool dirty, rendererEnabled;
            internal Bounds area;
            internal TerrainData data;
            internal Vector3 size;
            internal Matrix4x4 transform;
        }

        private sealed class Buffer
        {
            internal readonly List<Vector3> vertices = new List<Vector3>();
            internal readonly List<Vector3> normals = new List<Vector3>();
            internal readonly List<Color> colors = new List<Color>();
            internal readonly List<Vector2> uv = new List<Vector2>();
            internal readonly List<int> indices = new List<int>();
            internal Mesh Create()
            {
                var mesh = new Mesh { name = "LP cached preview", hideFlags = HideFlags.HideAndDontSave,
                    indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetColors(colors);
                mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0); mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static readonly Dictionary<LowPolyTerrainMesh, Cache> Caches = new Dictionary<LowPolyTerrainMesh, Cache>();
        internal static RectInt SampleRect(int x0, int z0, int x1, int z1) => new RectInt(x0, z0, x1 - x0, z1 - z0);
        internal static int LastRebuiltChunks { get; private set; }
        internal static int FullChunkCount(LowPolyTerrainMesh target) => Caches.TryGetValue(target, out Cache c) ? c.chunks.Length : 0;

        static LowPolyTerrainPreview()
        {
            EditorApplication.hierarchyChanged += () =>
            {
                foreach (LowPolyTerrainMesh old in new List<LowPolyTerrainMesh>(Caches.Keys))
                    if (old == null) Release(old);
            };
            AssemblyReloadEvents.beforeAssemblyReload += FlushAndRelease;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) FlushAndRelease();
            };
            EditorSceneManager.sceneSaving += (scene, path) =>
            {
                FlushDependents();
                foreach (LowPolyTerrainMesh target in new List<LowPolyTerrainMesh>(Caches.Keys))
                    if (target != null && target.gameObject.scene == scene && Commit(target))
                        AssetDatabase.SaveAssetIfDirty(target.meshFilter.sharedMesh);
            };
        }

        internal static void Prime(LowPolyTerrainMesh target, LowPolyTerrainPaint paint)
        {
            Release(target);
            if (!target.adaptiveDetail || EditorUtility.IsPersistent(target) || target.meshFilter.sharedMesh == null)
                return;
            TerrainData data = target.sourceTerrain.terrainData;
            int baseCells = LowPolyTerrainMesher.BaseCells(data, target);
            int side = Mathf.CeilToInt(baseCells / (float)LowPolyTerrainMesher.ChunkSpan);
            var cache = new Cache { baseCells = baseCells, side = side, paint = paint,
                chunks = new MeshFilter[side * side], meshes = new Mesh[side * side], rendererEnabled = target.meshRenderer.enabled,
                data = data, size = data.size, transform = target.transform.localToWorldMatrix };
            var buffers = new Buffer[side * side];
            for (int i = 0; i < buffers.Length; i++) buffers[i] = new Buffer();
            Mesh mesh = target.meshFilter.sharedMesh;
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Color[] colors = mesh.colors;
            Vector2[] uv = mesh.uv;
            int[] indices = mesh.triangles;
            Matrix4x4 toSource = Matrix4x4.Translate(-target.sourceTerrain.transform.position) * target.transform.localToWorldMatrix;
            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 center = toSource.MultiplyPoint3x4((vertices[indices[i]] + vertices[indices[i + 1]] + vertices[indices[i + 2]]) / 3f);
                int detailCells = Mathf.Min(data.heightmapResolution - 1,
                    Mathf.ClosestPowerOfTwo(Mathf.Clamp(target.detailResolution - 1, 32, 1024)));
                int x = ChunkIndex(center.x / data.size.x, baseCells, detailCells, side);
                int z = ChunkIndex(center.z / data.size.z, baseCells, detailCells, side);
                Buffer buffer = buffers[x + z * side];
                for (int corner = 0; corner < 3; corner++)
                {
                    int index = indices[i + corner];
                    buffer.indices.Add(buffer.vertices.Count);
                    buffer.vertices.Add(vertices[index]); buffer.normals.Add(normals[index]);
                    buffer.colors.Add(colors[index]); buffer.uv.Add(uv.Length == vertices.Length ? uv[index] : Vector2.zero);
                }
            }
            cache.root = new GameObject("LP brush preview") { hideFlags = HideFlags.HideAndDontSave };
            cache.root.transform.SetParent(target.transform, false);
            cache.root.SetActive(false);
            for (int i = 0; i < buffers.Length; i++)
            {
                var chunk = new GameObject("Chunk " + i, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.HideAndDontSave };
                chunk.transform.SetParent(cache.root.transform, false);
                chunk.layer = target.gameObject.layer;
                cache.chunks[i] = chunk.GetComponent<MeshFilter>();
                cache.meshes[i] = buffers[i].Create();
                cache.chunks[i].sharedMesh = cache.meshes[i];
                MeshRenderer renderer = chunk.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = target.meshRenderer.sharedMaterial;
                renderer.receiveShadows = false;
                renderer.shadowCastingMode = target.meshRenderer.shadowCastingMode;
            }
            Caches[target] = cache;
        }

        internal static bool UpdateRegion(LowPolyTerrainMesh target, RectInt region, bool paintChanged)
        {
            if (!Caches.TryGetValue(target, out Cache cache) || cache.root == null || !target.adaptiveDetail)
                return false;
            TerrainData data = target.sourceTerrain.terrainData;
            if (cache.data != data || cache.size != data.size || cache.transform != target.transform.localToWorldMatrix ||
                cache.baseCells != LowPolyTerrainMesher.BaseCells(data, target)) return false;
            if (paintChanged)
                cache.paint = target.useSourcePainting ? new LowPolyTerrainPaint(data) : null;
            int samples = data.heightmapResolution - 1;
            // Include the neighbouring sample for vertices on a chunk border.
            int detailCells = Mathf.Min(samples, Mathf.ClosestPowerOfTwo(Mathf.Clamp(target.detailResolution - 1, 32, 1024)));
            int x0 = ChunkIndex((region.xMin - 1) / (float)samples, cache.baseCells, detailCells, cache.side);
            int z0 = ChunkIndex((region.yMin - 1) / (float)samples, cache.baseCells, detailCells, cache.side);
            int x1 = ChunkIndex(region.xMax / (float)samples, cache.baseCells, detailCells, cache.side);
            int z1 = ChunkIndex(region.yMax / (float)samples, cache.baseCells, detailCells, cache.side);
            if (!cache.dirty) cache.rendererEnabled = target.meshRenderer.enabled;
            LastRebuiltChunks = 0;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var roots = LowPolyTerrainPreview.SampleRect(x * LowPolyTerrainMesher.ChunkSpan, z * LowPolyTerrainMesher.ChunkSpan,
                        Mathf.Min((x + 1) * LowPolyTerrainMesher.ChunkSpan, cache.baseCells),
                        Mathf.Min((z + 1) * LowPolyTerrainMesher.ChunkSpan, cache.baseCells));
                    MeshFilter filter = cache.chunks[x + z * cache.side];
                    Mesh updated = LowPolyWorldMeshBuilder.CreateTerrainRegion(target, cache.paint, roots);
                    updated.hideFlags = HideFlags.HideAndDontSave;
                    Object.DestroyImmediate(filter.sharedMesh);
                    filter.sharedMesh = updated;
                    cache.meshes[x + z * cache.side] = updated;
                    LastRebuiltChunks++;
                }
            Bounds area = ChangedBounds(target.sourceTerrain, region, data.size.x / cache.baseCells);
            if (cache.dirty) { cache.area.Encapsulate(area.min); cache.area.Encapsulate(area.max); }
            else cache.area = area;
            cache.dirty = true;
            cache.root.SetActive(cache.rendererEnabled);
            target.meshRenderer.enabled = false;
            return true;
        }

        internal static bool Commit(LowPolyTerrainMesh target)
        {
            if (target == null || !Caches.TryGetValue(target, out Cache cache) || !cache.dirty)
                return false;
            var combine = new CombineInstance[cache.chunks.Length];
            int count = 0;
            for (int i = 0; i < combine.Length; i++)
            {
                combine[i] = new CombineInstance { mesh = cache.chunks[i].sharedMesh, transform = Matrix4x4.identity };
                count += cache.chunks[i].sharedMesh.vertexCount;
            }
            var mesh = new Mesh { name = "LP_Terrain_" + target.sourceTerrain.name,
                indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.CombineMeshes(combine, true, false);
            cache.dirty = false;
            cache.root.SetActive(false);
            target.meshRenderer.enabled = cache.rendererEnabled;
            LowPolyWorldMeshBuilder.CommitTerrainPreview(target, mesh, cache.area);
            return true;
        }

        internal static bool HasPending(Terrain source)
        {
            foreach (var item in Caches)
                if (item.Key != null && item.Value.dirty && item.Key.sourceTerrain != null &&
                    item.Key.sourceTerrain.terrainData == source.terrainData) return true;
            return false;
        }

        internal static Bounds ChangedBounds(Terrain source, RectInt region, float margin = 0)
        {
            Vector3 size = source.terrainData.size;
            float cells = source.terrainData.heightmapResolution - 1;
            Vector3 min = source.transform.position + new Vector3(region.xMin / cells * size.x - margin, 0, region.yMin / cells * size.z - margin);
            Vector3 max = source.transform.position + new Vector3(region.xMax / cells * size.x + margin, size.y, region.yMax / cells * size.z + margin);
            return new Bounds((min + max) * 0.5f, max - min);
        }

        internal static bool Overlaps(Bounds a, Bounds b) => a.min.x <= b.max.x && a.max.x >= b.min.x && a.min.z <= b.max.z && a.max.z >= b.min.z;

        internal static void Release(LowPolyTerrainMesh target)
        {
            if (!Caches.TryGetValue(target, out Cache cache)) return;
            Caches.Remove(target);
            if (target != null && cache.dirty) target.meshRenderer.enabled = cache.rendererEnabled;
            foreach (Mesh mesh in cache.meshes)
                if (mesh != null) Object.DestroyImmediate(mesh);
            if (cache.root != null) Object.DestroyImmediate(cache.root);
        }

        private static int ChunkIndex(float normalized, int baseCells, int samples, int side)
        {
            float point = normalized * samples;
            int index = Mathf.Clamp(Mathf.FloorToInt(normalized * baseCells / LowPolyTerrainMesher.ChunkSpan), 0, side - 1);
            while (index > 0 && point < index * LowPolyTerrainMesher.ChunkSpan * samples / baseCells) index--;
            while (index < side - 1 && point >= Mathf.Min((index + 1) * LowPolyTerrainMesher.ChunkSpan, baseCells) * samples / baseCells) index++;
            return index;
        }

        private static void FlushAndRelease()
        {
            FlushDependents();
            foreach (LowPolyTerrainMesh target in new List<LowPolyTerrainMesh>(Caches.Keys))
            {
                if (target != null) Commit(target);
                Release(target);
            }
        }

        private static void FlushDependents()
        {
            HashSet<TerrainData> changed = LowPolyTerrainLiveSync.FlushPending();
            if (changed.Count == 0) return;
            foreach (LowPolyField field in Resources.FindObjectsOfTypeAll<LowPolyField>())
                if (!EditorUtility.IsPersistent(field) && field.liveSync && field.isActiveAndEnabled &&
                    field.terrainSource != null && changed.Contains(field.terrainSource.terrainData))
                    LowPolyFieldBuilder.TryBuild(field, out _, true);
            foreach (LowPolyRoad road in Resources.FindObjectsOfTypeAll<LowPolyRoad>())
                if (!EditorUtility.IsPersistent(road) && road.liveSync && road.followTerrain && road.isActiveAndEnabled &&
                    road.terrainSource != null && changed.Contains(road.terrainSource.terrainData))
                    LowPolyWorldMeshBuilder.TryBuildRoad(road, out _, true);
        }
    }
}
