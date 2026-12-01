using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    internal sealed class LowPolyFieldGround
    {
        internal readonly Terrain Source;
        private readonly LowPolyTerrainSurface surface;

        internal LowPolyFieldGround(LowPolyField field, List<Vector2> boundary)
        {
            Source = field.terrainSource != null ? field.terrainSource : FindSource(field, boundary);
            if (Source == null || !field.followLowPolySurface)
                return;
            foreach (LowPolyTerrainMesh candidate in Resources.FindObjectsOfTypeAll<LowPolyTerrainMesh>())
            {
                if (candidate.sourceTerrain != Source || candidate.gameObject.scene != field.gameObject.scene ||
                    !candidate.isActiveAndEnabled || !candidate.gameObject.activeInHierarchy)
                    continue;
                candidate.CacheComponents();
                if (!candidate.meshRenderer.enabled || candidate.meshFilter.sharedMesh == null ||
                    !candidate.meshFilter.sharedMesh.isReadable)
                    continue;
                surface = LowPolyTerrainSurface.GetCached(candidate.meshFilter);
                break;
            }
        }

        private static Terrain FindSource(LowPolyField field, List<Vector2> boundary)
        {
            Terrain best = null;
            int bestCoverage = 0;
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                if (terrain.gameObject.scene != field.gameObject.scene || terrain.terrainData == null)
                    continue;
                int coverage = 0;
                foreach (Vector2 point in boundary)
                    if (Inside(terrain, new Vector3(point.x, 0, point.y)))
                        coverage++;
                if (coverage <= bestCoverage)
                    continue;
                best = terrain;
                bestCoverage = coverage;
            }
            return best;
        }

        private static bool Inside(Terrain source, Vector3 point)
        {
            Vector3 local = point - source.transform.position;
            Vector3 size = source.terrainData.size;
            return local.x >= 0 && local.z >= 0 && local.x <= size.x && local.z <= size.z;
        }

        internal bool Sample(Vector3 point, out float height)
        {
            if (surface != null)
                return surface.Sample(point, out height, out _, out _);
            height = 0;
            if (Source == null || Source.terrainData == null || !Inside(Source, point))
                return false;
            Vector3 local = point - Source.transform.position;
            Vector3 size = Source.terrainData.size;
            height = Source.transform.position.y + Source.terrainData.GetInterpolatedHeight(local.x / size.x, local.z / size.z);
            return true;
        }

        internal bool CollectTriangles(Bounds bounds, List<Vector3> output, out string message)
        {
            message = null;
            if (surface != null)
            {
                surface.CollectTriangles(bounds, output);
                return true;
            }
            TerrainData data = Source.terrainData;
            Vector3 origin = Source.transform.position;
            Vector3 step = data.heightmapScale;
            int cells = data.heightmapResolution - 1;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((bounds.min.x - origin.x) / step.x), 0, cells);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((bounds.max.x - origin.x) / step.x), 0, cells);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((bounds.min.z - origin.z) / step.z), 0, cells);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((bounds.max.z - origin.z) / step.z), 0, cells);
            if ((long)(x1 - x0) * (z1 - z0) > 150000)
            {
                message = "Cette parcelle couvre trop de details du Terrain. Utilise sa version low-poly ou reduis le contour.";
                return false;
            }
            if (x1 <= x0 || z1 <= z0)
                return true;
            float[,] heights = data.GetHeights(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
            for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                {
                    Vector3 a = origin + new Vector3(x * step.x, heights[z - z0, x - x0] * data.size.y, z * step.z);
                    Vector3 b = origin + new Vector3((x + 1) * step.x, heights[z - z0, x + 1 - x0] * data.size.y, z * step.z);
                    Vector3 c = origin + new Vector3(x * step.x, heights[z + 1 - z0, x - x0] * data.size.y, (z + 1) * step.z);
                    Vector3 d = origin + new Vector3((x + 1) * step.x, heights[z + 1 - z0, x + 1 - x0] * data.size.y, (z + 1) * step.z);
                    output.Add(a); output.Add(c); output.Add(b);
                    output.Add(b); output.Add(c); output.Add(d);
                }
            return true;
        }
    }
}
