using System.Collections.Generic;
using DwarfSimulator.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Lobby
{
    public sealed partial class ProceduralJourney
    {
        private enum MoteKind { Fireflies, Butterflies, Spores, Wisps }

        private readonly struct TreeBand
        {
            public readonly float From, To, Cell, Fill, MinScale, MaxScale;

            public TreeBand(float from, float to, float cell, float fill, float minScale, float maxScale)
            {
                From = from;
                To = to;
                Cell = cell;
                Fill = fill;
                MinScale = minScale;
                MaxScale = maxScale;
            }
        }

        private void BuildVegetation(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            TreeBand[] bands = section.Biome switch
            {
                // A wall of trunks right against the road, thinning into tall old growth behind it.
                JourneyBiome.Forest => new[] { new TreeBand(0f, 52f, 5.3f, .93f, .85f, 1.55f), new TreeBand(52f, 130f, 9.5f, .85f, 1.1f, 2f) },
                JourneyBiome.Mountain => new[] { new TreeBand(0f, 42f, 8f, .6f, .8f, 1.45f), new TreeBand(42f, 125f, 12f, .62f, 1f, 1.9f) },
                JourneyBiome.Coast => new[] { new TreeBand(0f, 45f, 11f, .35f, .85f, 1.4f), new TreeBand(45f, 115f, 14f, .45f, 1f, 1.7f) },
                _ => new[] { new TreeBand(0f, 46f, 12f, .3f, .85f, 1.45f), new TreeBand(46f, 125f, 14f, .5f, 1f, 1.8f) }
            };
            var trees = NewObject("Trees", parent);
            foreach (var band in bands)
            {
                for (float z = section.Start + band.Cell * .5f; z < section.End; z += band.Cell)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (float across = band.From + band.Cell * .5f; across < band.To; across += band.Cell)
                        {
                            float jz = z + random.Range(-.45f, .45f) * band.Cell;
                            float offset = side * (across + random.Range(-.45f, .45f) * band.Cell);
                            float roll = random.Range(0f, 1f);
                            float yaw = random.Range(0f, 360f);
                            float scale = random.Range(band.MinScale, band.MaxScale);
                            int pick = random.Range(0, 1 << 16);
                            if (jz < section.Start + 1f || jz > section.End - 1f) continue;
                            if (roll > band.Fill * GroveDensity(section, offset, jz)) continue;
                            if (!IsClear(section, offset, jz, 2.4f)) continue;
                            float height = Elevation(section, offset, jz, out _);
                            if (height < .8f) continue;
                            Vector3 at = _route.WorldPosition(section.Center(jz) + offset, height, jz);
                            var prefab = TreeFor(section, offset, jz, at, pick);
                            // Sink the trunk into the slope so no root ever floats above the ground.
                            float sink = .15f + Mathf.Min(1.6f, SlopeDrop(section, offset, jz, .9f * scale, height));
                            bool near = Mathf.Abs(offset) < 130f;
                            var tree = Prop(prefab, trees, at - Vector3.up * sink, yaw, scale, false, Mathf.Abs(offset) < 90f);
                            TrunkCollider(tree, near);
                        }
                    }
                }
            }

            // Large silhouettes behind the playable valley make the backdrop read as a landscape.
            GameObject[] backdrop = section.Biome switch
            {
                JourneyBiome.Mountain => mountain,
                JourneyBiome.Coast => coastal,
                JourneyBiome.Farmland => farmland,
                _ => woodland
            };
            for (float z = section.Start + 30; z < section.End - 22; z += random.Range(36f, 62f))
            {
                foreach (int side in new[] { -1, 1 })
                {
                    float x = side * random.Range(135f, 175f);
                    float scale = section.Biome == JourneyBiome.Mountain ? random.Range(3.2f, 7.2f) : random.Range(1.9f, 3.9f);
                    float height = Elevation(section, x, z, out _);
                    if (height < .8f) continue;
                    var at = _route.WorldPosition(section.Center(z) + x, height, z);
                    float sink = .45f + Mathf.Min(4f, SlopeDrop(section, x, z, 1.5f * scale, height));
                    Prop(Pick(backdrop, ref random), trees, at - Vector3.up * sink, random.Range(0f, 360f), scale, false, false);
                }
            }


            BuildUndergrowth(section, parent, ref random);
            BuildBoulders(section, parent, ref random);
        }

        private float GroveDensity(JourneyRoute.Section section, float offset, float z)
        {
            float x = section.Center(z) + offset;
            float noise = Mathf.PerlinNoise(_route.ReliefOffset * .5f + x * .028f, z * .026f);
            return section.Biome == JourneyBiome.Forest
                ? .62f + .45f * noise
                : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.28f, .62f, noise));
        }

        private GameObject TreeFor(JourneyRoute.Section section, float offset, float z, Vector3 at, int pick)
        {
            float x = section.Center(z) + offset;
            float mountainWeight = BiomeWeight(section, JourneyBiome.Mountain, x, z);
            float snowLine = 33f + 9f * Mathf.PerlinNoise(x * .02f, z * .02f);
            GameObject[] pool;
            if (mountainWeight > .5f && at.y > snowLine && snowTrees is { Length: > 0 }) pool = snowTrees;
            else if (section.Biome == JourneyBiome.Coast && at.y < 9f) pool = coastal;
            else if (section.Biome == JourneyBiome.Farmland && pick % 7 == 0) pool = farmlandTrees;
            else if (pick % 29 == 0 && deadTrees is { Length: > 0 }) pool = deadTrees;
            else pool = forestTrees is { Length: > 0 } ? forestTrees : woodland;
            if (pool == null || pool.Length == 0) pool = woodland;
            if (pool == null || pool.Length == 0) return null;
            return pool[(pick >> 3) % pool.Length];
        }

        // Fruit trees from the farmland set; the remaining entries there are buildings and carts.
        private GameObject[] _farmlandTrees;
        private GameObject[] farmlandTrees => _farmlandTrees ??= farmland is { Length: > 0 } ? new[] { farmland[0] } : woodland;

        private void BuildUndergrowth(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            var details = NewObject("Undergrowth", parent);
            bool forest = section.Biome == JourneyBiome.Forest;
            float cell = forest ? 4.2f : 5.6f;
            float reach = forest ? 36f : 58f;
            float fill = forest ? .6f : .32f;
            for (float z = section.Start + cell * .5f; z < section.End; z += cell)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    for (float across = cell * .5f; across < reach; across += cell)
                    {
                        float jz = z + random.Range(-.5f, .5f) * cell;
                        float offset = side * (across + random.Range(-.5f, .5f) * cell);
                        float roll = random.Range(0f, 1f);
                        int kind = random.Range(0, 100);
                        float yaw = random.Range(0f, 360f);
                        float scale = random.Range(.75f, 1.45f);
                        if (roll > fill || jz < section.Start + 1f || jz > section.End - 1f) continue;
                        if (!IsClear(section, offset, jz, .6f)) continue;
                        Vector3 at = Point(section, offset, jz);
                        if (at.y < .7f) continue;

                        GameObject[] pool = forest
                            ? kind < 55 ? undergrowth : kind < 82 ? forestFloor : flowers
                            : kind < 45 ? flowers : kind < 85 ? undergrowth : forestFloor;
                        if (section.Biome == JourneyBiome.Mountain && kind < 45) pool = forestFloor;
                        Prop(Pick(pool, ref random), details, at - Vector3.up * .22f, yaw, scale, false, false);
                    }
                }
            }

            // Flower meadows in open country, glowing mushroom rings in the woods.
            int patches = random.Range(3, 7);
            for (int i = 0; i < patches; i++)
            {
                float z = random.Range(section.Start + 20f, section.End - 20f);
                float offset = (random.Range(0, 2) * 2 - 1) * random.Range(12f, 40f);
                if (!IsClear(section, offset, z, 4f)) continue;
                if (forest)
                {
                    BuildMushroomRing(section, details, offset, z, ref random);
                    continue;
                }
                for (int f = 0; f < 14; f++)
                {
                    float o = offset + random.Range(-6f, 6f), fz = z + random.Range(-6f, 6f);
                    if (!IsClear(section, o, fz, .4f)) continue;
                    Prop(Pick(flowers, ref random), details, Point(section, o, fz) - Vector3.up * .12f, random.Range(0f, 360f),
                        random.Range(.9f, 1.5f), false, false);
                }
                AddMotes(details, Point(section, offset, z) + Vector3.up * 1.4f, MoteKind.Butterflies, ref random);
            }
        }

        private void BuildMushroomRing(JourneyRoute.Section section, Transform parent, float offset, float z,
            ref JourneyRandom random)
        {
            int count = random.Range(6, 11);
            float radius = random.Range(2.2f, 3.6f);
            Color tone = random.Range(0, 2) == 0 ? new Color(.35f, .9f, 1f) : new Color(.85f, .45f, 1f);
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count + random.Range(-.2f, .2f);
                var at = Point(section, offset + Mathf.Cos(angle) * radius, z + Mathf.Sin(angle) * radius);
                GlowMushroom(parent, at, random.Range(.35f, .7f), tone);
            }
            AddMotes(parent, Point(section, offset, z) + Vector3.up * 1.2f, MoteKind.Spores, ref random);
        }

        private void GlowMushroom(Transform parent, Vector3 at, float size, Color tone)
        {
            var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stem.name = "Glow mushroom";
            Discard(stem.GetComponent<Collider>());
            stem.transform.SetParent(parent, false);
            stem.transform.SetPositionAndRotation(at + Vector3.up * size * .45f, Quaternion.identity);
            stem.transform.localScale = new Vector3(size * .28f, size * .45f, size * .28f);
            stem.GetComponent<Renderer>().sharedMaterial = Paint(new Color32(226, 218, 196, 255));
            stem.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cap.name = "Glow cap";
            Discard(cap.GetComponent<Collider>());
            cap.transform.SetParent(stem.transform.parent, false);
            cap.transform.SetPositionAndRotation(at + Vector3.up * size * .92f, Quaternion.identity);
            cap.transform.localScale = new Vector3(size, size * .45f, size);
            cap.GetComponent<Renderer>().sharedMaterial = Glow(tone, 1.8f);
            cap.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private void BuildBoulders(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            int count = section.Biome switch
            {
                JourneyBiome.Mountain => random.Range(26, 40),
                JourneyBiome.Coast => random.Range(14, 22),
                JourneyBiome.Forest => random.Range(10, 18),
                _ => random.Range(6, 12)
            };
            var rocks = NewObject("Boulders", parent);
            for (int i = 0; i < count; i++)
            {
                float z = random.Range(section.Start + 10f, section.End - 10f);
                float offset = (random.Range(0, 2) * 2 - 1) * random.Range(9f, 120f);
                float scale = random.Range(1f, section.Biome == JourneyBiome.Mountain ? 2.2f : 1.7f);
                float yaw = random.Range(0f, 360f);
                var prefab = Pick(bigRocks, ref random) ?? rock;
                if (!IsClear(section, offset, z, 2.5f + scale)) continue;
                float height = Elevation(section, offset, z, out _);
                if (height < .5f) continue;
                var at = _route.WorldPosition(section.Center(z) + offset, height, z);
                float sink = .35f * scale + Mathf.Min(2f, SlopeDrop(section, offset, z, scale, height));
                Prop(prefab, rocks, at - Vector3.up * sink, yaw, scale, Mathf.Abs(offset) < 45f, Mathf.Abs(offset) < 90f);
            }
        }

        private void BuildLake(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            if (!section.HasLake) return;
            float level = _lakeLevels[section.Index];
            var lake = NewObject("Lake", parent);
            BuildLakeWater(section, lake, level);
            // Two crossed boxes inside the shoreline form an octagon of deep water; the banks stay safe to walk.
            float inner = section.LakeRadius * 1.12f;
            var heading = RoadRotation(section, section.LakeZ);
            foreach (float turn in new[] { 0f, 45f })
            {
                var volume = NewObject("Lake hazard", lake);
                volume.SetPositionAndRotation(LakePoint(section, 0f, 0f, level - 3.3f), heading * Quaternion.Euler(0f, turn, 0f));
                var box = volume.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(inner, 6f, inner);
                volume.gameObject.AddComponent<JourneyHazard>();
            }

            // Reeds on the banks, lily pads on the water, a rowboat and a short jetty.
            for (int i = 0; i < 26; i++)
            {
                float angle = random.Range(0f, Mathf.PI * 2f);
                float radius = LakeRadius(section, angle) + random.Range(-.6f, 2.2f);
                var at = LakePoint(section, Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, level - .2f);
                Prop(Pick(reeds, ref random), lake, at, random.Range(0f, 360f), random.Range(.8f, 1.5f), false, false);
            }
            for (int i = 0; i < 10; i++)
            {
                float angle = random.Range(0f, Mathf.PI * 2f);
                float radius = LakeRadius(section, angle) * random.Range(.25f, .8f);
                var at = LakePoint(section, Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, level + .16f);
                Prop(Pick(lilypads, ref random), lake, at, random.Range(0f, 360f), random.Range(.9f, 1.6f), false, false);
            }

            float dockAngle = section.LakeOffset > 0f ? Mathf.PI : 0f;
            float dockRadius = LakeRadius(section, dockAngle);
            var wood = Paint(new Color32(139, 104, 73, 255));
            Vector3 shore = LakePoint(section, Mathf.Cos(dockAngle) * (dockRadius + 3f), 0f, level + .55f);
            Vector3 tip = LakePoint(section, Mathf.Cos(dockAngle) * (dockRadius - 6f), 0f, level + .55f);
            Quaternion along = Quaternion.LookRotation(tip - shore);
            for (int i = 0; i < 8; i++)
            {
                var plank = Vector3.Lerp(shore, tip, (i + .5f) / 8f);
                Cube("Jetty plank", lake, plank, new Vector3(2.2f, .16f, 1.15f), wood, along);
                if (i % 3 == 0)
                    foreach (int side in new[] { -1, 1 })
                        Cube("Jetty post", lake, plank + along * new Vector3(side * 1.05f, -.8f, 0f),
                            new Vector3(.22f, 1.9f, .22f), wood, along);
            }
            Prop(rowboat, lake, tip + along * new Vector3(2.2f, -.5f, 1.2f), along.eulerAngles.y + 70f, 1f, false);
            Prop(bench, lake, shore + along * new Vector3(0f, -.5f, -2.5f), along.eulerAngles.y, 1f);

            var center = LakePoint(section, 0f, 0f, level + 1.3f);
            AddMotes(lake, center, MoteKind.Fireflies, ref random);
            AddMotes(lake, center + Vector3.right * 4f, MoteKind.Butterflies, ref random);
        }

        private Vector3 LakePoint(JourneyRoute.Section section, float lx, float lz, float height)
        {
            float z = section.LakeZ + lz;
            return _route.WorldPosition(section.Center(z) + section.LakeOffset + lx, height, z);
        }

        private void BuildHamlet(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            if (hamlet == null || hamlet.Length == 0) return;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float z = random.Range(section.Start + 60f, section.End - 60f);
                int side = random.Range(0, 2) * 2 - 1;
                float offset = side * random.Range(30f, 44f);
                if (!IsClear(section, offset, z, 18f)) continue;

                var village = NewObject("Hamlet", parent);
                float yaw = RoadRotation(section, z).eulerAngles.y + (side > 0 ? -90f : 90f);
                int houses = random.Range(3, 6);
                for (int i = 0; i < houses; i++)
                {
                    float angle = (i - (houses - 1) * .5f) * .55f;
                    float hx = offset + side * (Mathf.Cos(angle) * 9f - 4f);
                    float hz = z + Mathf.Sin(angle) * 15f;
                    // Every door opens onto the well in the middle of the hamlet.
                    var home = Point(section, hx, hz);
                    float face = Quaternion.LookRotation(Flat(Point(section, offset - side * 4f, z) - home)).eulerAngles.y;
                    var house = Prop(Pick(hamlet, ref random), village, home, face, 1f);
                    if (house) Settle(section, house, .15f);
                }
                var wellProp = Prop(well, village, Point(section, offset - side * 4f, z), random.Range(0f, 360f), 1f);
                if (wellProp) Settle(section, wellProp, .1f);
                for (int i = 0; i < 9; i++)
                {
                    float o = offset - side * random.Range(1f, 9f), cz = z + random.Range(-11f, 11f);
                    if (!IsClear(section, o, cz, .5f)) continue;
                    var item = Prop(Pick(clutter, ref random), village, Point(section, o, cz), random.Range(0f, 360f), 1f);
                    if (item) Settle(section, item, .05f);
                }
                Prop(lampPost, village, Point(section, offset - side * 10f, z - 6f), yaw, 1f);
                _clearings.Add(new Vector3(offset, z, 20f));
                AddMotes(village, Point(section, offset, z) + Vector3.up * 1.5f, MoteKind.Butterflies, ref random);
                return;
            }
        }

        // A windmill on a ridge, a watch tower over the valley: something on the skyline to drive towards.
        private void BuildLandmarks(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            if (landmarks is not { Length: > 0 }) return;
            int wanted = random.Range(1, 3);
            for (int attempt = 0, placed = 0; attempt < 10 && placed < wanted; attempt++)
            {
                float z = random.Range(section.Start + 60f, section.End - 60f);
                float offset = (random.Range(0, 2) * 2 - 1) * random.Range(38f, 120f);
                var prefab = Pick(landmarks, ref random);
                if (!prefab || !IsClear(section, offset, z, 16f)) continue;
                float height = Elevation(section, offset, z, out _);
                // Buildings need fairly level ground or they end up half buried on one side.
                if (height < 1.5f || SlopeDrop(section, offset, z, 6f, height) > 1.6f) continue;
                var at = Point(section, offset, z);
                float face = Quaternion.LookRotation(Flat(Point(section, 0f, z) - at)).eulerAngles.y;
                var landmark = Prop(prefab, parent, at, face, random.Range(1f, 1.35f));
                if (!landmark) continue;
                Settle(section, landmark, .2f);
                BoxCollider(landmark, .9f);
                _clearings.Add(new Vector3(offset, z, 13f));
                placed++;
            }
        }

        // Circles of tall stones that glow faintly; nobody remembers who raised them.
        private void BuildStandingStones(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float z = random.Range(section.Start + 50f, section.End - 50f);
                float offset = (random.Range(0, 2) * 2 - 1) * random.Range(26f, 60f);
                if (!IsClear(section, offset, z, 11f)) continue;
                var circle = NewObject("Standing stones", parent);
                var stone = Paint(new Color32(128, 126, 121, 255));
                var rune = Glow(new Color(.45f, .85f, 1f), 2.2f);
                int count = random.Range(6, 10);
                float radius = random.Range(5.5f, 8f);
                for (int i = 0; i < count; i++)
                {
                    float angle = i * Mathf.PI * 2f / count;
                    var foot = Point(section, offset + Mathf.Cos(angle) * radius, z + Mathf.Sin(angle) * radius);
                    float height = random.Range(2.6f, 4.6f);
                    var tilt = Quaternion.Euler(random.Range(-6f, 6f), -angle * Mathf.Rad2Deg, random.Range(-6f, 6f));
                    Cube("Standing stone", circle, foot + Vector3.up * (height * .5f - .3f),
                        new Vector3(1.1f, height, .7f), stone, tilt);
                    Cube("Rune", circle, foot + Vector3.up * (height * .62f) + tilt * new Vector3(0, 0, -.37f),
                        new Vector3(.32f, .5f, .04f), rune, tilt, false);
                }
                var idol = Prop(statue, circle, Point(section, offset, z), random.Range(0f, 360f), .9f);
                if (idol) Settle(section, idol, .1f);
                AddMotes(circle, Point(section, offset, z) + Vector3.up * 2f, MoteKind.Wisps, ref random);
                _clearings.Add(new Vector3(offset, z, radius + 3f));
                return;
            }
        }

        private void BuildSky(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            var sky = NewObject("Sky", parent);
            if (!_cloudMaterial) _cloudMaterial = Glow(new Color(.97f, .98f, 1f), .32f);
            int cloudCount = random.Range(3, 6);
            for (int i = 0; i < cloudCount; i++)
            {
                float z = random.Range(section.Start, section.End);
                // Clouds float high above the valley and away from the road so they never read as flying rocks.
                float offset = (random.Range(0, 2) * 2 - 1) * random.Range(90f, 320f);
                var at = _route.WorldPosition(section.Center(z) + offset, random.Range(120f, 170f), z);
                var cloud = Prop(Pick(clouds, ref random), sky, at, random.Range(0f, 360f), random.Range(6f, 11f), false, false);
                if (!cloud) continue;
                foreach (var renderer in cloud.GetComponentsInChildren<Renderer>())
                {
                    var materials = renderer.sharedMaterials;
                    for (int m = 0; m < materials.Length; m++) materials[m] = _cloudMaterial;
                    renderer.sharedMaterials = materials;
                    renderer.receiveShadows = false;
                }
                cloud.AddComponent<JourneyDrift>().Configure(random.Range(1f, 3f), random.Range(18f, 34f),
                    random.Range(-.6f, .6f), random.Range(0f, 6.3f), random.Range(6f, 16f));
            }
        }

        // A grassy disc on a rocky cone, with a few trees and sometimes a waterfall spilling off the rim.
        private Transform BuildFloatingIsland(Transform parent, Vector3 top, float radius, float depth,
            JourneyRoute.Section section, ref JourneyRandom random, bool decorative)
        {
            var island = NewObject("Floating island", parent);
            island.position = top;
            const int segments = 16;
            float[] rings = { 0f, .45f, .8f, 1f };
            float[] under = { .94f, .78f, .55f, .3f, .1f };
            var jag = new float[segments];
            for (int i = 0; i < segments; i++) jag[i] = random.Range(.86f, 1.12f);

            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            Color32 grass = MeadowColors[(int)section.Biome];
            if (section.Biome == JourneyBiome.Mountain) grass = MeadowColors[(int)JourneyBiome.Forest];
            Color32 earth = new(120, 92, 66, 255), stone = new(112, 106, 101, 255);

            int Ring(float scale, float height, Color32 color, float roughness, ref JourneyRandom rng)
            {
                int start = vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    float r = radius * scale * jag[i];
                    vertices.Add(new Vector3(Mathf.Cos(angle) * r, height + rng.Range(-roughness, roughness), Mathf.Sin(angle) * r));
                    colors.Add(color);
                }
                return start;
            }

            void Stitch(int inner, int outer, bool down)
            {
                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    if (down)
                        AddQuad(triangles, outer + i, outer + next, inner + i, inner + next);
                    else
                        AddQuad(triangles, inner + i, inner + next, outer + i, outer + next);
                }
            }

            vertices.Add(new Vector3(0f, .35f, 0f));
            colors.Add(grass);
            int previous = -1;
            for (int r = 1; r < rings.Length; r++)
            {
                int ring = Ring(rings[r], r == rings.Length - 1 ? -.15f : .2f, grass, .12f, ref random);
                if (previous < 0)
                    for (int i = 0; i < segments; i++)
                    {
                        triangles.Add(0);
                        triangles.Add(ring + (i + 1) % segments);
                        triangles.Add(ring + i);
                    }
                else Stitch(previous, ring, false);
                previous = ring;
            }
            for (int u = 0; u < under.Length; u++)
            {
                float t = (u + 1f) / (under.Length + 1f);
                int ring = Ring(under[u], -depth * t * t * 1.15f - .6f, u == 0 ? earth : stone, .4f + u * .2f, ref random);
                Stitch(ring, previous, true);
                previous = ring;
            }
            int tip = vertices.Count;
            vertices.Add(new Vector3(random.Range(-1f, 1f), -depth * 1.25f, random.Range(-1f, 1f)));
            colors.Add(new Color32(86, 82, 80, 255));
            for (int i = 0; i < segments; i++)
            {
                triangles.Add(tip);
                triangles.Add(previous + i);
                triangles.Add(previous + (i + 1) % segments);
            }

            var mesh = new Mesh { name = "Floating island" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _generatedAssets.Add(mesh);
            var body = NewObject("Island rock", island).gameObject;
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            body.AddComponent<MeshRenderer>().sharedMaterial = terrainMaterial;
            if (!decorative) body.AddComponent<MeshCollider>().sharedMesh = mesh;

            int treeCount = Mathf.RoundToInt(radius * (decorative ? .45f : .3f));
            for (int i = 0; i < treeCount; i++)
            {
                float angle = random.Range(0f, Mathf.PI * 2f);
                float r = radius * random.Range(.15f, .7f);
                var at = top + new Vector3(Mathf.Cos(angle) * r, .1f, Mathf.Sin(angle) * r);
                Prop(Pick(forestTrees is { Length: > 0 } ? forestTrees : woodland, ref random), island, at,
                    random.Range(0f, 360f), random.Range(.7f, 1.2f), !decorative);
            }
            for (int i = 0; i < radius * 1.2f; i++)
            {
                float angle = random.Range(0f, Mathf.PI * 2f);
                float r = radius * random.Range(.1f, .8f);
                Prop(Pick(i % 2 == 0 ? flowers : undergrowth, ref random), island,
                    top + new Vector3(Mathf.Cos(angle) * r, .2f, Mathf.Sin(angle) * r), random.Range(0f, 360f), 1f, false, false);
            }

            if (random.Range(0, 100) < 65)
                BuildWaterfall(island, top, radius * .93f, random.Range(0f, Mathf.PI * 2f), depth * random.Range(1.6f, 2.4f));
            return island;
        }

        // A ribbon of water pouring off a rim and fading into mist.
        private void BuildWaterfall(Transform parent, Vector3 top, float radius, float angle, float drop)
        {
            var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var side = Vector3.Cross(Vector3.up, direction);
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            const int steps = 12;
            Color32 water = new(118, 196, 222, 255), mist = new(232, 244, 248, 255);
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector3 center = direction * (radius + .4f + t * t * 2.2f) + Vector3.down * (drop * t - .05f);
                float width = Mathf.Lerp(1.6f, 3.4f, t);
                vertices.Add(center - side * width * .5f);
                vertices.Add(center + side * width * .5f);
                Color32 color = Color32.Lerp(water, mist, t * t);
                colors.Add(color);
                colors.Add(color);
                if (i == 0) continue;
                int a = (i - 1) * 2;
                AddQuad(triangles, a, a + 2, a + 1, a + 3);
                AddQuad(triangles, a + 1, a + 3, a, a + 2);
            }
            var mesh = new Mesh { name = "Waterfall" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            _generatedAssets.Add(mesh);
            var fall = NewObject("Waterfall", parent);
            fall.position = top;
            fall.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = fall.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = terrainMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void AddMotes(Transform parent, Vector3 position, MoteKind kind, ref JourneyRandom random)
        {
            var swarm = NewObject(kind.ToString(), parent);
            swarm.position = position;
            Color color = kind switch
            {
                MoteKind.Fireflies => new Color(1f, .9f, .45f),
                MoteKind.Spores => random.Range(0, 2) == 0 ? new Color(.5f, 1f, .95f) : new Color(1f, .6f, .95f),
                MoteKind.Wisps => new Color(.55f, .8f, 1f),
                _ => random.Range(0, 3) switch
                {
                    0 => new Color(1f, .62f, .25f),
                    1 => new Color(.95f, .95f, 1f),
                    _ => new Color(.45f, .7f, 1f)
                }
            };
            var material = kind == MoteKind.Butterflies ? Paint(color) : Glow(color, kind == MoteKind.Fireflies ? 3.2f : 2.4f);
            if (kind == MoteKind.Butterflies && material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
            var motes = swarm.gameObject.AddComponent<JourneyMotes>();
            switch (kind)
            {
                case MoteKind.Fireflies:
                    motes.Configure(random.Range(14, 24), new Vector3(9f, 1.6f, 9f), .07f, .35f, false, material, random.Next());
                    break;
                case MoteKind.Butterflies:
                    motes.Configure(random.Range(5, 10), new Vector3(6f, 1.1f, 6f), .17f, .45f, true, material, random.Next());
                    break;
                case MoteKind.Spores:
                    motes.Configure(random.Range(16, 26), new Vector3(5f, 2.4f, 5f), .05f, .18f, false, material, random.Next());
                    break;
                default:
                    motes.Configure(random.Range(6, 11), new Vector3(7f, 2.5f, 7f), .13f, .22f, false, material, random.Next());
                    break;
            }
        }

        private void AddAmbientLife(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            bool forest = section.Biome == JourneyBiome.Forest;
            int swarms = forest ? random.Range(7, 11) : random.Range(3, 6);
            for (int i = 0; i < swarms; i++)
            {
                float z = random.Range(section.Start + 15f, section.End - 15f);
                float offset = (random.Range(0, 2) * 2 - 1) * random.Range(8f, 30f);
                var at = Point(section, offset, z) + Vector3.up * random.Range(1.2f, 2.4f);
                if (at.y < 1f) continue;
                AddMotes(parent, at, forest ? MoteKind.Fireflies : MoteKind.Butterflies, ref random);
            }
        }
    }
}
