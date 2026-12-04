using DwarfSimulator.Car;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Lobby
{
    public sealed partial class ProceduralJourney
    {
        private static readonly string[] Epitaphs =
        {
            "HE TOOK THE SHORTCUT", "SHE BRAKED ON THE BRIDGE", "ONLY STARTED ONE RELAY", "\"I KNOW A FASTER WAY\"",
            "TRUSTED THE SIGN", "DROVE, DID NOT STEER", "WAITED FOR NOBODY", "FORGOT THE WINCH", "HERE LIES THE BACK SEAT"
        };

        private void BuildFork(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            if (!section.HasFork) return;
            var fork = NewObject("Fork - " + section.Fork, parent);
            int side = section.ForkSide;
            float signZ = section.ForkStart - 8f;
            float yaw = RoadRotation(section, signZ).eulerAngles.y;
            string shortcut = section.Fork switch
            {
                ForkKind.RopeShortcut => "ROPE BRIDGE !!!",
                ForkKind.CliffLedge => "CLIFF LEDGE !!",
                _ => "LOG TRAIL !"
            };
            // Positive offsets are to the right: the safe road swings towards the bulge side.
            string text = side > 0 ? $"<  {shortcut}      SAFE ROAD  >" : $"<  SAFE ROAD      {shortcut}  >";
            // A gantry across the road, so drivers read it head on before choosing.
            Sign(text, fork, Point(section, 0f, signZ), yaw, Mathf.Max(14f, RoadHalfWidth(section, signZ) * 2f + 3f));

            float halfWidth = ForkHalfWidth(section.Fork);
            switch (section.Fork)
            {
                case ForkKind.RopeShortcut:
                {
                    float mid = section.ForkMiddle;
                    var a = Point(section, section.ForkOffset(mid - 17.5f), mid - 17.5f);
                    var b = Point(section, section.ForkOffset(mid + 17.5f), mid + 17.5f);
                    BuildFragileBridge(fork, a, b, 4.6f, 1.3f, .2f, true, ref random);
                    float warnZ = mid - 45f;
                    SmallSign(fork, Point(section, section.ForkOffset(warnZ) - side * (halfWidth + 1.5f), warnZ),
                        TrailRotation(section, section.ForkOffset, warnZ).eulerAngles.y, "KEEP SPEED", new Color32(214, 74, 58, 255));
                    AddMotes(fork, Vector3.Lerp(a, b, .5f) + Vector3.down * 9f, MoteKind.Wisps, ref random);
                    Prop(gravestone, fork, Point(section, section.ForkOffset(mid - 21f) - side * (halfWidth + 3f), mid - 21f),
                        yaw + 180f, 1f);
                    // Recovery at the bottom of the chasm, which spans from the far bank to the safe road.
                    float limit = Mathf.Abs(section.ForkBulge) - 19f;
                    float across = section.ForkOffset(mid) + side * (limit - 60f) * .5f;
                    ChasmHazard(fork, Point(section, across, mid), RoadRotation(section, mid), limit + 66f, 40f,
                        MainRoadHeight(section, mid) - ChasmDepth + 2.5f);
                    break;
                }
                case ForkKind.LogTrail:
                {
                    var bark = Paint(new Color32(98, 70, 48, 255));
                    var mud = Paint(new Color32(74, 60, 42, 255));
                    int obstacle = 0;
                    for (float z = section.ForkStart + 32f; z < section.ForkEnd - 30f; z += random.Range(15f, 24f))
                    {
                        float path = section.ForkOffset(z);
                        if (Mathf.Abs(path) < RoadHalfWidth(section, z) + halfWidth + 6f) continue;
                        var heading = TrailRotation(section, section.ForkOffset, z);
                        var at = Point(section, path, z);
                        switch (obstacle++ % 3)
                        {
                            case 0:
                                Cube("Fallen log", fork, at + Vector3.up * .15f, new Vector3(halfWidth * 2f + 1.6f, .3f, .55f),
                                    bark, heading * Quaternion.Euler(0f, random.Range(-12f, 12f), 0f));
                                break;
                            case 1:
                                var puddle = Cube("Mud puddle", fork, at + Vector3.up * .03f,
                                    new Vector3(halfWidth * 1.7f, .05f, random.Range(4f, 7f)), mud, heading, false);
                                var zone = NewObject("Mud drag", fork);
                                zone.SetPositionAndRotation(at + Vector3.up * .8f, heading);
                                var box = zone.gameObject.AddComponent<BoxCollider>();
                                box.isTrigger = true;
                                box.size = new Vector3(halfWidth * 1.7f, 1.6f, puddle.transform.localScale.z);
                                zone.gameObject.AddComponent<CarHazardZone>().Configure(.85f, 0f, 0f);
                                break;
                            default:
                                for (int r = 0; r < 3; r++)
                                {
                                    float across = (r - 1) * halfWidth * .7f + random.Range(-.3f, .3f);
                                    Prop(Pick(forestFloor, ref random), fork, Point(section, path + across, z + random.Range(-1.5f, 1.5f)),
                                        random.Range(0f, 360f), random.Range(.8f, 1.2f), false);
                                }
                                break;
                        }
                    }
                    // A lantern-lit arch marks the entrance of the trail.
                    float archZ = section.ForkStart + section.ForkLength * .28f;
                    BuildLanternArch(fork, section, section.ForkOffset, archZ, halfWidth + 1.2f);
                    for (int i = 0; i < 3; i++)
                    {
                        float z = section.ForkStart + section.ForkLength * (.3f + i * .2f);
                        AddMotes(fork, Point(section, section.ForkOffset(z), z) + Vector3.up * 2f, MoteKind.Fireflies, ref random);
                    }
                    break;
                }
                case ForkKind.CliffLedge:
                {
                    float warnZ = section.ForkStart + section.ForkLength * .14f;
                    SmallSign(fork, Point(section, section.ForkOffset(warnZ) - side * (halfWidth + 1.4f), warnZ),
                        TrailRotation(section, section.ForkOffset, warnZ).eulerAngles.y, "NO RAILS. GOOD LUCK.",
                        new Color32(222, 168, 62, 255));
                    var post = Paint(new Color32(126, 94, 66, 255));
                    for (float z = section.ForkStart + section.ForkLength * .32f; z < section.ForkStart + section.ForkLength * .68f; z += 9f)
                    {
                        foreach (int edge in new[] { -1, 1 })
                        {
                            if (random.Range(0, 3) == 0) continue;
                            var at = Point(section, section.ForkOffset(z) + edge * (halfWidth + .25f), z);
                            Cube("Leaning marker", fork, at + Vector3.up * .45f, new Vector3(.14f, .9f, .14f), post,
                                Quaternion.Euler(random.Range(-18f, 18f), random.Range(0f, 360f), edge * random.Range(5f, 25f)), false);
                        }
                    }
                    // Both sides of the ledge fall away: recovery volumes follow it down the canyon.
                    for (float z = section.ForkStart + section.ForkLength * .14f; z < section.ForkStart + section.ForkLength * .86f; z += 10f)
                        ChasmHazard(fork, Point(section, section.ForkOffset(z), z), TrailRotation(section, section.ForkOffset, z),
                            halfWidth * 2f + 52f, 12f, ForkHeight(section, z) - ChasmDepth - 3f + 2.5f);
                    float mid = section.ForkMiddle;
                    var canyon = Point(section, section.ForkOffset(mid) - side * (halfWidth + 13f), mid);
                    AddMotes(fork, canyon + Vector3.up * 2f, MoteKind.Wisps, ref random);
                    break;
                }
            }
        }

        private void BuildLanternArch(Transform parent, JourneyRoute.Section section, System.Func<float, float> offsetAt,
            float z, float halfSpan)
        {
            var wood = Paint(new Color32(104, 76, 52, 255));
            var heading = TrailRotation(section, offsetAt, z);
            var center = Point(section, offsetAt(z), z);
            foreach (int side in new[] { -1, 1 })
            {
                Cube("Arch post", parent, center + heading * new Vector3(side * halfSpan, 2.2f, 0f),
                    new Vector3(.4f, 4.4f, .4f), wood, heading);
                Cube("Lantern", parent, center + heading * new Vector3(side * (halfSpan - .7f), 3.4f, 0f),
                    new Vector3(.35f, .45f, .35f), Glow(new Color(1f, .74f, .36f), 2.8f), heading, false);
            }
            Cube("Arch beam", parent, center + heading * new Vector3(0f, 4.5f, 0f),
                new Vector3(halfSpan * 2f + 1f, .45f, .5f), wood, heading);
        }

        private void BuildSpur(JourneyRoute.Section section, Spur spur, Transform parent, ref JourneyRandom random)
        {
            var root = NewObject("Side trail - " + spur.Kind, parent);
            int side = spur.Side;
            float signZ = spur.StartZ - 7f;
            string label = spur.Kind switch
            {
                SpurKind.Nothing => "TREASURE  >",
                SpurKind.Treasure => "NOTHING HERE",
                SpurKind.BrokenBridge => "SHORTCUT (TRUST ME)",
                SpurKind.Lookout => "BEST VIEW IN TOWN",
                SpurKind.SkyIsland => "SKY GARDEN",
                _ => "QUIET HILL"
            };
            SmallSign(root, Point(section, side * (RoadHalfWidth(section, signZ) + 1.8f), signZ),
                RoadRotation(section, signZ).eulerAngles.y, label, new Color32(144, 106, 70, 255));

            bool forest = section.Biome == JourneyBiome.Forest;
            var post = Paint(new Color32(122, 92, 64, 255));
            int marker = 0;
            for (float z = spur.StartZ + 14f; z < spur.EndZ - 5f; z += 8.5f, marker++)
            {
                float path = spur.Offset(z);
                if (Mathf.Abs(path) < RoadHalfWidth(section, z) + 5f) continue;
                int edge = marker % 2 == 0 ? -1 : 1;
                var at = Point(section, path + edge * (Spur.HalfWidth + .9f), z);
                if (forest) GlowMushroom(root, at, random.Range(.4f, .65f), new Color(.4f, .95f, 1f));
                else Cube("Trail post", root, at + Vector3.up * .4f, new Vector3(.16f, .8f, .16f), post,
                    Quaternion.Euler(0f, random.Range(0f, 360f), random.Range(-6f, 6f)), false);
            }

            Vector2 feature = spur.Feature;
            Vector3 spot = Point(section, feature.x, feature.y);
            Vector3 end = Point(section, spur.Reach, spur.EndZ);
            float facing = Quaternion.LookRotation(Flat(spot - end)).eulerAngles.y;
            switch (spur.Kind)
            {
                case SpurKind.Nothing:
                    for (int i = 0; i < 7; i++)
                    {
                        float angle = (i - 3) * .32f;
                        var at = spot + Quaternion.Euler(0f, facing, 0f) * new Vector3(Mathf.Sin(angle) * 6f, 0f, Mathf.Cos(angle) * 5f);
                        Prop(Pick(undergrowth, ref random), root, at, random.Range(0f, 360f), random.Range(1.6f, 2.4f));
                    }
                    SmallSign(root, spot, facing, "DEAD END. YOU FELL FOR IT.", new Color32(201, 92, 70, 255));
                    Prop(bench, root, spot + Quaternion.Euler(0f, facing, 0f) * new Vector3(2.6f, 0f, -1.2f), facing + 180f, 1f);
                    Prop(Pick(flowers, ref random), root, spot + Quaternion.Euler(0f, facing, 0f) * new Vector3(-1.6f, 0f, -.6f),
                        0f, 1.8f, false);
                    break;
                case SpurKind.Treasure:
                    BuildTreasure(section, root, spot, facing, 0, ref random);
                    for (int i = 0; i < 12; i++)
                    {
                        float angle = i * Mathf.PI / 6f;
                        Prop(Pick(flowers, ref random), root, spot + new Vector3(Mathf.Cos(angle) * 4.5f, 0f, Mathf.Sin(angle) * 4.5f),
                            random.Range(0f, 360f), 1.3f, false, false);
                    }
                    break;
                case SpurKind.Lookout:
                {
                    var turn = Quaternion.Euler(0f, facing, 0f);
                    Prop(bench, root, spot + turn * new Vector3(-1.6f, 0f, 2f), facing, 1f);
                    Prop(bench, root, spot + turn * new Vector3(1.6f, 0f, 2f), facing, 1f);
                    var brass = Paint(new Color32(186, 146, 74, 255));
                    Cube("Telescope stand", root, spot + turn * new Vector3(0f, .6f, 3.4f), new Vector3(.18f, 1.2f, .18f), brass, turn);
                    Cube("Telescope", root, spot + turn * new Vector3(0f, 1.3f, 3.6f), new Vector3(.24f, .24f, 1.1f), brass,
                        turn * Quaternion.Euler(-12f, 0f, 0f));
                    Prop(Pick(banners, ref random), root, spot + turn * new Vector3(-3.5f, 0f, -1f), facing, 1f);
                    Prop(Pick(banners, ref random), root, spot + turn * new Vector3(3.5f, 0f, -1f), facing, 1f);
                    Prop(statue, root, spot + turn * new Vector3(0f, 0f, -3f), facing + 180f, .8f);
                    AddMotes(root, spot + Vector3.up * 2f, MoteKind.Butterflies, ref random);
                    break;
                }
                case SpurKind.Graveyard:
                {
                    var turn = Quaternion.Euler(0f, facing, 0f);
                    int stones = random.Range(5, 9);
                    for (int i = 0; i < stones; i++)
                    {
                        var at = spot + turn * new Vector3((i % 4 - 1.5f) * 2.4f, 0f, (i / 4) * 3f - 1f);
                        Prop(gravestone, root, at, facing + 180f + random.Range(-8f, 8f), random.Range(.9f, 1.1f));
                        if (i % 2 == 0)
                            RoadText(Epitaphs[random.Range(0, Epitaphs.Length)], root,
                                at + Vector3.up * 1.45f - turn * Vector3.forward * .35f, facing, 2.4f, .34f,
                                new Color32(230, 230, 240, 255));
                    }
                    Prop(Pick(deadTrees, ref random), root, spot + turn * new Vector3(-6f, 0f, 3f), random.Range(0f, 360f), 1.2f);
                    AddMotes(root, spot + Vector3.up * 1.5f, MoteKind.Wisps, ref random);
                    break;
                }
                case SpurKind.BrokenBridge:
                {
                    var lip = Point(section, spur.Reach + side * 1.5f, spur.EndZ - 2f);
                    var far = lip + Flat(spot - lip).normalized * 42f;
                    far.y = lip.y;
                    BuildFragileBridge(root, lip, far, 3.8f, 1.1f, .3f, true, ref random, 9);
                    ChasmHazard(root, spot, Quaternion.identity, 44f, 44f, SpurHeight(section, spur, spur.EndZ) - ChasmDepth + 2.5f);
                    FillPit(section, root, spot, SpurHeight(section, spur, spur.EndZ) - ChasmDepth, true, ref random);
                    SmallSign(root, end + Quaternion.Euler(0f, facing, 0f) * new Vector3(-3.2f, 0f, -2f), facing,
                        "BRIDGE OUT (MOSTLY)", new Color32(214, 74, 58, 255));
                    AddMotes(root, spot + Vector3.down * 3f, MoteKind.Wisps, ref random);
                    break;
                }
                case SpurKind.SkyIsland:
                {
                    var lip = Point(section, spur.Reach + side * 1.2f, spur.EndZ - 2f);
                    var top = new Vector3(spot.x, lip.y + .2f, spot.z);
                    var island = BuildFloatingIsland(root, top, 8.5f, 13f, section, ref random, false);
                    var edge = top - Flat(top - lip).normalized * 7f;
                    edge.y = top.y + .05f;
                    BuildFragileBridge(root, lip, edge, 3.6f, 1.1f, .22f, true, ref random);
                    ChasmHazard(root, spot, Quaternion.identity, 44f, 44f, SpurHeight(section, spur, spur.EndZ) - ChasmDepth + 2.5f);
                    FillPit(section, root, spot, SpurHeight(section, spur, spur.EndZ) - ChasmDepth, false, ref random);
                    BuildTreasure(section, island, top + Flat(top - lip).normalized * 2f, facing, 1, ref random);
                    AddMotes(island, top + Vector3.up * 2f, MoteKind.Wisps, ref random);
                    break;
                }
            }
        }

        // The bottom of a pit: a green pool fed by a trickle, reeds, and whatever fell in before you.
        private void FillPit(JourneyRoute.Section section, Transform parent, Vector3 spot, float floor, bool bridgeDebris,
            ref JourneyRandom random)
        {
            var bottom = new Vector3(spot.x, floor + .9f, spot.z);
            Pond(parent, bottom, 7.5f, 1.6f, ref random);
            for (int i = 0; i < 10; i++)
            {
                float angle = random.Range(0f, Mathf.PI * 2f);
                var at = bottom + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * random.Range(7f, 9f);
                at.y = GroundHeight(section, at) - .1f;
                Prop(Pick(reeds, ref random), parent, at, random.Range(0f, 360f), random.Range(.9f, 1.4f), false, false);
            }
            var wood = Paint(new Color32(128, 94, 64, 255));
            int debris = bridgeDebris ? 9 : 3;
            for (int i = 0; i < debris; i++)
            {
                float angle = random.Range(0f, Mathf.PI * 2f);
                var at = bottom + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * random.Range(2f, 8f);
                at.y = Mathf.Max(bottom.y + .05f, GroundHeight(section, at) + .1f);
                Cube("Broken plank", parent, at, new Vector3(random.Range(1.6f, 3.6f), .16f, .42f), wood,
                    Quaternion.Euler(random.Range(-25f, 25f), random.Range(0f, 360f), random.Range(-12f, 12f)), false);
            }
            for (int i = 0; i < 3; i++)
            {
                float angle = random.Range(0f, Mathf.PI * 2f);
                var at = bottom + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * random.Range(8.5f, 10f);
                var prop = Prop(i == 0 ? gravestone : PickOr(clutter, crate, ref random), parent, at, random.Range(0f, 360f), 1f, false);
                if (prop) Settle(section, prop, .1f);
            }
            AddMotes(parent, bottom + Vector3.up * 1.5f, MoteKind.Fireflies, ref random);
        }

        private void BuildTreasure(JourneyRoute.Section section, Transform parent, Vector3 spot, float facing, int salt,
            ref JourneyRandom random)
        {
            Prop(chest, parent, spot, facing + 180f, 1.3f);
            var red = Paint(new Color32(186, 52, 42, 255));
            var turn = Quaternion.Euler(0f, facing, 0f);
            foreach (int bar in new[] { -1, 1 })
                Cube("X marks the spot", parent, spot + turn * new Vector3(0f, .03f, -2.4f), new Vector3(.35f, .04f, 2.4f),
                    red, turn * Quaternion.Euler(0f, bar * 45f, 0f), false);
            int upgrade = (int)((section.DecorationSeed + 7u + (uint)salt * 3u) % (uint)Mathf.Max(1, CarUpgradeCatalog.Count)) + 1;
            NewObject("Treasure cache", parent).gameObject.AddComponent<LootSpawnPoint>().Configure(
                spot + turn * new Vector3(1.8f, .2f, -1f), upgrade);
            AddMotes(parent, spot + Vector3.up * 1.4f, MoteKind.Fireflies, ref random);
        }

        private void BuildKickerSigns(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            foreach (float kicker in _kickers[section.Index])
            {
                float z = kicker - 40f;
                int side = random.Range(0, 2) * 2 - 1;
                if (!IsClear(section, side * (RoadHalfWidth(section, z) + 1.6f), z, 0f)) side = -side;
                SmallSign(parent, Point(section, side * (RoadHalfWidth(section, z) + 1.6f), z),
                    RoadRotation(section, z).eulerAngles.y, random.Range(0, 2) == 0 ? "AIR TIME!" : "HOLD ON",
                    new Color32(236, 190, 54, 255));
            }
        }

        // Planks span from a to b with a gentle sag; each one cracks and falls a moment after being touched.
        private Transform BuildFragileBridge(Transform parent, Vector3 a, Vector3 b, float width, float sag,
            float rottenChance, bool posts, ref JourneyRandom random, int keep = int.MaxValue)
        {
            var bridge = NewObject("Rope bridge", parent);
            var wood = Paint(new Color32(152, 113, 74, 255));
            var rotten = Paint(new Color32(94, 80, 64, 255));
            var rope = Paint(new Color32(201, 176, 126, 255));
            Vector3 flat = Flat(b - a);
            float length = flat.magnitude;
            var heading = Quaternion.LookRotation(flat);
            int count = Mathf.Max(3, Mathf.CeilToInt(length / 1.3f));
            float pitch = length / count;

            Vector3 Deck(float t) => Vector3.Lerp(a, b, t) + Vector3.down * (sag * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI));

            for (int i = 0; i < count; i++)
            {
                float t = (i + .5f) / count;
                Vector3 at = Deck(t) + Vector3.down * .1f;
                var rotation = Quaternion.LookRotation(Deck(t + .01f) - Deck(t - .01f), Vector3.up);
                bool weak = random.Range(0f, 1f) < rottenChance;
                float delay = weak ? random.Range(.12f, .26f) : random.Range(.45f, 1.05f);
                float respawn = random.Range(8f, 11f);
                float jitter = random.Range(-2.5f, 2.5f);
                if (i >= keep)
                {
                    // What is left of a broken bridge dangles from the last ropes.
                    if (i < keep + 3)
                    {
                        float hang = (i - keep + 1) * 1.1f;
                        Cube("Dangling plank", bridge, Deck((keep - .5f) / count) + Vector3.down * hang + heading * Vector3.forward * .4f,
                            new Vector3(width * .9f, .18f, pitch * .9f), rotten, heading * Quaternion.Euler(75f, jitter * 4f, 0f), false);
                    }
                    continue;
                }

                var root = NewObject("Plank", bridge);
                root.SetPositionAndRotation(at, rotation);
                var plank = Cube(weak ? "Rotten plank" : "Plank", root, at,
                    new Vector3(width * random.Range(.94f, 1.03f), .2f, pitch * .9f), weak ? rotten : wood,
                    rotation * Quaternion.Euler(0f, jitter, 0f));
                var sensor = NewObject("Plank sensor", root);
                sensor.SetPositionAndRotation(at + rotation * Vector3.up * .8f, rotation);
                var box = sensor.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(width, 1.4f, pitch);
                sensor.gameObject.AddComponent<JourneyFragilePlank>().Configure(plank.transform, delay, respawn);
            }

            int ropeEnd = Mathf.Min(count, keep);
            foreach (int side in new[] { -1, 1 })
            {
                var lateral = heading * new Vector3(side * (width * .5f + .15f), 0f, 0f);
                if (posts)
                {
                    Cube("Bridge post", bridge, a + lateral * 1.15f + Vector3.up * 1.1f - heading * Vector3.forward * .5f,
                        new Vector3(.34f, 2.8f, .34f), wood, heading);
                    if (keep >= count)
                        Cube("Bridge post", bridge, b + lateral * 1.15f + Vector3.up * 1.1f + heading * Vector3.forward * .5f,
                            new Vector3(.34f, 2.8f, .34f), wood, heading);
                }
                Vector3 previous = a + lateral + Vector3.up * 1.15f;
                for (int i = 1; i <= ropeEnd; i++)
                {
                    float t = i / (float)count;
                    Vector3 next = Deck(t) + lateral + Vector3.up * (1.05f + .25f * (1f - Mathf.Sin(t * Mathf.PI)));
                    Vector3 span = next - previous;
                    var segment = Cube("Hand rope", bridge, (previous + next) * .5f, new Vector3(.07f, .07f, span.magnitude + .04f),
                        rope, Quaternion.LookRotation(span), false);
                    segment.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    if (i % 3 == 0)
                    {
                        Vector3 foot = Deck(t) + lateral;
                        Cube("Hanger", bridge, (foot + next) * .5f, new Vector3(.05f, (next - foot).magnitude, .05f), rope,
                            heading, false);
                    }
                    previous = next;
                }
                if (keep < count)
                    Cube("Torn rope", bridge, previous + Vector3.down * 1.6f, new Vector3(.07f, 3.2f, .07f), rope,
                        heading * Quaternion.Euler(0f, 0f, side * 12f), false);
            }
            return bridge;
        }

        private void SmallSign(Transform parent, Vector3 foot, float yaw, string text, Color32 board)
        {
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            var wood = Paint(new Color32(110, 82, 58, 255));
            Cube("Sign post", parent, foot + Vector3.up * 1.1f, new Vector3(.16f, 2.2f, .16f), wood, rotation);
            float width = Mathf.Clamp(text.Length * .17f + .6f, 1.6f, 4.2f);
            Cube("Sign board", parent, foot + Vector3.up * 2.05f + rotation * new Vector3(0f, 0f, -.1f),
                new Vector3(width, .62f, .08f), Paint(board), rotation);
            RoadText(text, parent, foot + Vector3.up * 2.05f + rotation * new Vector3(0f, 0f, -.22f), yaw, width - .2f, .5f,
                Color.white);
        }

        private static Vector3 Flat(Vector3 vector)
        {
            vector.y = 0f;
            return vector.sqrMagnitude < 1e-6f ? Vector3.forward : vector;
        }
    }
}
