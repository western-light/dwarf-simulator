using System.Collections.Generic;
using DwarfSimulator.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Lobby
{
    // Water is drawn only where it belongs: a sea ribbon beyond the shoreline of every section, lakes, and rivers at
    // the bottom of the gorges. A single trigger under the world recovers anything that falls below the ground,
    // so chasms and ravines no longer show a sheet of sea water at their bottom.
    public sealed partial class ProceduralJourney
    {
        private const float SeaInner = 230f;
        private static readonly float[] FarSea = { 620f, 720f, 860f, 1050f, 1300f, 1700f, 2200f };

        private Material WaterMaterial => waterMaterial ? waterMaterial : Paint(new Color32(57, 138, 158, 255));

        private void BuildSeaChunk(JourneyRoute.Section section, Transform parent)
        {
            float start = GroundStart(section);
            const float step = 9f;
            int rows = Mathf.CeilToInt((section.End - start) / step);
            var offsets = new List<float>();
            bool open = section.Biome == JourneyBiome.Beach;
            for (int side = -1; side <= 1; side += 2)
            {
                var half = new List<float>();
                for (float o = open ? 0f : SeaInner; o < 560f; o += step) half.Add(o);
                half.AddRange(FarSea);
                if (side < 0) half.Reverse();
                foreach (float o in half)
                {
                    if (open && side > 0 && o == 0f) continue;
                    offsets.Add(side * o);
                }
            }

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            int columns = offsets.Count;
            var random = new JourneyRandom(section.DecorationSeed ^ 0x5EA5EA5Eu);
            for (int row = 0; row <= rows; row++)
            {
                float z = RowZ(start, section.End, row, rows);
                for (int column = 0; column < columns; column++)
                {
                    float offset = offsets[column];
                    float ground = Mathf.Abs(offset) < 600f ? Elevation(section, offset, z, out _, false) : -14f;
                    vertices.Add(_route.WorldPosition(section.Center(z) + offset, SeaLevel, z));
                    uvs.Add(new Vector2(Mathf.Max(0f, SeaLevel - ground), random.Range(0f, 1f)));
                    // The ribbon is split between the two sides of the road unless the beach opens it up.
                    if (row == rows || column == columns - 1) continue;
                    if (!open && offsets[column] < 0f && offsets[column + 1] > 0f) continue;
                    int index = row * columns + column;
                    AddCell(triangles, index, columns, (row + column) % 2 == 0);
                }
            }

            var mesh = new Mesh { name = "Sea", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _generatedAssets.Add(mesh);
            WaterRenderer("Sea", parent, mesh);
        }

        private GameObject WaterRenderer(string name, Transform parent, Mesh mesh)
        {
            var water = NewObject(name, parent).gameObject;
            water.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = water.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = WaterMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return water;
        }

        private void BuildFallCatcher()
        {
            float end = _route.Sections[^1].End;
            Vector3 center = _route.WorldPosition(0f, 0f, end * .5f);
            var catcher = NewObject("Fall catcher", _world);
            const float top = -1.6f, depth = 80f;
            catcher.position = new Vector3(center.x, top - depth * .5f, center.z);
            var box = catcher.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(end * 2.6f, depth, end * 2.6f);
            catcher.gameObject.AddComponent<JourneyHazard>();
        }

        // A thin lethal layer at the bottom of a gorge: anyone who falls in is recovered before the impact feels unfair.
        private void ChasmHazard(Transform parent, Vector3 center, Quaternion heading, float width, float length, float top)
        {
            const float height = 4f;
            var volume = NewObject("Gorge recovery", parent);
            volume.SetPositionAndRotation(new Vector3(center.x, top - height * .5f, center.z), heading);
            var box = volume.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(width, height, length);
            volume.gameObject.AddComponent<JourneyHazard>();
        }

        // A round pool (bottom of a pit): shallow foamy edge, deeper middle.
        private void Pond(Transform parent, Vector3 center, float radius, float depth, ref JourneyRandom random)
        {
            const int segments = 24;
            var vertices = new List<Vector3> { center };
            var uvs = new List<Vector2> { new(depth, .5f) };
            var triangles = new List<int>();
            for (int ring = 1; ring <= 2; ring++)
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    float r = radius * (ring == 1 ? .55f : 1f) * (1f + .12f * Mathf.Sin(angle * 3f + radius));
                    vertices.Add(center + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r));
                    uvs.Add(new Vector2(ring == 1 ? depth * .6f : .1f, random.Range(0f, 1f)));
                }
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                triangles.Add(0); triangles.Add(1 + next); triangles.Add(1 + i);
                int inner = 1, outer = 1 + segments;
                triangles.Add(inner + i); triangles.Add(inner + next); triangles.Add(outer + i);
                triangles.Add(outer + i); triangles.Add(inner + next); triangles.Add(outer + next);
            }
            FinishWater("Pond", parent, vertices, uvs, triangles);
        }

        // A rectangular basin (canal, sluice) whose edges foam against the walls.
        private GameObject WaterPatch(string name, Transform parent, Vector3 center, Quaternion heading, float halfX, float halfZ,
            float depth)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float inset = Mathf.Min(2.4f, Mathf.Min(halfX, halfZ) * .5f);
            foreach (float shrink in new[] { 0f, inset })
            {
                foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) })
                {
                    vertices.Add(center + heading * new Vector3(corner.x * (halfX - shrink), 0f, corner.y * (halfZ - shrink)));
                    uvs.Add(new Vector2(shrink > 0f ? depth : .1f, (vertices.Count * .37f) % 1f));
                }
            }
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) % 4;
                triangles.Add(i); triangles.Add(next); triangles.Add(4 + i);
                triangles.Add(4 + i); triangles.Add(next); triangles.Add(4 + next);
            }
            triangles.AddRange(new[] { 4, 5, 6, 4, 6, 7 });
            return FinishWater(name, parent, vertices, uvs, triangles);
        }

        private GameObject FinishWater(string name, Transform parent, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
        {
            // Keep only triangles facing up so the surface is visible from above whatever order they were listed in.
            for (int t = 0; t < triangles.Count; t += 3)
            {
                Vector3 a = vertices[triangles[t]], b = vertices[triangles[t + 1]], c = vertices[triangles[t + 2]];
                if (Vector3.Cross(b - a, c - a).y < 0f)
                    (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _generatedAssets.Add(mesh);
            return WaterRenderer(name, parent, mesh);
        }

        // A disc of water with depth growing towards the middle so the shallows foam against the bank.
        private void BuildLakeWater(JourneyRoute.Section section, Transform lake, float level)
        {
            const int segments = 40;
            float[] rings = { 0f, .45f, .78f, 1f };
            float[] depths = { 3.2f, 2.4f, 1.1f, .12f };
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var random = new JourneyRandom(section.DecorationSeed ^ 0x1A4Eu);
            vertices.Add(LakePoint(section, 0f, 0f, level));
            uvs.Add(new Vector2(depths[0], .5f));
            for (int r = 1; r < rings.Length; r++)
            {
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    float radius = (LakeRadius(section, angle) + 1.4f) * rings[r];
                    vertices.Add(LakePoint(section, Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, level));
                    uvs.Add(new Vector2(depths[r], random.Range(0f, 1f)));
                }
            }
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                triangles.Add(0);
                triangles.Add(1 + next);
                triangles.Add(1 + i);
            }
            for (int r = 1; r < rings.Length - 1; r++)
            {
                int inner = 1 + (r - 1) * segments, outer = 1 + r * segments;
                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    triangles.Add(inner + i);
                    triangles.Add(inner + next);
                    triangles.Add(outer + i);
                    triangles.Add(outer + i);
                    triangles.Add(inner + next);
                    triangles.Add(outer + next);
                }
            }
            var mesh = new Mesh { name = "Lake water" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _generatedAssets.Add(mesh);
            WaterRenderer("Lake water", lake, mesh);
        }

        // A river winding along the bottom of a gorge; purely visual, the fall catcher handles anyone who drops in.
        private void BuildRiver(JourneyRoute.Section section, Transform parent, System.Func<float, float> stationAt,
            float reach, float halfWidth, float level)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var random = new JourneyRandom(section.DecorationSeed ^ 0x81FEu);
            int previous = -1;
            for (float offset = -reach; offset <= reach; offset += 5f)
            {
                float z = stationAt(offset);
                int index = vertices.Count;
                for (int edge = -1; edge <= 1; edge++)
                {
                    vertices.Add(_route.WorldPosition(section.Center(z) + offset, level, z + edge * halfWidth));
                    uvs.Add(new Vector2(edge == 0 ? 2.6f : .15f, random.Range(0f, 1f)));
                }
                if (previous >= 0)
                {
                    AddQuad(triangles, previous, previous + 1, index, index + 1);
                    AddQuad(triangles, previous + 1, previous + 2, index + 1, index + 2);
                }
                previous = index;
            }
            var mesh = new Mesh { name = "River" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _generatedAssets.Add(mesh);
            var river = WaterRenderer("River", parent, mesh);
            // Seen from the road the river runs under the bridge, so double-sided winding is not needed.
            river.GetComponent<MeshRenderer>().receiveShadows = false;
        }
    }
}
