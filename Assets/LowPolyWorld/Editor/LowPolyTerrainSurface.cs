using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    // Index the rendered triangles once per bake, even when the MeshCollider is disabled.
    internal sealed class LowPolyTerrainSurface
    {
        private struct Cached
        {
            internal Mesh mesh;
            internal Matrix4x4 transform;
            internal int revision;
            internal LowPolyTerrainSurface surface;
        }
        private static readonly Dictionary<MeshFilter, Cached> Cache = new Dictionary<MeshFilter, Cached>();

        internal static LowPolyTerrainSurface GetCached(MeshFilter filter)
        {
            Mesh mesh = filter.sharedMesh;
            Matrix4x4 transform = filter.transform.localToWorldMatrix;
            int revision = EditorUtility.GetDirtyCount(mesh);
            if (Cache.TryGetValue(filter, out Cached previous) && previous.mesh == mesh &&
                previous.transform == transform && previous.revision == revision) return previous.surface;
            foreach (MeshFilter old in new List<MeshFilter>(Cache.Keys)) if (old == null) Cache.Remove(old);
            var surface = new LowPolyTerrainSurface(filter);
            Cache[filter] = new Cached { mesh = mesh, transform = transform, revision = revision, surface = surface };
            return surface;
        }
        private const int GridSize = 48;
        private readonly List<int>[] cells;
        private readonly Vector3[] vertices;
        private readonly Color32[] colors;
        private readonly int[] indices;
        private readonly Bounds bounds;
        private readonly int[] visited;
        private readonly Vector3[] clipA = new Vector3[8];
        private readonly Vector3[] clipB = new Vector3[8];
        private int visit;

        internal LowPolyTerrainSurface(MeshFilter filter)
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable)
                return;

            bounds = filter.GetComponent<MeshRenderer>().bounds;
            vertices = mesh.vertices;
            colors = mesh.colors32;
            indices = mesh.triangles;
            visited = new int[indices.Length / 3];
            cells = new List<int>[GridSize * GridSize];
            Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
            Vector3 min = bounds.min;
            Vector3 size = bounds.size;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = toWorld.MultiplyPoint3x4(vertices[i]);

            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 a = vertices[indices[i]];
                Vector3 b = vertices[indices[i + 1]];
                Vector3 c = vertices[indices[i + 2]];
                int x0 = Cell(Mathf.Min(a.x, Mathf.Min(b.x, c.x)), min.x, size.x);
                int x1 = Cell(Mathf.Max(a.x, Mathf.Max(b.x, c.x)), min.x, size.x);
                int z0 = Cell(Mathf.Min(a.z, Mathf.Min(b.z, c.z)), min.z, size.z);
                int z1 = Cell(Mathf.Max(a.z, Mathf.Max(b.z, c.z)), min.z, size.z);
                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        int cell = x + z * GridSize;
                        if (cells[cell] == null)
                            cells[cell] = new List<int>();
                        cells[cell].Add(i);
                    }
                }
            }
        }

        internal Color GetSurfaceTint(Vector3 point, Color fallback)
        {
            if (colors == null || colors.Length != vertices.Length ||
                !Sample(point, out _, out int triangle, out Vector2 uv))
                return fallback;

            Color a = colors[indices[triangle]];
            Color b = colors[indices[triangle + 1]];
            Color c = colors[indices[triangle + 2]];
            return a * (1f - uv.x - uv.y) + b * uv.x + c * uv.y;
        }

        internal float RequiredLift(Vector3 a, Vector3 b, Vector3 c, float clearance)
        {
            Vector3 ab = b - a;
            Vector3 ac = c - a;
            float area = CrossXZ(ab, ac);
            if (cells == null || Mathf.Abs(area) < 0.000001f)
                return 0f;

            Vector3 min = Vector3.Min(a, Vector3.Min(b, c));
            Vector3 max = Vector3.Max(a, Vector3.Max(b, c));
            if (min.x > bounds.max.x || max.x < bounds.min.x || min.z > bounds.max.z || max.z < bounds.min.z)
                return 0f;

            int x0 = Cell(min.x, bounds.min.x, bounds.size.x);
            int x1 = Cell(max.x, bounds.min.x, bounds.size.x);
            int z0 = Cell(min.z, bounds.min.z, bounds.size.z);
            int z1 = Cell(max.z, bounds.min.z, bounds.size.z);
            int stamp = ++visit;
            float lift = 0f;
            float side = Mathf.Sign(area);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    List<int> candidates = cells[x + z * GridSize];
                    if (candidates == null)
                        continue;
                    foreach (int index in candidates)
                    {
                        int triangle = index / 3;
                        if (visited[triangle] == stamp)
                            continue;
                        visited[triangle] = stamp;
                        clipA[0] = vertices[indices[index]];
                        clipA[1] = vertices[indices[index + 1]];
                        clipA[2] = vertices[indices[index + 2]];
                        int count = ClipToEdge(clipA, 3, clipB, a, b, side);
                        count = ClipToEdge(clipB, count, clipA, b, c, side);
                        count = ClipToEdge(clipA, count, clipB, c, a, side);
                        for (int i = 0; i < count; i++)
                        {
                            Vector3 point = clipB[i];
                            Vector3 ap = point - a;
                            float roadHeight = a.y + (ab.y * CrossXZ(ap, ac) + ac.y * CrossXZ(ab, ap)) / area;
                            lift = Mathf.Max(lift, point.y + clearance - roadHeight);
                        }
                    }
                }
            }
            return lift;
        }

        private static int ClipToEdge(Vector3[] input, int count, Vector3[] output, Vector3 a, Vector3 b, float side)
        {
            if (count == 0)
                return 0;
            int written = 0;
            Vector3 previous = input[count - 1];
            float last = CrossXZ(b - a, previous - a) * side;
            for (int i = 0; i < count; i++)
            {
                Vector3 point = input[i];
                float current = CrossXZ(b - a, point - a) * side;
                if ((last < 0f && current > 0f) || (last > 0f && current < 0f))
                    output[written++] = Vector3.Lerp(previous, point, last / (last - current));
                if (current >= 0f)
                    output[written++] = point;
                previous = point;
                last = current;
            }
            return written;
        }

        private static float CrossXZ(Vector3 a, Vector3 b) => a.x * b.z - a.z * b.x;

        internal void CollectTriangles(Bounds area, List<Vector3> output)
        {
            if (cells == null || area.min.x > bounds.max.x || area.max.x < bounds.min.x ||
                area.min.z > bounds.max.z || area.max.z < bounds.min.z)
                return;
            int x0 = Cell(area.min.x, bounds.min.x, bounds.size.x);
            int x1 = Cell(area.max.x, bounds.min.x, bounds.size.x);
            int z0 = Cell(area.min.z, bounds.min.z, bounds.size.z);
            int z1 = Cell(area.max.z, bounds.min.z, bounds.size.z);
            int stamp = ++visit;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    List<int> candidates = cells[x + z * GridSize];
                    if (candidates == null)
                        continue;
                    foreach (int index in candidates)
                    {
                        int triangle = index / 3;
                        if (visited[triangle] == stamp)
                            continue;
                        visited[triangle] = stamp;
                        Vector3 a = vertices[indices[index]];
                        Vector3 b = vertices[indices[index + 1]];
                        Vector3 c = vertices[indices[index + 2]];
                        if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > area.max.x ||
                            Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < area.min.x ||
                            Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > area.max.z ||
                            Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < area.min.z)
                            continue;
                        output.Add(a);
                        output.Add(b);
                        output.Add(c);
                    }
                }
        }

        internal bool Sample(Vector3 point, out float height, out int triangle, out Vector2 uv)
        {
            height = float.NegativeInfinity;
            triangle = -1;
            uv = default;
            if (cells == null || point.x < bounds.min.x || point.x > bounds.max.x ||
                point.z < bounds.min.z || point.z > bounds.max.z)
                return false;

            int x = Cell(point.x, bounds.min.x, bounds.size.x);
            int z = Cell(point.z, bounds.min.z, bounds.size.z);
            List<int> triangles = cells[x + z * GridSize];
            if (triangles == null)
                return false;

            foreach (int index in triangles)
            {
                Vector3 a = vertices[indices[index]];
                Vector3 ab = vertices[indices[index + 1]] - a;
                Vector3 ac = vertices[indices[index + 2]] - a;
                Vector3 ap = point - a;
                float area = ab.x * ac.z - ab.z * ac.x;
                if (Mathf.Abs(area) < 0.000001f)
                    continue;
                float u = (ap.x * ac.z - ap.z * ac.x) / area;
                float v = (ab.x * ap.z - ab.z * ap.x) / area;
                float candidate = a.y + ab.y * u + ac.y * v;
                if (u >= -0.00001f && v >= -0.00001f && u + v <= 1.00001f && candidate > height)
                {
                    height = candidate;
                    triangle = index;
                    uv = new Vector2(u, v);
                }
            }
            return !float.IsNegativeInfinity(height);
        }

        private static int Cell(float value, float min, float size)
        {
            return Mathf.Clamp((int)((value - min) / Mathf.Max(size, 0.001f) * GridSize), 0, GridSize - 1);
        }
    }
}
