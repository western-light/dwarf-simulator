using DwarfSimulator.Player.Interactor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Lobby
{
    public sealed partial class ProceduralJourney
    {
        // A long sagging bridge across a river gorge. Planks drop behind every car, so crews race to cross first.
        private void BuildRopeBridgeSite(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float z = section.EventZ;
            var heading = RoadRotation(section, z);
            float yaw = heading.eulerAngles.y;
            float riverLevel = MainRoadHeight(section, z) - GorgeDepth + 1.1f;
            Sign("ROPE BRIDGE  /  DON'T STOP", parent, Point(section, 0f, z - 52f), RoadRotation(section, z - 52f).eulerAngles.y, 12.5f);
            SmallSign(parent, Point(section, -(RoadHalfWidth(section, z - 36f) + 1.8f), z - 36f), yaw,
                "PLANKS NOT INCLUDED", new Color32(214, 74, 58, 255));

            var a = Point(section, 0f, z - 24f);
            var b = Point(section, 0f, z + 24f);
            const float sag = 1.9f;
            BuildFragileBridge(parent, a, b, 5.8f, sag, .14f, true, ref random);

            var wood = Paint(new Color32(112, 82, 56, 255));
            foreach (var (anchor, direction) in new[] { (a, -1f), (b, 1f) })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    var foot = anchor + heading * new Vector3(side * 4.1f, 0f, direction * 1.6f);
                    Cube("Bridge tower", parent, foot + Vector3.up * 2.9f, new Vector3(.6f, 5.8f, .6f), wood, heading);
                    Prop(brazier, parent, foot + heading * new Vector3(side * 1.4f, 0f, direction * 1f), yaw, 1f);
                    Prop(Pick(banners, ref random), parent, foot + heading * new Vector3(side * .1f, 0f, direction * .9f), yaw, 1f, false);
                }
                Cube("Tower beam", parent, anchor + heading * new Vector3(0f, 5.6f, direction * 1.6f),
                    new Vector3(8.8f, .55f, .55f), wood, heading);
            }

            DriveZone(section, parent, 0, 0f, z - 31f, 9f, false);
            var middle = Vector3.Lerp(a, b, .5f) + Vector3.down * sag + Vector3.up * 1.4f;
            DriveZoneAt(section, parent, 1, middle, heading, 6.4f, false, 8f);
            DriveZone(section, parent, 2, 0f, z + 31f, 9f, false);

            // Rocky rims, waterfalls into the gorge and mist above the river.
            foreach (int side in new[] { -1, 1 })
            {
                for (int i = 0; i < 7; i++)
                {
                    float x = side * (9f + i * 7.5f + random.Range(-2f, 2f));
                    foreach (float rim in new[] { -29f, 29f })
                    {
                        var at = Point(section, x, z + rim + random.Range(-2f, 3f) * Mathf.Sign(rim));
                        if (at.y < 2f) continue;
                        var stone = Prop(Pick(bigRocks, ref random) ?? rock, parent, at, random.Range(0f, 360f),
                            random.Range(.9f, 1.6f));
                        if (stone) Settle(section, stone, .3f);
                    }
                }
                var lip = Point(section, side * random.Range(28f, 46f), z - 23f);
                float angle = Mathf.Atan2((heading * Vector3.forward).z, (heading * Vector3.forward).x);
                BuildWaterfall(parent, lip + Vector3.up * .2f, 0f, angle, Mathf.Max(4f, lip.y - (riverLevel - .2f)));
            }
            for (int i = 0; i < 3; i++)
                AddMotes(parent, Point(section, (i - 1) * 25f, z) + Vector3.up * 3f, MoteKind.Wisps, ref random);
            float noise = _route.ReliefOffset;
            BuildRiver(section, parent, o => z - Mathf.Sin(o * .06f + noise) * 5f * Mathf.InverseLerp(12f, 45f, Mathf.Abs(o)),
                175f, 9f, riverLevel);
            ChasmHazard(parent, Point(section, 0f, z), heading, 380f, 46f, riverLevel + .6f);
        }

        // The river meanders away from the road; near the road it crosses straight under the bridge.
        private float MoatBend(float offset) =>
            Mathf.Sin(offset * .05f + _route.ReliefOffset * 1.7f) * 4f * Mathf.InverseLerp(14f, 45f, Mathf.Abs(offset));

        // A raised drawbridge over a moat. One gnome hops across the stepping stones, pulls the lever on the far bank,
        // and the bridge comes down for that crew only: the driver crosses and picks the jumper up on the other side.
        private void BuildDrawbridge(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float z = section.EventZ;
            int side = section.EventSide;
            var heading = RoadRotation(section, z);
            float yaw = heading.eulerAngles.y;
            float road = MainRoadHeight(section, z);
            float floor = road - MoatDepth;
            float width = RoadHalfWidth(section, z);
            var site = NewObject("Drawbridge", parent);
            Sign("DRAWBRIDGE  /  ONE GNOME CROSSES, ONE DRIVES", site, Point(section, 0f, z - 50f),
                RoadRotation(section, z - 50f).eulerAngles.y, 15f);

            var planks = Paint(new Color32(128, 94, 64, 255));
            var dark = Paint(new Color32(92, 68, 48, 255));
            var stone = Paint(new Color32(150, 144, 134, 255));
            var iron = Paint(new Color32(70, 72, 78, 255));

            // The fixed deck: always solid; the barrier at its near end is what stops crews who have not lowered it.
            var a = Point(section, 0f, z - 11f);
            var b = Point(section, 0f, z + 11f);
            var along = Quaternion.LookRotation(b - a);
            Cube("Bridge deck", site, (a + b) * .5f + Vector3.down * .16f, new Vector3(width * 2f - .6f, .32f, (b - a).magnitude + 1f),
                planks, along);
            for (int i = 0; i < 12; i++)
                Cube("Deck plank seam", site, Vector3.Lerp(a, b, (i + .5f) / 12f) + Vector3.up * .005f,
                    new Vector3(width * 2f - .7f, .02f, .08f), dark, along, false);
            foreach (int bank in new[] { -1, 1 })
            {
                Vector3 rail = (a + b) * .5f + along * new Vector3(bank * (width - .1f), .55f, 0f);
                Log("Bridge rail", site, rail + Vector3.up * .35f, along * Quaternion.Euler(0f, 90f, 0f), (b - a).magnitude, .14f, dark, true);
                for (int i = 0; i <= 6; i++)
                    Cube("Rail post", site, Vector3.Lerp(a, b, i / 6f) + along * new Vector3(bank * (width - .1f), .45f, 0f),
                        new Vector3(.22f, .9f, .22f), dark, along);
                // Stone piers carry the deck down to the river bed.
                Vector3 pier = (a + b) * .5f + along * new Vector3(bank * (width - 1.2f), 0f, 0f);
                Cube("Bridge pier", site, new Vector3(pier.x, (floor + pier.y) * .5f - .3f, pier.z),
                    new Vector3(1.4f, pier.y - floor, 2.2f), stone, along);
            }

            // Gatehouse towers and the raised leaf on the near bank.
            foreach (int bank in new[] { -1, 1 })
            {
                Vector3 foot = a + along * new Vector3(bank * (width + .9f), 0f, -1.2f);
                Cube("Gatehouse tower", site, foot + Vector3.up * 3.4f, new Vector3(1.8f, 6.8f, 1.8f), stone, along);
                Cube("Tower cap", site, foot + Vector3.up * 7f, new Vector3(2.2f, .5f, 2.2f), dark, along);
                Prop(brazier, site, foot + along * new Vector3(bank * 1.6f, 0f, -.8f), yaw, 1f);
                Prop(Pick(banners, ref random), site, foot + along * new Vector3(0f, 0f, -1.1f), yaw, 1f, false);
                Cube("Chain", site, a + along * new Vector3(bank * (width - .8f), 3.6f, .9f), new Vector3(.08f, .08f, 3.4f), iron,
                    along * Quaternion.Euler(-48f, 0f, 0f), false);
            }
            Cube("Gatehouse beam", site, a + along * new Vector3(0f, 6.9f, -1.2f), new Vector3(width * 2f + 3.6f, .7f, .8f), dark, along);

            var structure = NewObject("Drawbridge hinge", site);
            structure.SetPositionAndRotation(a, along);
            var leaf = NewObject("Drawbridge leaf", structure);
            leaf.localPosition = Vector3.zero;
            for (int i = 0; i < 8; i++)
                Cube("Leaf plank", leaf, structure.TransformPoint(new Vector3(0f, .1f, .4f + i * .78f)),
                    new Vector3(width * 2f - 1.2f, .12f, .74f), i % 3 == 1 ? dark : planks, along, false);
            foreach (int bank in new[] { -1, 1 })
                Cube("Leaf iron", leaf, structure.TransformPoint(new Vector3(bank * (width - 1.5f), .18f, 3.1f)),
                    new Vector3(.18f, .06f, 6.1f), iron, along, false);
            leaf.localRotation = Quaternion.Euler(-80f, 0f, 0f);
            var barrier = structure.gameObject.AddComponent<BoxCollider>();
            barrier.center = new Vector3(0f, 2.2f, .7f);
            barrier.size = new Vector3(width * 2f, 4.4f, 1.2f);
            _challenges.RegisterGate(section.Index, barrier, leaf, Quaternion.Euler(80f, 0f, 0f));

            // Stepping stones across the moat, a short hop apart, some of them a little higher than the next.
            float lane = side * (width + 10f);
            for (int i = 0; i < 8; i++)
            {
                float stationZ = z - 10.5f + i * 3f;
                float top = MainRoadHeight(section, stationZ) + (i % 3 == 1 ? .35f : 0f) + .1f;
                float x = lane + Mathf.Sin(i * 1.7f) * .9f;
                Vector3 at = Point(section, x, stationZ);
                Disc("Stepping stone", site, new Vector3(at.x, (top + floor) * .5f, at.z),
                    new Vector3(1.35f, (top - floor) * .5f, 1.35f), stone, true);
                Disc("Stone moss", site, new Vector3(at.x, top + .02f, at.z), new Vector3(1.1f, .02f, 1.1f),
                    Paint(new Color32(96, 140, 78, 255)), false);
            }
            SmallSign(site, Point(section, lane - side * 2.2f, z - 14f), yaw, "GNOMES ONLY: HOP!", new Color32(66, 112, 150, 255));

            // The lever on the far bank.
            Vector3 lever = Point(section, lane + side * 1.5f, z + 15f);
            var station = Cube("Drawbridge lever", site, lever + Vector3.up * .6f, new Vector3(1.4f, 1.2f, 1f), stone, heading);
            Cube("Lever arm", site, lever + heading * new Vector3(0f, 1.6f, 0f), new Vector3(.14f, 1.4f, .14f), iron,
                heading * Quaternion.Euler(30f, 0f, 0f), false);
            Cube("Lever grip", site, lever + heading * new Vector3(0f, 2.25f, -.35f), new Vector3(.5f, .16f, .16f),
                Paint(new Color32(196, 62, 52, 255)), heading, false);
            RoadText("LEVER", site, lever + heading * new Vector3(0f, 1.25f, -.56f), yaw, 1.3f, .4f, Color.white);
            var interaction = station.AddComponent<Interactable>();
            interaction.skipSceneAutoSpawning = true;
            _challenges.RegisterStation(section.Index, 0, station.GetComponent<BoxCollider>(), interaction, "Lower the drawbridge");
            _clearings.Add(new Vector3(lane, z, 24f));
            _clearings.Add(new Vector3(0f, z, 20f));

            // River, waterfalls and recovery at the bottom.
            float river = floor + .9f;
            BuildRiver(section, site, o => z - MoatBend(o), 175f, 5.5f, river);
            ChasmHazard(site, Point(section, 0f, z), heading, 380f, 26f, river + .7f);
            foreach (int bank in new[] { -1, 1 })
            {
                float x = bank * random.Range(40f, 70f);
                var lip = Point(section, x, z - MoatBend(x) - 9.5f);
                float angle = Mathf.Atan2((heading * Vector3.forward).z, (heading * Vector3.forward).x);
                BuildWaterfall(site, lip + Vector3.up * .2f, 0f, angle, Mathf.Max(3f, lip.y - river + .2f));
            }
            for (int i = 0; i < 6; i++)
            {
                float x = (i % 2 == 0 ? 1 : -1) * random.Range(9f, 40f);
                foreach (float rim in new[] { -12f, 12f })
                {
                    var at = Point(section, x, z - MoatBend(x) + rim + random.Range(-1f, 2f) * Mathf.Sign(rim));
                    if (Mathf.Abs(x - lane) < 4f) continue;
                    var boulder = Prop(Pick(bigRocks, ref random) ?? rock, site, at, random.Range(0f, 360f), random.Range(.9f, 1.5f),
                        Mathf.Abs(x) < 30f, Mathf.Abs(x) < 60f);
                    if (boulder) Settle(section, boulder, .4f);
                }
            }
            AddMotes(site, Point(section, 0f, z) + Vector3.down * 4f, MoteKind.Wisps, ref random);
        }

        // Three lanterns hidden in the dense woods must all burn at once before the root gate sinks away.
        private void BuildLanternHunt(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float site = section.EventZ;
            int side = section.EventSide;
            var heading = RoadRotation(section, site);
            Sign("WHISPERING WOODS  /  LIGHT 3 LANTERNS TOGETHER", parent, Point(section, 0f, site - 112f),
                RoadRotation(section, site - 112f).eulerAngles.y, 16f);

            var bark = Paint(new Color32(82, 60, 44, 255));
            var moss = Paint(new Color32(58, 98, 60, 255));
            var rune = Glow(new Color(.35f, .95f, 1f), 2.6f);
            var structure = NewObject("Root gate", parent);
            structure.SetPositionAndRotation(Point(section, 0f, site), heading);
            foreach (int bank in new[] { -1, 1 })
            {
                Conceal(Cube("Ancient trunk", structure, structure.TransformPoint(new Vector3(bank * 7f, 4.5f, 0f)),
                    new Vector3(2.8f, 9f, 2.8f), bark, heading));
                var column = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                column.name = "Ancient trunk";
                Discard(column.GetComponent<Collider>());
                column.transform.SetParent(structure, false);
                column.transform.SetPositionAndRotation(structure.TransformPoint(new Vector3(bank * 7f, 4.5f, 0f)), heading);
                column.transform.localScale = new Vector3(3f, 4.5f, 3f);
                column.GetComponent<Renderer>().sharedMaterial = bark;
                Prop(Pick(forestTrees, ref random) ?? Pick(woodland, ref random), structure,
                    structure.TransformPoint(new Vector3(bank * 7f, 0f, 1.5f)), random.Range(0f, 360f), 2.3f);
                for (int i = 0; i < 9; i++)
                {
                    float x = bank * (10f + 4.4f * i);
                    float bend = Mathf.Sin(i * 1.3f) * 2.2f;
                    var place = Point(section, x, site + bend);
                    // Solid but invisible: thick bushes and a tree make the wall you actually see.
                    Conceal(Cube("Bramble wall", structure, place + Vector3.up * 1.3f, new Vector3(5.2f, 2.8f, 2.6f), moss,
                        heading * Quaternion.Euler(0f, bank * 11f * Mathf.Cos(i), 0f)));
                    for (int b = -1; b <= 1; b++)
                    {
                        var bush = Prop(Pick(undergrowth, ref random), structure, place + heading * new Vector3(b * 1.8f, -.2f, random.Range(-.6f, .6f)),
                            random.Range(0f, 360f), random.Range(2.2f, 3.2f), false, false);
                        if (bush) Settle(section, bush, .3f);
                    }
                    if (i % 2 == 0)
                        TrunkCollider(Prop(Pick(forestTrees, ref random), structure, place + Vector3.down * .2f, random.Range(0f, 360f),
                            random.Range(1.1f, 1.5f)), false);
                    Prop(Pick(bigRocks, ref random) ?? rock, structure, Point(section, x, site + bend + 2.8f),
                        random.Range(0f, 360f), random.Range(1f, 1.5f));
                }
            }
            var door = NewObject("Root door", structure);
            for (int i = 0; i < 7; i++)
            {
                float x = -4.8f + i * 1.6f;
                var tilt = heading * Quaternion.Euler(0f, 0f, Mathf.Sin(i * 2.3f) * 7f);
                Cube("Root", door, structure.TransformPoint(new Vector3(x, 2.2f, Mathf.Sin(i) * .3f)),
                    new Vector3(.95f, 4.6f, .95f), bark, tilt, false);
                if (i % 2 == 1)
                    Cube("Rune", door, structure.TransformPoint(new Vector3(x, 2.6f, -.52f)), new Vector3(.36f, .7f, .05f),
                        rune, heading, false);
            }
            var barrier = structure.gameObject.AddComponent<BoxCollider>();
            barrier.center = new Vector3(0f, 2.2f, 0f);
            barrier.size = new Vector3(11.4f, 4.4f, 1.3f);
            _challenges.RegisterGate(section.Index, barrier, door, new Vector3(0f, -4.7f, 0f));

            for (int part = 0; part < 3; part++)
            {
                float z = site - 64f + part * 24f + random.Range(-4f, 4f);
                int lanternSide = part % 2 == 0 ? side : -side;
                float offset = lanternSide * random.Range(44f, 58f);
                float start = lanternSide * (RoadHalfWidth(section, z - 9f) + 2f);
                // Glowing mushrooms lead through the trees from the road to each lantern.
                for (float t = 0f; t <= 1f; t += .1f)
                {
                    float o = Mathf.Lerp(start, offset, t) + Mathf.Sin(t * 7f + part) * 3f * Mathf.Sin(t * Mathf.PI);
                    float mz = Mathf.Lerp(z - 9f, z, t);
                    _clearings.Add(new Vector3(o, mz, 2.8f));
                    if (t > .05f && t < .95f)
                        GlowMushroom(parent, Point(section, o + lanternSide * 1.4f, mz), random.Range(.4f, .7f),
                            new Color(.4f, .95f, 1f));
                }
                _clearings.Add(new Vector3(offset, z, 6.5f));
                BuildLantern(section, parent, offset, z, part, ref random);
            }
            AddMotes(parent, Point(section, 0f, site - 4f) + Vector3.up * 3f, MoteKind.Spores, ref random);
        }

        private void BuildLantern(JourneyRoute.Section section, Transform parent, float offset, float z, int part,
            ref JourneyRandom random)
        {
            var at = Point(section, offset, z);
            var facing = Quaternion.LookRotation(Flat(Point(section, 0f, z) - at));
            var wood = Paint(new Color32(92, 68, 48, 255));
            var post = Cube("Light lantern", parent, at + Vector3.up * 1.1f, new Vector3(.4f, 2.2f, .4f), wood, facing);
            Cube("Lantern arm", parent, at + Vector3.up * 2.25f + facing * new Vector3(0f, 0f, .35f),
                new Vector3(.12f, .12f, .8f), wood, facing, false);
            var glass = Cube("Lantern glass", parent, at + Vector3.up * 1.95f + facing * new Vector3(0f, 0f, .7f),
                new Vector3(.5f, .62f, .5f), Paint(new Color32(58, 64, 70, 255)), facing, false);
            Cube("Lantern cap", parent, at + Vector3.up * 2.32f + facing * new Vector3(0f, 0f, .7f),
                new Vector3(.62f, .12f, .62f), wood, facing, false);
            RoadText((part + 1).ToString(), parent, at + Vector3.up * 2.9f, facing.eulerAngles.y + 180f, 1f, .7f,
                new Color32(255, 236, 190, 255));
            var interaction = post.AddComponent<Interactable>();
            interaction.skipSceneAutoSpawning = true;
            _challenges.RegisterStation(section.Index, part, post.GetComponent<BoxCollider>(), interaction, "Light lantern");
            _challenges.RegisterLantern(section.Index, part, glass.GetComponent<Renderer>(),
                Glow(new Color(1f, .78f, .38f), 4f));
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI / 3f;
                Prop(Pick(forestFloor, ref random), parent, at + new Vector3(Mathf.Cos(angle) * 1.6f, 0f, Mathf.Sin(angle) * 1.6f),
                    random.Range(0f, 360f), .9f, false, false);
            }
            AddMotes(parent, at + Vector3.up * 2f, MoteKind.Fireflies, ref random);
        }

        // A red cap launches cars over a fallen giant tree; the hollow around it is full of glowing mushrooms.
        private void BuildMushroomHollow(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float site = section.EventZ;
            var heading = RoadRotation(section, site);
            float yaw = heading.eulerAngles.y;
            Sign("MUSHROOM HOLLOW  /  BOUNCE!", parent, Point(section, 0f, site - 50f),
                RoadRotation(section, site - 50f).eulerAngles.y, 13f);

            float padZ = site - 9f;
            var pad = Point(section, 0f, padZ);
            var padHeading = RoadRotation(section, padZ);
            var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cap.name = "Bounce cap";
            Discard(cap.GetComponent<Collider>());
            cap.transform.SetParent(parent, false);
            cap.transform.SetPositionAndRotation(pad + Vector3.up * .05f, padHeading);
            cap.transform.localScale = new Vector3(8.4f, .05f, 8.4f);
            cap.GetComponent<Renderer>().sharedMaterial = Glow(new Color(.86f, .2f, .18f), .6f);
            var dot = Paint(new Color32(246, 240, 226, 255));
            for (int i = 0; i < 9; i++)
            {
                float angle = i * 2.4f;
                float r = i == 0 ? 0f : random.Range(1.5f, 3.4f);
                var spot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                spot.name = "Cap spot";
                Discard(spot.GetComponent<Collider>());
                spot.transform.SetParent(parent, false);
                spot.transform.position = pad + padHeading * new Vector3(Mathf.Cos(angle) * r, .1f, Mathf.Sin(angle) * r);
                spot.transform.localScale = new Vector3(.9f, .06f, .9f) * random.Range(.8f, 1.3f);
                spot.GetComponent<Renderer>().sharedMaterial = dot;
            }
            DriveZone(section, parent, 0, 0f, padZ, 8f, true);

            var bark = Paint(new Color32(112, 82, 58, 255));
            var trunk = Point(section, 0f, site + 5f);
            // The box keeps the jump predictable; the round trunk, bark rings and moss are what crews see.
            Conceal(Cube("Fallen giant", parent, trunk + Vector3.up * 1.9f, new Vector3(30f, 3.8f, 3.4f), bark, heading));
            Log("Fallen giant trunk", parent, trunk + Vector3.up * 1.9f, heading, 31f, 1.95f, bark, false);
            var ring = Paint(new Color32(86, 62, 44, 255));
            for (int i = -3; i <= 3; i++)
                Log("Bark ring", parent, trunk + heading * new Vector3(i * 4.1f + random.Range(-.6f, .6f), 1.9f, 0f), heading,
                    .45f, 2.02f, ring, false);
            var moss = Paint(new Color32(84, 132, 70, 255));
            for (int i = 0; i < 5; i++)
                Log("Moss", parent, trunk + heading * new Vector3(-12f + i * 6f + random.Range(-1f, 1f), 3.55f, random.Range(-.4f, .4f)),
                    heading, random.Range(2.2f, 4f), .55f, moss, false);
            for (int i = 0; i < 4; i++)
                Prop(giantMushroom, parent, trunk + heading * new Vector3(random.Range(-13f, 13f), 3.6f, random.Range(-.6f, .6f)),
                    random.Range(0f, 360f), random.Range(1.2f, 2.2f), false, false);
            foreach (int end in new[] { -1, 1 })
            {
                var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = "Root ball";
                ball.transform.SetParent(parent, false);
                ball.transform.SetPositionAndRotation(trunk + heading * new Vector3(end * 16f, 2.6f, 0f), heading);
                ball.transform.localScale = new Vector3(4f, 6.5f, 6f);
                ball.GetComponent<Renderer>().sharedMaterial = Paint(new Color32(86, 66, 50, 255));
                for (int i = 0; i < 8; i++)
                {
                    float x = end * (19f + i * 3.8f);
                    Prop(Pick(bigRocks, ref random) ?? rock, parent, Point(section, x, site + 5f + random.Range(-2f, 2f)),
                        random.Range(0f, 360f), random.Range(1.1f, 1.7f));
                }
            }
            DriveZone(section, parent, 1, 0f, site + 22f, 12f, true, 14f);

            for (int i = 0; i < 14; i++)
            {
                float z = site + random.Range(-48f, 42f);
                float offset = (random.Range(0, 2) * 2 - 1) * random.Range(9f, 40f);
                if (Mathf.Abs(offset) < RoadHalfWidth(section, z) + 4f || Mathf.Abs(z - site - 5f) < 4f) continue;
                Prop(giantMushroom, parent, Point(section, offset, z), random.Range(0f, 360f), random.Range(6f, 14f), true);
            }
            for (int i = 0; i < 4; i++)
            {
                float offset = (i % 2 == 0 ? 1 : -1) * random.Range(14f, 30f);
                float z = site + random.Range(-40f, 35f);
                BuildMushroomRing(section, parent, offset, z, ref random);
            }
            AddMotes(parent, pad + Vector3.up * 3f, MoteKind.Spores, ref random);
            AddMotes(parent, trunk + Vector3.up * 5f, MoteKind.Spores, ref random);
            SmallSign(parent, Point(section, RoadHalfWidth(section, padZ - 16f) + 1.8f, padZ - 16f), yaw, "FULL SPEED",
                new Color32(204, 58, 52, 255));
        }
    }
}
