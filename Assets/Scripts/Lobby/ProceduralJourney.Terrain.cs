using System.Collections.Generic;
using DwarfSimulator.Car;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Lobby
{
    public sealed partial class ProceduralJourney
    {
        private const float RowSpacing = 2.6f;
        private const float SeaLevel = -.62f;
        // Gorges are cut a fixed depth below the road, wherever the road runs: no 50 m walls in the mountains.
        private const float RavineDepth = 9f;
        private const float GorgeDepth = 14f;
        private const float ChasmDepth = 13f;
        private const float MoatDepth = 8f;

        // Road columns are fractions of the half width so ruts and the crown stay on the carriageway.
        private static readonly float[] RoadFractions = { 0f, .25f, .53f, .8f, 1f };
        // Even spacing near the road keeps trails, lakes and chasms crisp; the far landscape gets coarser.
        private static readonly float[] OuterOffsets = BuildOuterOffsets();

        // Saturated low-poly palette: City, Farmland, Forest, Mountain, Coast, Beach.
        private static readonly Color32[] MeadowColors =
        {
            new(112, 152, 82, 255), new(132, 170, 76, 255), new(68, 124, 64, 255),
            new(118, 140, 104, 255), new(116, 168, 98, 255), new(228, 206, 152, 255)
        };
        private static readonly Color32[] RoadColors =
        {
            new(68, 72, 77, 255), new(153, 117, 82, 255), new(124, 92, 66, 255),
            new(114, 125, 132, 255), new(91, 94, 92, 255), new(192, 161, 106, 255)
        };
        private static readonly Color32 CliffColor = new(118, 108, 98, 255);
        private static readonly Color32 MudColor = new(96, 86, 60, 255);
        private static readonly Color32 MossColor = new(52, 92, 58, 255);
        private static readonly Color32 CampGravel = new(158, 139, 108, 255);

        private float[][] _kickers;
        private float[] _lakeLevels;

        private struct GroundHint
        {
            public float Path, Rock, Wet, Camp;
        }

        private static float[] BuildOuterOffsets()
        {
            var offsets = new List<float>();
            float offset = 13f;
            float step = 2.5f;
            while (offset < 540f)
            {
                offsets.Add(offset);
                if (offset >= 112f) step = Mathf.Min(16f, step * 1.13f);
                offset += step;
            }
            offsets.Add(540f);
            return offsets.ToArray();
        }

        private void PlanTerrainFeatures()
        {
            _kickers = new float[_route.Sections.Count][];
            _lakeLevels = new float[_route.Sections.Count];
            foreach (var section in _route.Sections)
            {
                var random = new JourneyRandom(section.DecorationSeed ^ 0x4B1C7E55u);
                var kickers = new List<float>();
                if (section.Event != RoadEvent.None)
                {
                    int count = random.Range(1, 4);
                    for (int attempt = 0; attempt < 10 && kickers.Count < count; attempt++)
                    {
                        float z = random.Range(section.Start + 60f, section.End - 60f);
                        if (z > section.EventZ - 150f && z < section.EventZ + 100f) continue;
                        if (section.HasFork && z > section.ForkStart - 25f && z < section.ForkEnd + 25f) continue;
                        if (NearSpurJunction(section, z, 30f)) continue;
                        bool crowded = false;
                        foreach (float other in kickers) crowded |= Mathf.Abs(other - z) < 60f;
                        if (!crowded) kickers.Add(z);
                    }
                }
                _kickers[section.Index] = kickers.ToArray();
            }

            foreach (var section in _route.Sections)
            {
                if (!section.HasLake) continue;
                float natural = Elevation(section, section.LakeOffset, section.LakeZ, out _, false);
                _lakeLevels[section.Index] = Mathf.Max(1.4f, natural - .6f);
            }
        }

        private static bool NearSpurJunction(JourneyRoute.Section section, float z, float margin) =>
            (section.SpurA.Exists && Mathf.Abs(section.SpurA.StartZ + 8f - z) < margin) ||
            (section.SpurB.Exists && Mathf.Abs(section.SpurB.StartZ + 8f - z) < margin);

        // Only this band around the road can be reached; the far landscape is scenery without collision.
        private const float CollisionReach = 175f;

        private static float GroundStart(JourneyRoute.Section section) => section.Index == 0 ? TownBackZ : section.Start;

        private void BuildGround(JourneyRoute.Section section, Transform parent)
        {
            float start = GroundStart(section);
            int rows = Mathf.CeilToInt((section.End - start) / RowSpacing);
            int center = OuterOffsets.Length + RoadFractions.Length - 1;
            int columns = center * 2 + 1;
            int reach = RoadFractions.Length - 1;
            while (reach + 1 - RoadFractions.Length < OuterOffsets.Length &&
                   OuterOffsets[reach + 1 - RoadFractions.Length] <= CollisionReach)
                reach++;
            var vertices = new Vector3[(rows + 1) * columns];
            var colors = new Color32[vertices.Length];
            var triangles = new List<int>(rows * (columns - 1) * 6);
            int collisionColumns = reach * 2 + 1;
            var collisionVertices = new Vector3[(rows + 1) * collisionColumns];
            var collisionTriangles = new List<int>(rows * (collisionColumns - 1) * 6);

            for (int row = 0; row <= rows; row++)
            {
                float z = RowZ(start, section.End, row, rows);
                float width = RoadHalfWidth(section, z);
                for (int column = 0; column < columns; column++)
                {
                    int across = Mathf.Abs(column - center);
                    float offset = across < RoadFractions.Length
                        ? RoadFractions[across] * width
                        : OuterOffsets[across - RoadFractions.Length];
                    if (column < center) offset = -offset;
                    int index = row * columns + column;
                    float height = Elevation(section, offset, z, out var hint);
                    vertices[index] = _route.WorldPosition(section.Center(z) + offset, height, z);
                    colors[index] = GroundColor(section, offset, z, vertices[index], across < 4, hint);
                    bool collides = across <= reach;
                    int local = column - (center - reach);
                    if (collides)
                        collisionVertices[row * collisionColumns + local] = vertices[index];

                    if (row == rows || column == columns - 1) continue;
                    AddCell(triangles, index, columns, (column + row) % 2 == 0);
                    if (collides && local < collisionColumns - 1)
                        AddCell(collisionTriangles, row * collisionColumns + local, collisionColumns, (column + row) % 2 == 0);
                }
            }

            var mesh = new Mesh { name = section.Biome + " landscape", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _generatedAssets.Add(mesh);

            var collision = new Mesh { name = section.Biome + " collision", indexFormat = IndexFormat.UInt32 };
            collision.SetVertices(collisionVertices);
            collision.SetTriangles(collisionTriangles, 0);
            collision.RecalculateBounds();
            _generatedAssets.Add(collision);

            var ground = NewObject("Terrain and road", parent).gameObject;
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            var groundRenderer = ground.AddComponent<MeshRenderer>();
            groundRenderer.sharedMaterial = terrainMaterial;
            groundRenderer.lightProbeUsage = LightProbeUsage.Off;
            groundRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            // The road receives shadows; the terrain itself only casts them across its own slopes nearby.
            groundRenderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            ground.AddComponent<MeshCollider>().sharedMesh = collision;
            var surface = ground.AddComponent<DrivingSurface>();
            surface.SetSurface(section.Biome == JourneyBiome.City || section.Biome == JourneyBiome.Coast
                ? DrivingSurfaceKind.Asphalt : DrivingSurfaceKind.Dirt);
            if (section.Biome == JourneyBiome.Mountain)
                surface.SnowAt = position =>
                {
                    Vector2 course = _route.CoursePosition(position);
                    return BiomeWeight(section, JourneyBiome.Mountain, course.x, course.y) > .52f &&
                        position.y > 24f + 5f * Mathf.PerlinNoise(course.x * .035f, course.y * .021f);
                };
            if (section.Biome is not (JourneyBiome.City or JourneyBiome.Beach))
                surface.RoughAt = position =>
                {
                    // Leaving the road costs speed and grip: shortcuts across the hills are never free.
                    Vector2 course = _route.CoursePosition(position);
                    float z = Mathf.Clamp(course.y, section.Start, section.End);
                    float offset = course.x - section.Center(z);
                    if (Mathf.Abs(offset) < RoadHalfWidth(section, z) + 2.5f || InsideCamp(section, offset, z, 2f))
                        return false;
                    Elevation(section, offset, z, out var hint);
                    return hint.Path < .4f && hint.Camp < .3f;
                };
            if (section.Biome is JourneyBiome.City or JourneyBiome.Coast)
                BuildRoadMarkings(section, parent, section.Biome == JourneyBiome.City ? TownStreetZ : section.Start + 5f);
            BuildTrailRibbons(section, parent);
        }

        private static void AddCell(List<int> triangles, int index, int columns, bool even)
        {
            if (even)
                AddQuad(triangles, index, index + columns, index + 1, index + columns + 1);
            else
            {
                triangles.Add(index);
                triangles.Add(index + columns);
                triangles.Add(index + columns + 1);
                triangles.Add(index);
                triangles.Add(index + columns + 1);
                triangles.Add(index + 1);
            }
        }

        private static float RowZ(float start, float end, int row, int rows) =>
            row == rows ? end : start + (end - start) * row / rows;

        private static float RowZ(JourneyRoute.Section section, int row, int rows) =>
            RowZ(section.Start, section.End, row, rows);

        private void BuildRoadMarkings(JourneyRoute.Section section, Transform parent, float from)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (float z = from; z + 2.8f < section.End; z += 9)
            {
                if (section.Event != RoadEvent.None && Mathf.Abs(z - section.EventZ) < 38f) continue;
                int index = vertices.Count;
                var lift = Vector3.up * .055f;
                vertices.Add(Point(section, -.10f, z) + lift);
                vertices.Add(Point(section, -.10f, z + 2.8f) + lift);
                vertices.Add(Point(section, .10f, z) + lift);
                vertices.Add(Point(section, .10f, z + 2.8f) + lift);
                AddQuad(triangles, index, index + 1, index + 2, index + 3);
            }

            var mesh = new Mesh { name = "Road markings" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            _generatedAssets.Add(mesh);
            var markings = NewObject(mesh.name, parent).gameObject;
            markings.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = markings.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Paint(new Color32(230, 215, 160, 255));
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Thin dirt ribbons sit on rows shared with the terrain, so they never sink into the flattened bed below.
        private void BuildTrailRibbons(JourneyRoute.Section section, Transform parent)
        {
            int rows = Mathf.CeilToInt(section.Length / RowSpacing);
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            Color32 dirt = Color.Lerp(RoadColors[(int)section.Biome], MudColor, .35f);

            void Ribbon(System.Func<float, float> offsetAt, System.Func<float, bool> include, float halfWidth)
            {
                int previous = -1;
                for (int row = 0; row <= rows; row++)
                {
                    float z = RowZ(section, row, rows);
                    if (!include(z))
                    {
                        previous = -1;
                        continue;
                    }
                    float center = offsetAt(z);
                    int index = vertices.Count;
                    for (int edge = -1; edge <= 1; edge++)
                    {
                        float offset = center + edge * halfWidth;
                        float height = Elevation(section, offset, z, out _) + .07f;
                        vertices.Add(_route.WorldPosition(section.Center(z) + offset, height, z));
                        float tone = .86f + .2f * Mathf.PerlinNoise(offset * .4f, z * .37f);
                        colors.Add(Color.Lerp(dirt, MossColor, edge == 0 ? 0f : .18f) * tone);
                    }
                    if (previous >= 0)
                    {
                        AddQuad(triangles, previous, index, previous + 1, index + 1);
                        AddQuad(triangles, previous + 1, index + 1, previous + 2, index + 2);
                    }
                    previous = index;
                }
            }

            if (section.HasFork)
            {
                float halfWidth = ForkHalfWidth(section.Fork) * .86f;
                Ribbon(section.ForkOffset, z => section.ForkCovers(z) &&
                    Mathf.Abs(section.ForkOffset(z)) > RoadHalfWidth(section, z) + halfWidth + .6f &&
                    !(section.Fork == ForkKind.RopeShortcut && Mathf.Abs(z - section.ForkMiddle) < 17f), halfWidth);
            }
            foreach (var spur in Spurs(section))
            {
                Ribbon(spur.Offset, z => spur.Covers(z) &&
                    Mathf.Abs(spur.Offset(z)) > RoadHalfWidth(section, z) + Spur.HalfWidth + .6f, Spur.HalfWidth * .8f);
            }
            if (vertices.Count == 0) return;

            var mesh = new Mesh { name = "Trail ribbons" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            _generatedAssets.Add(mesh);
            var ribbon = NewObject(mesh.name, parent).gameObject;
            ribbon.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = ribbon.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = terrainMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static IEnumerable<Spur> Spurs(JourneyRoute.Section section)
        {
            if (section.SpurA.Exists) yield return section.SpurA;
            if (section.SpurB.Exists) yield return section.SpurB;
        }

        private static float ForkHalfWidth(ForkKind kind) => kind switch
        {
            ForkKind.CliffLedge => 2.9f,
            ForkKind.LogTrail => 3.1f,
            _ => 3.3f
        };

        private float RoadHalfWidth(JourneyRoute.Section section, float z)
        {
            float width;
            if (section.Biome == JourneyBiome.City)
                width = Mathf.Lerp(TownStreetHalfWidth, 5.3f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(TownEndZ - 10f, TownEndZ + 40f, z)));
            else
            {
                width = Mathf.Lerp(4.65f, 5.3f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(74f, 115f, Mathf.Abs(z - section.EventZ))));
                // Lanes breathe in and out between work sites; seams and challenge areas keep their nominal width.
                float breathe = .84f + .28f * Mathf.PerlinNoise(_route.ReliefOffset * .3f + z * .009f, 4.2f);
                width *= Mathf.Lerp(1f, breathe, EdgeFade(section, z, 40f) * AwayFromEvent(section, z));
            }
            // Expanding the cross-section preserves lane width on diagonal stretches.
            float slope = SeamlessSlope(section, z);
            return Mathf.Min(11.9f, width * Mathf.Sqrt(1f + slope * slope));
        }

        // Samples the neighbouring section past a seam so both sides of a join agree on the road width.
        private float SeamlessSlope(JourneyRoute.Section section, float z)
        {
            float CenterAt(float station)
            {
                if (station > section.End && section.Index + 1 < _route.Sections.Count)
                    return _route.Sections[section.Index + 1].Center(station);
                if (station < section.Start && section.Index > 0)
                    return _route.Sections[section.Index - 1].Center(station);
                return section.Center(station);
            }
            return (CenterAt(z + 1f) - CenterAt(z - 1f)) * .5f;
        }

        private static float EdgeFade(JourneyRoute.Section section, float z, float distance) =>
            Mathf.SmoothStep(0f, 1f, Mathf.Min(z - section.Start, section.End - z) / distance);

        // Zero across the camp and challenge site, rising to one away from them.
        private static float AwayFromEvent(JourneyRoute.Section section, float z)
        {
            if (section.Event == RoadEvent.None) return 1f;
            float outside = Mathf.Max(section.EventZ - 118f - z, z - (section.EventZ + 78f));
            return Mathf.SmoothStep(0f, 1f, outside / 30f);
        }

        // Rolling crests, washboard and the odd kicker make the road feel driven rather than paved.
        private float RoadRelief(JourneyRoute.Section section, float z)
        {
            if (section.Biome is JourneyBiome.City or JourneyBiome.Beach) return 0f;
            float fade = EdgeFade(section, z, 45f) * AwayFromEvent(section, z);
            if (fade <= 0f) return 0f;
            float noise = _route.ReliefOffset + section.Index * 37.1f;
            float rolling = (Mathf.PerlinNoise(noise + z * .0125f, 3.7f) - .5f) * 5.5f;
            float bumps = (Mathf.PerlinNoise(noise + z * .072f, 9.1f) - .5f) * 1.15f;
            float kick = 0f;
            if (_kickers != null)
                foreach (float kicker in _kickers[section.Index])
                {
                    float t = (z - kicker) / 8.5f;
                    if (Mathf.Abs(t) < 1f) kick += 1.3f * (.5f + .5f * Mathf.Cos(t * Mathf.PI));
                }
            return fade * (rolling + bumps + kick);
        }

        private float MainRoadHeight(JourneyRoute.Section section, float z) => section.RoadHeight(z) + RoadRelief(section, z);

        private float ForkHeight(JourneyRoute.Section section, float z)
        {
            float t = Mathf.Clamp01((z - section.ForkStart) / section.ForkLength);
            float window = Mathf.Sin(t * Mathf.PI);
            float height = MainRoadHeight(section, z);
            return section.Fork switch
            {
                ForkKind.LogTrail => height + (Mathf.PerlinNoise(_route.ReliefOffset + z * .095f, 5.5f) - .5f) * 1.6f * window,
                ForkKind.CliffLedge => height + 4.5f * window,
                _ => height
            };
        }

        private float SpurHeight(JourneyRoute.Section section, Spur spur, float z) =>
            MainRoadHeight(section, Mathf.Min(z, spur.EndZ)) + spur.Rise(z);

        private Vector3 Point(JourneyRoute.Section section, float offset, float z) =>
            _route.WorldPosition(section.Center(z) + offset, Elevation(section, offset, z, out _), z);

        private float Elevation(JourneyRoute.Section section, float offset, float z, out GroundHint hint, bool features = true)
        {
            hint = default;
            float x = section.Center(z) + offset;
            float distance = Mathf.Abs(offset);
            float width = RoadHalfWidth(section, z);
            float roadside = width + 6f;
            float noise = _route.ReliefOffset;
            float road = MainRoadHeight(section, z);
            float elevation = road;

            float rolling = Mathf.PerlinNoise(noise + x * .0105f, noise + z * .009f);
            float ridge = Mathf.PerlinNoise(noise * .71f + x * .0035f, noise + z * .005f);
            float detail = Mathf.PerlinNoise(noise + x * .039f, noise * .8f + z * .036f);
            float mountain = BiomeWeight(section, JourneyBiome.Mountain, x, z);
            float beach = BiomeWeight(section, JourneyBiome.Beach, x, z);
            float settlement = Mathf.Max(BiomeWeight(section, JourneyBiome.City, x, z), beach);
            float plain = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13, 47, distance));
            float landform = (rolling - .41f) * 39 + (ridge - .39f) * 44 + (detail - .5f) * 8;
            float peak = Mathf.Pow(Mathf.Max(0, ridge * 1.65f - .46f), 2f) * 145f + rolling * 24f;
            float relief = landform * (1f - settlement * .86f) + mountain * peak;
            // The higher the hills next to the road, the further away they start: slopes, never walls.
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(roadside, roadside + 62f + Mathf.Abs(relief) * 1.1f, distance));
            elevation += blend * relief;
            elevation -= 1.0f * plain * (1f - settlement);
            // Inland hollows level out above the sea instead of flooding into jagged puddles.
            // On the beach the sand only goes under water towards the sea at the end, never in puddles inland.
            float seaward = section.Biome == JourneyBiome.Beach
                ? Mathf.InverseLerp(section.End - 90f, section.End - 25f, z) : 0f;
            float floorWeight = Mathf.SmoothStep(0f, 1f, blend / .3f) * (1f - beach * seaward);
            elevation = Mathf.Lerp(elevation, SoftFloor(elevation), floorWeight);

            if (section.Biome == JourneyBiome.City)
                elevation = TownGround(section, offset, z, elevation, road, rolling, ridge);

            // Merge the terrain into a shoreline around the outside of the route.
            float shoreNoise = Mathf.PerlinNoise(noise + x * .004f, z * .006f);
            float shore = Mathf.InverseLerp(345f + shoreNoise * 65f, OuterOffsets[^1], distance);
            elevation = Mathf.Lerp(elevation, -10f - rolling * 6f, Mathf.SmoothStep(0f, 1f, shore));
            elevation = ShoreCut(elevation);

            if (features)
                ApplyFeatures(section, offset, z, distance, width, ref elevation, ref hint);

            float along = z - section.EventZ;
            if (section.Event == RoadEvent.RavineJump && Mathf.Abs(along) < 45)
            {
                float ravineBend = Mathf.Sin(offset * .105f) * Mathf.InverseLerp(6, 39, distance) * 6f;
                float channel = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(10f, 3.5f, Mathf.Abs(along - 1.5f + ravineBend)));
                float ravineFade = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(107f, 47f, distance));
                elevation = Mathf.Lerp(elevation, EventFloor(section) - RavineDepth, channel * ravineFade);
                hint.Rock = Mathf.Max(hint.Rock, channel * ravineFade);
                float ramp = Mathf.InverseLerp(-24f, -8f, along) *
                    (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-8f, -4f, along)));
                elevation += ramp * 2.1f * Mathf.InverseLerp(10f, width, distance);
            }

            if (section.Event == RoadEvent.RopeBridge && Mathf.Abs(along) < 40f)
            {
                float wobble = Mathf.Sin(offset * .06f + noise) * 5f * Mathf.InverseLerp(12f, 45f, distance);
                float channel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(23f, 10f, Mathf.Abs(along + wobble)));
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(190f, 150f, distance));
                elevation = Mathf.Lerp(elevation, EventFloor(section) - GorgeDepth, channel * fade);
                hint.Rock = Mathf.Max(hint.Rock, channel * fade);
            }

            if (section.Event == RoadEvent.Drawbridge && Mathf.Abs(along) < 30f)
            {
                float channel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(11f, 5f, Mathf.Abs(along + MoatBend(offset))));
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(190f, 150f, distance));
                elevation = Mathf.Lerp(elevation, EventFloor(section) - MoatDepth, channel * fade);
                hint.Rock = Mathf.Max(hint.Rock, channel * fade);
            }

            if (section.Event == RoadEvent.Floodgate)
            {
                float canal = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(13f, 8f, Mathf.Abs(offset + section.EventSide * 19f)));
                float basin = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(27f, 19f, Mathf.Abs(along + 7f)));
                elevation -= canal * basin * 2.55f;
            }

            if (distance < width && section.Biome is not (JourneyBiome.City or JourneyBiome.Coast))
            {
                // A slight crown with two worn wheel ruts.
                float across = distance / width;
                float rut = (distance - width * .53f) / (width * .17f);
                elevation += .07f * (1f - across * across) - .12f * Mathf.Exp(-rut * rut);
            }
            return elevation;
        }

        // Blend factor for levelling ground to a target height: the transition widens with the height to make up,
        // so cuttings and embankments become slopes (about 40°) instead of vertical walls.
        private static float Embank(float gap, float inner, float apron, float current, float target)
        {
            float outer = inner + apron + Mathf.Abs(target - current) * 1.6f;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(outer, inner, gap));
        }

        // Gorges at a challenge share one flat floor, so their river never pokes through it on a sloping road.
        private float EventFloor(JourneyRoute.Section section) => MainRoadHeight(section, section.EventZ);

        // Steepens the ground where it crosses the sea surface, so the waterline stays crisp instead of flickering.
        private static float ShoreCut(float elevation) =>
            elevation - 1.8f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, -.5f, elevation));

        private static float SoftFloor(float elevation)
        {
            const float floor = 1.6f;
            if (elevation >= floor) return elevation;
            return floor - 1.35f * (1f - Mathf.Exp(-(floor - elevation) / 1.35f));
        }

        private void ApplyFeatures(JourneyRoute.Section section, float offset, float z, float distance, float width,
            ref float elevation, ref GroundHint hint)
        {
            if (section.Event != RoadEvent.None)
                ApplyCampPad(section, offset, z, ref elevation, ref hint);

            if (section.ForkCovers(z))
            {
                float path = section.ForkOffset(z);
                float halfWidth = ForkHalfWidth(section.Fork);
                float gap = Mathf.Abs(offset - path);
                float trail = ForkHeight(section, z);
                elevation = Mathf.Lerp(elevation, trail, Embank(gap, halfWidth + 2.2f, 7.8f, elevation, trail));
                hint.Path = Mathf.Max(hint.Path, Mathf.InverseLerp(halfWidth + 1.4f, halfWidth - .4f, gap));

                // Positive values point from the shortcut towards the safe road.
                float towardRoad = (offset - path) * section.ForkSide;
                float roadGap = Mathf.Abs(section.Bulge(z));
                float t = (z - section.ForkStart) / section.ForkLength;
                if (section.Fork == ForkKind.RopeShortcut)
                {
                    float along = z - section.ForkMiddle + Mathf.Sin(towardRoad * .09f) * 3f;
                    float limit = Mathf.Abs(section.ForkBulge) - 19f;
                    float span = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(17f, 8f, Mathf.Abs(along)));
                    float sideways = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(limit, limit - 12f, towardRoad)) *
                        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-62f, -50f, towardRoad));
                    float chasm = span * sideways;
                    elevation = Mathf.Lerp(elevation, MainRoadHeight(section, section.ForkMiddle) - ChasmDepth, chasm);
                    hint.Rock = Mathf.Max(hint.Rock, chasm);
                }
                else if (section.Fork == ForkKind.CliffLedge)
                {
                    float core = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, .3f, t)) *
                        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.84f, .7f, t));
                    float drop = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(halfWidth + 1f, halfWidth + 11f, gap)) *
                        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(halfWidth + 34f, halfWidth + 23f, gap)) *
                        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(roadGap - 13f, roadGap - 19f, towardRoad));
                    elevation = Mathf.Lerp(elevation, ForkHeight(section, z) - ChasmDepth - 3f, drop * core);
                    hint.Rock = Mathf.Max(hint.Rock, drop * core);
                }
            }

            foreach (var spur in Spurs(section))
            {
                if (z < spur.StartZ - 2f || z > spur.EndZ + 22f) continue;
                float path = spur.Offset(Mathf.Min(z, spur.EndZ));
                float beyond = Mathf.Max(0f, z - spur.EndZ);
                float gap = Mathf.Sqrt((offset - path) * (offset - path) + beyond * beyond);
                if (z >= spur.StartZ)
                {
                    float trail = SpurHeight(section, spur, z);
                    elevation = Mathf.Lerp(elevation, trail, Embank(gap, Spur.HalfWidth + 1.8f, 7.2f, elevation, trail));
                    hint.Path = Mathf.Max(hint.Path, Mathf.InverseLerp(Spur.HalfWidth + 1.2f, Spur.HalfWidth - .4f, gap));
                }

                Vector2 feature = spur.Feature;
                float fx = offset - feature.x, fz = z - feature.y;
                float reach = Mathf.Sqrt(fx * fx + fz * fz);
                float endHeight = SpurHeight(section, spur, spur.EndZ);
                if (spur.HasChasm)
                {
                    float wobble = 1f + .1f * Mathf.Sin(Mathf.Atan2(fz, fx) * 3f + spur.StartZ);
                    float pit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(21f * wobble, 11f * wobble, reach));
                    // Keep a solid lip at the end of the trail for the bridge anchor.
                    float lip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Spur.HalfWidth + 4f, Spur.HalfWidth + 1f,
                        Mathf.Abs(offset - (spur.Reach + spur.Side * 2.5f))) * Mathf.InverseLerp(9f, 4f, Mathf.Abs(z - spur.EndZ + 2f)));
                    elevation = Mathf.Lerp(elevation, endHeight, lip);
                    elevation = Mathf.Lerp(elevation, endHeight - ChasmDepth, pit * (1f - lip));
                    hint.Rock = Mathf.Max(hint.Rock, pit * (1f - lip));
                }
                else
                {
                    float clearing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(19f, 8f, reach));
                    elevation = Mathf.Lerp(elevation, endHeight, clearing);
                }
            }

            if (section.HasLake && _lakeLevels != null)
            {
                float lx = offset - section.LakeOffset;
                float lz = z - section.LakeZ;
                float reach = Mathf.Sqrt(lx * lx + lz * lz);
                float radius = LakeRadius(section, Mathf.Atan2(lz, lx));
                if (reach < radius + 12f)
                {
                    float level = _lakeLevels[section.Index];
                    float rim = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(radius + 12f, radius + 2.5f, reach));
                    elevation = Mathf.Lerp(elevation, level + .45f, rim);
                    float bowl = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(radius + .5f, radius - 6f, reach));
                    elevation = Mathf.Lerp(elevation, level - 2.8f, bowl);
                    hint.Wet = Mathf.Max(hint.Wet, Mathf.InverseLerp(radius + 5f, radius, reach));
                }
            }
        }

        private float LakeRadius(JourneyRoute.Section section, float angle) =>
            section.LakeRadius * (1f + .13f * Mathf.Sin(angle * 3f + section.LakeZ) + .06f * Mathf.Sin(angle * 5f - section.LakeZ));

        private Color32 GroundColor(JourneyRoute.Section section, float offset, float z, Vector3 point, bool road,
            GroundHint hint)
        {
            float x = section.Center(z) + offset;
            if (section.Biome == JourneyBiome.City && TryTownColor(offset, z, point, out var paving))
                return paving;
            Color baseColor = BiomeColor(section, x, z, road ? RoadColors : MeadowColors);
            float noise = _route.ReliefOffset;
            float texture = Mathf.PerlinNoise(noise + x * .12f, noise + z * .12f);
            float patch = Mathf.PerlinNoise(x * .036f + noise, z * .039f + noise * .45f);
            if (road)
            {
                float ruts = Mathf.Abs(Mathf.Abs(offset) - RoadHalfWidth(section, z) * .53f);
                return baseColor * (.83f + .18f * texture + .12f * Mathf.InverseLerp(.2f, .9f, ruts));
            }

            float mountain = BiomeWeight(section, JourneyBiome.Mountain, x, z);
            float forest = BiomeWeight(section, JourneyBiome.Forest, x, z);
            float snowLine = 30f + patch * 23f;
            float snow = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(snowLine - 8f, snowLine + 7f, point.y)) * mountain;
            baseColor = baseColor * (.84f + patch * .23f + texture * .11f);
            // Moss and flower meadows break up the large grass areas.
            baseColor = Color.Lerp(baseColor, MossColor, forest * Mathf.InverseLerp(.55f, .8f, patch) * .6f);
            float bloom = Mathf.InverseLerp(.72f, .9f, Mathf.PerlinNoise(x * .021f + noise * .3f, z * .019f));
            baseColor = Color.Lerp(baseColor, new Color32(168, 160, 92, 255), bloom * (1f - forest) * (1f - mountain) * .45f);
            if (hint.Path < .3f && hint.Wet < .3f && TryFieldColor(section, offset, z, out var crop))
                baseColor = Color.Lerp(baseColor, crop, .92f);
            // Rock faces show horizontal strata, which reads as cliffs rather than stretched grass.
            float strata = Mathf.Repeat(point.y * .42f + texture * .8f, 1f) < .5f ? .88f : 1.07f;
            baseColor = Color.Lerp(baseColor, (Color)CliffColor * ((.85f + texture * .25f) * strata), hint.Rock * .9f);
            baseColor = Color.Lerp(baseColor, new Color32(184, 200, 213, 255), snow * (1f - hint.Rock * .6f));
            baseColor = Color.Lerp(baseColor, MudColor, hint.Wet * .65f);
            baseColor = Color.Lerp(baseColor, (Color)CampGravel * (.9f + .18f * texture), hint.Camp);
            baseColor = Color.Lerp(baseColor, (Color)RoadColors[(int)section.Biome] * (.9f + .15f * texture), hint.Path * .85f);
            // Sand only along the real shoreline and on the beach, never in inland hollows.
            float coastline = Mathf.Max(Mathf.InverseLerp(250f, 330f, Mathf.Abs(offset)),
                BiomeWeight(section, JourneyBiome.Beach, x, z));
            float sand = Mathf.InverseLerp(2.6f, -.3f, point.y) * coastline * (1f - hint.Rock);
            baseColor = Color.Lerp(baseColor, new Color32(222, 198, 140, 255), sand * .85f);
            // Below the waterline the sea bed darkens so the shallows read through the water.
            return Color.Lerp(baseColor, new Color32(150, 140, 104, 255), Mathf.InverseLerp(-.6f, -3f, point.y) * .7f);
        }

        // All chunks sample the very same blend at both sides of their shared seam.
        private Color BiomeColor(JourneyRoute.Section section, float x, float z, Color32[] palette)
        {
            Color color = palette[(int)section.Biome];
            if (section.Index > 0)
                color = Color.Lerp(palette[(int)_route.Sections[section.Index - 1].Biome], color,
                    BoundaryBlend(section.Start, x, z));
            if (section.Index + 1 < _route.Sections.Count)
                color = Color.Lerp(color, palette[(int)_route.Sections[section.Index + 1].Biome],
                    BoundaryBlend(section.End, x, z));
            return color;
        }

        private float BiomeWeight(JourneyRoute.Section section, JourneyBiome biome, float x, float z)
        {
            float weight = section.Biome == biome ? 1f : 0f;
            if (section.Index > 0)
                weight = Mathf.Lerp(_route.Sections[section.Index - 1].Biome == biome ? 1f : 0f,
                    weight, BoundaryBlend(section.Start, x, z));
            if (section.Index + 1 < _route.Sections.Count)
                weight = Mathf.Lerp(weight, _route.Sections[section.Index + 1].Biome == biome ? 1f : 0f,
                    BoundaryBlend(section.End, x, z));
            return weight;
        }

        private float BoundaryBlend(float boundary, float x, float z)
        {
            float scale = Mathf.Min(boundary * .28f, 130f);
            float jitter = (Mathf.PerlinNoise(_route.ReliefOffset + x * .013f, boundary * .006f) - .5f) * scale * 1.3f;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(boundary - scale + jitter, boundary + scale + jitter, z));
        }

        private Quaternion RoadRotation(JourneyRoute.Section section, float z)
        {
            Vector3 from = _route.WorldPosition(section.Center(z - 1f), 0, z - 1f);
            Vector3 to = _route.WorldPosition(section.Center(z + 1f), 0, z + 1f);
            return Quaternion.LookRotation(to - from);
        }

        // Heading along a trail described as an offset function of the station.
        private Quaternion TrailRotation(JourneyRoute.Section section, System.Func<float, float> offsetAt, float z)
        {
            Vector3 from = _route.WorldPosition(section.Center(z - 1f) + offsetAt(z - 1f), 0, z - 1f);
            Vector3 to = _route.WorldPosition(section.Center(z + 1f) + offsetAt(z + 1f), 0, z + 1f);
            return Quaternion.LookRotation(to - from);
        }

        // True when nothing solid should be placed here: roads, trails, water, clearings and challenge sites.
        private bool IsClear(JourneyRoute.Section section, float offset, float z, float margin)
        {
            float slope = section.SlopeX(z);
            if (Mathf.Abs(offset) < RoadHalfWidth(section, z) + margin * Mathf.Sqrt(1f + slope * slope))
                return false;
            if (section.ForkCovers(z) &&
                Mathf.Abs(offset - section.ForkOffset(z)) < ForkHalfWidth(section.Fork) + margin + 1f)
                return false;
            foreach (var spur in Spurs(section))
            {
                if (z >= spur.StartZ - 3f && z <= spur.EndZ + 4f &&
                    Mathf.Abs(offset - spur.Offset(Mathf.Min(z, spur.EndZ))) < Spur.HalfWidth + margin + 1f)
                    return false;
                Vector2 feature = spur.Feature;
                float fx = offset - feature.x, fz = z - feature.y;
                float keep = spur.HasChasm ? 24f : 11f;
                if (fx * fx + fz * fz < (keep + margin) * (keep + margin))
                    return false;
            }
            if (section.HasLake)
            {
                float lx = offset - section.LakeOffset, lz = z - section.LakeZ;
                float keep = section.LakeRadius * 1.2f + 3f + margin;
                if (lx * lx + lz * lz < keep * keep) return false;
            }
            if (section.Event != RoadEvent.None)
            {
                float along = z - section.EventZ;
                // The lantern hunt keeps its woods thick right up to the road; only the gate and its walls are reserved.
                if (section.Event == RoadEvent.LanternHunt
                        ? Mathf.Abs(along) < 9f && Mathf.Abs(offset) < 50f
                        : Mathf.Abs(along) < 56f && Mathf.Abs(offset) < 42f)
                    return false;
                if (InsideCamp(section, offset, z, margin)) return false;
            }
            foreach (var clearing in _clearings)
            {
                float cx = offset - clearing.x, cz = z - clearing.y;
                float keep = clearing.z + margin;
                if (cx * cx + cz * cz < keep * keep) return false;
            }
            return true;
        }
    }
}
