using System;
using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    // Refine from the actual heightmap, including samples BETWEEN base-grid vertices.
    // Stitch every leaf to its neighbours' edge samples so refinement cannot open cracks.
    internal sealed class LowPolyTerrainMesher
    {
        internal const int ChunkSpan = 8;
        private struct Cell
        {
            internal int x0, z0, x1, z1;
        }

        private readonly float[,] heights;
        private readonly Vector3 size;
        private readonly int cells;
        private readonly float tolerance;
        private readonly LowPolyTerrainPaint paint;
        private readonly List<Cell> leaves = new List<Cell>();
        private readonly SortedSet<int>[] rows;
        private readonly SortedSet<int>[] columns;
        private readonly int startX, startZ, endX, endZ;

        private LowPolyTerrainMesher(TerrainData data, LowPolyTerrainMesh target, LowPolyTerrainPaint paint, RectInt region)
        {
            this.paint = paint;
            int samples = Mathf.Min(data.heightmapResolution,
                Mathf.ClosestPowerOfTwo(Mathf.Clamp(target.detailResolution - 1, 32, 1024)) + 1);
            cells = samples - 1;
            int baseCells = Mathf.Min(cells, Mathf.Clamp(target.resolution - 1, 8, 256));
            startX = region.xMin * cells / baseCells;
            startZ = region.yMin * cells / baseCells;
            endX = region.xMax * cells / baseCells;
            endZ = region.yMax * cells / baseCells;
            size = data.size;
            tolerance = Mathf.Max(0.01f, target.heightError);
            heights = samples == data.heightmapResolution ? data.GetHeights(startX, startZ, endX - startX + 1, endZ - startZ + 1) :
                data.GetInterpolatedHeights(startX / (float)cells, startZ / (float)cells,
                    endX - startX + 1, endZ - startZ + 1, 1f / cells, 1f / cells);
            if (samples == data.heightmapResolution)
                for (int z = 0; z < heights.GetLength(0); z++)
                    for (int x = 0; x < heights.GetLength(1); x++)
                        heights[z, x] *= size.y;
            rows = new SortedSet<int>[samples];
            columns = new SortedSet<int>[samples];
        }

        internal static void Append(TerrainData data, LowPolyTerrainMesh target, LowPolyTerrainPaint paint,
            Action<Vector3, Vector3, Vector3, int, int> emit, RectInt? baseRegion = null)
        {
            int baseCells = BaseCells(data, target);
            RectInt region = baseRegion ?? new RectInt(0, 0, baseCells, baseCells);
            var builder = new LowPolyTerrainMesher(data, target, paint, region);
            for (int z = region.yMin; z < region.yMax; z++)
                for (int x = region.xMin; x < region.xMax; x++)
                    builder.Refine(new Cell
                    {
                        x0 = x * builder.cells / baseCells,
                        x1 = (x + 1) * builder.cells / baseCells,
                        z0 = z * builder.cells / baseCells,
                        z1 = (z + 1) * builder.cells / baseCells
                    });
            foreach (Cell cell in builder.leaves)
            {
                builder.Mark(cell.x0, cell.z0); builder.Mark(cell.x1, cell.z0);
                builder.Mark(cell.x0, cell.z1); builder.Mark(cell.x1, cell.z1);
            }
            // Dense, deterministic chunk borders let a brush rebuild one chunk without
            // inspecting or retessellating its neighbours.
            for (int x = region.xMin; ; x = Mathf.Min(x + ChunkSpan, region.xMax))
            {
                int sample = x * builder.cells / baseCells;
                for (int z = builder.startZ; z <= builder.endZ; z++) builder.Mark(sample, z);
                if (x == region.xMax) break;
            }
            for (int z = region.yMin; ; z = Mathf.Min(z + ChunkSpan, region.yMax))
            {
                int sample = z * builder.cells / baseCells;
                for (int x = builder.startX; x <= builder.endX; x++) builder.Mark(x, sample);
                if (z == region.yMax) break;
            }
            var edge = new List<Vector3>();
            foreach (Cell cell in builder.leaves)
            {
                edge.Clear();
                foreach (int x in builder.rows[cell.z0].GetViewBetween(cell.x0, cell.x1))
                    edge.Add(builder.Point(x, cell.z0));
                foreach (int z in builder.columns[cell.x1].GetViewBetween(cell.z0 + 1, cell.z1))
                    edge.Add(builder.Point(cell.x1, z));
                var top = builder.rows[cell.z1].GetViewBetween(cell.x0, cell.x1 - 1);
                foreach (int x in top.Reverse())
                    edge.Add(builder.Point(x, cell.z1));
                if (cell.z1 - cell.z0 > 1)
                    foreach (int z in builder.columns[cell.x0].GetViewBetween(cell.z0 + 1, cell.z1 - 1).Reverse())
                        edge.Add(builder.Point(cell.x0, z));
                Vector3 center = builder.Point((cell.x0 + cell.x1) * 0.5f, (cell.z0 + cell.z1) * 0.5f);
                for (int i = 0; i < edge.Count; i++)
                    emit(center, edge[(i + 1) % edge.Count], edge[i], cell.x0 * 37 + i, cell.z0);
            }
        }

        internal static int BaseCells(TerrainData data, LowPolyTerrainMesh target) =>
            Mathf.Min(data.heightmapResolution - 1,
                Mathf.ClosestPowerOfTwo(Mathf.Clamp(target.detailResolution - 1, 32, 1024)),
                Mathf.Clamp(target.resolution - 1, 8, 256));

        private float Height(int x, int z) => heights[z - startZ, x - startX];

        private void Mark(int x, int z)
        {
            if (rows[z] == null) rows[z] = new SortedSet<int>();
            if (columns[x] == null) columns[x] = new SortedSet<int>();
            rows[z].Add(x);
            columns[x].Add(z);
        }

        private void Refine(Cell cell)
        {
            if ((cell.x1 - cell.x0 > 1 || cell.z1 - cell.z0 > 1) && NeedsDetail(cell))
            {
                int midX = (cell.x0 + cell.x1) / 2;
                int midZ = (cell.z0 + cell.z1) / 2;
                if (cell.x1 - cell.x0 > 1 && cell.z1 - cell.z0 > 1)
                {
                    Refine(new Cell { x0 = cell.x0, z0 = cell.z0, x1 = midX, z1 = midZ });
                    Refine(new Cell { x0 = midX, z0 = cell.z0, x1 = cell.x1, z1 = midZ });
                    Refine(new Cell { x0 = cell.x0, z0 = midZ, x1 = midX, z1 = cell.z1 });
                    Refine(new Cell { x0 = midX, z0 = midZ, x1 = cell.x1, z1 = cell.z1 });
                }
                else if (cell.x1 - cell.x0 > 1)
                {
                    Refine(new Cell { x0 = cell.x0, z0 = cell.z0, x1 = midX, z1 = cell.z1 });
                    Refine(new Cell { x0 = midX, z0 = cell.z0, x1 = cell.x1, z1 = cell.z1 });
                }
                else
                {
                    Refine(new Cell { x0 = cell.x0, z0 = cell.z0, x1 = cell.x1, z1 = midZ });
                    Refine(new Cell { x0 = cell.x0, z0 = midZ, x1 = cell.x1, z1 = cell.z1 });
                }
                return;
            }
            leaves.Add(cell);
        }

        private bool NeedsDetail(Cell cell)
        {
            if (paint != null && paint.RequiresDetail(cell.x0 / (float)cells, cell.z0 / (float)cells,
                cell.x1 / (float)cells, cell.z1 / (float)cells))
                return true;
            float a = Height(cell.x0, cell.z0);
            float b = Height(cell.x1, cell.z0);
            float c = Height(cell.x0, cell.z1);
            float d = Height(cell.x1, cell.z1);
            // Also split a twisted bilinear patch: its center fan is piecewise planar.
            if (Mathf.Abs(a + d - b - c) * 0.25f > tolerance)
                return true;
            for (int z = cell.z0; z <= cell.z1; z++)
            {
                float v = (z - cell.z0) / (float)(cell.z1 - cell.z0);
                for (int x = cell.x0; x <= cell.x1; x++)
                {
                    float u = (x - cell.x0) / (float)(cell.x1 - cell.x0);
                    float estimate = Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
                    if (Mathf.Abs(Height(x, z) - estimate) > tolerance)
                        return true;
                }
            }
            return false;
        }

        private Vector3 Point(float x, float z)
        {
            int x0 = Mathf.FloorToInt(x);
            int z0 = Mathf.FloorToInt(z);
            int x1 = Mathf.Min(x0 + 1, endX);
            int z1 = Mathf.Min(z0 + 1, endZ);
            float height = Mathf.Lerp(Mathf.Lerp(Height(x0, z0), Height(x1, z0), x - x0),
                Mathf.Lerp(Height(x0, z1), Height(x1, z1), x - x0), z - z0);
            return new Vector3(x / cells * size.x, height, z / cells * size.z);
        }
    }
}
