using DwarfSimulator.Car;
using DwarfSimulator.Player.Interactor;
using UnityEngine;

namespace DwarfSimulator.Lobby
{
    public sealed partial class ProceduralJourney
    {
        private void BuildCountryside(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            BuildCountryCamp(section, parent, ref random);
            AddMotes(parent, Point(section, CampOffset(section, FireOffset, CampZ(section) + 5f), CampZ(section) + 5f) +
                Vector3.up * 1.8f, MoteKind.Fireflies, ref random);

            switch (section.Event)
            {
                case RoadEvent.LoggingGate:
                case RoadEvent.Floodgate:
                    BuildGateSite(section, parent, ref random);
                    break;
                case RoadEvent.RavineJump:
                    BuildJumpSite(section, parent, ref random);
                    break;
                case RoadEvent.QuarrySlalom:
                case RoadEvent.SheepDrive:
                    BuildSlalom(section, parent, ref random);
                    break;
                case RoadEvent.RopeBridge:
                    BuildRopeBridgeSite(section, parent, ref random);
                    break;
                case RoadEvent.LanternHunt:
                    BuildLanternHunt(section, parent, ref random);
                    break;
                case RoadEvent.MushroomBounce:
                    BuildMushroomHollow(section, parent, ref random);
                    break;
                case RoadEvent.Drawbridge:
                    BuildDrawbridge(section, parent, ref random);
                    break;
            }

            // Landmarks first: they reserve their ground before the forest fills the rest.
            BuildFork(section, parent, ref random);
            foreach (var spur in Spurs(section))
                BuildSpur(section, spur, parent, ref random);
            BuildLake(section, parent, ref random);
            BuildKickerSigns(section, parent, ref random);
            if (section.Biome == JourneyBiome.Farmland)
            {
                BuildFields(section, parent, ref random);
                BuildHamlet(section, parent, ref random);
            }
            if (section.Biome is JourneyBiome.Mountain or JourneyBiome.Farmland || random.Range(0, 3) == 0)
                BuildStandingStones(section, parent, ref random);
            BuildLandmarks(section, parent, ref random);
            BuildRoadside(section, parent, ref random);
            BuildVegetation(section, parent, ref random);
            BuildSky(section, parent, ref random);
            AddFlock(section, parent, ref random);
            AddAmbientLife(section, parent, ref random);
        }

        private void AddFlock(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float z = section.EventZ + random.Range(-145f, 135f);
            var flock = NewObject("Circling birds", parent);
            flock.position = Point(section, section.EventSide * 31f, z) + Vector3.up * random.Range(18f, 27f);
            flock.gameObject.AddComponent<JourneyBirdFlock>().Configure(random.Range(5, 9), random.Range(0f, 6.28f),
                Paint(new Color32(70, 72, 81, 255)));
        }

        private void BuildRoadside(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            var reflector = Paint(new Color32(209, 195, 154, 255));
            for (float z = section.Start + 15; z < section.End - 12; z += random.Range(16, 24))
            {
                if (Mathf.Abs(z - section.EventZ) < 112f) continue;
                if (section.HasFork && z > section.ForkStart - 12f && z < section.ForkEnd + 12f) continue;
                float width = RoadHalfWidth(section, z);
                float bend = section.SlopeX(z + 9f) - section.SlopeX(z - 9f);
                foreach (int side in new[] { -1, 1 })
                {
                    float offset = side * (width + 1.6f);
                    bool junction = false;
                    foreach (var spur in Spurs(section))
                        junction |= spur.Side == side && z > spur.StartZ - 10f && z < spur.StartZ + 24f;
                    if (junction) continue;
                    Vector3 at = Point(section, offset, z);
                    if (Mathf.Abs(bend) > .27f || section.Biome == JourneyBiome.Mountain)
                    {
                        // A short guard rail on the outside of bends and along mountain drops.
                        float edge = offset;
                        FenceLine(section, parent, fence, _ => edge, z - 4f, z + 4f, .85f);
                    }
                    else
                    {
                        Cube("Roadside marker", parent, at + Vector3.up * .58f,
                            new Vector3(.18f, 1.16f, .22f), reflector, RoadRotation(section, z), false);
                    }
                }
            }
        }

        private const int FieldCount = 3;
        private const float FieldInner = 17f, FieldOuter = 46f, FurrowWidth = 5f;

        // Field layout is derived from the section alone, so the terrain colours and the props always agree.
        private bool TryField(JourneyRoute.Section section, int patch, out int side, out float start, out float end)
        {
            side = patch % 2 == 0 ? section.EventSide : -section.EventSide;
            start = section.Start + 40f + patch * 88f;
            end = start + 46f;
            if (section.Biome != JourneyBiome.Farmland || end > section.End - 25f) return false;
            float middle = (start + end) * .5f;
            if (Mathf.Abs(middle - section.EventZ) < 150f) return false;
            if (section.ForkCovers(start - 10f) || section.ForkCovers(end + 10f) || section.ForkCovers(middle)) return false;
            if (section.HasLake && Mathf.Sign(section.LakeOffset) == side &&
                Mathf.Abs(section.LakeZ - middle) < section.LakeRadius + 45f) return false;
            foreach (var spur in Spurs(section))
                if (spur.Side == side && end > spur.StartZ - 12f && start < spur.EndZ + 25f) return false;
            return true;
        }

        private bool TryFieldColor(JourneyRoute.Section section, float offset, float z, out Color color)
        {
            color = default;
            if (section.Biome != JourneyBiome.Farmland) return false;
            for (int patch = 0; patch < FieldCount; patch++)
            {
                if (!TryField(section, patch, out int side, out float start, out float end)) continue;
                float across = offset * side;
                if (across < FieldInner || across > FieldOuter || z < start || z > end) continue;
                int furrow = Mathf.FloorToInt((across - FieldInner) / FurrowWidth);
                Color crop = ((section.DecorationSeed >> patch) % 3) switch
                {
                    0 => new Color32(222, 186, 86, 255),   // wheat
                    1 => new Color32(118, 166, 66, 255),   // young crops
                    _ => new Color32(150, 112, 74, 255)    // ploughed
                };
                color = furrow % 2 == 0 ? crop : crop * .82f;
                color.a = 1f;
                return true;
            }
            return false;
        }

        // Crop fields are painted into the terrain (see FieldColor); here they get a fence, a cart and hay.
        private void BuildFields(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            for (int patch = 0; patch < FieldCount; patch++)
            {
                if (!TryField(section, patch, out int side, out float start, out float end)) continue;
                var fencing = PickOr(farmFences, fence, ref random);
                FenceLine(section, parent, fencing, _ => side * (FieldInner - 1.5f), start, end);
                float middle = (start + end) * .5f;
                _clearings.Add(new Vector3(side * (FieldInner + FieldOuter) * .5f, start + 10f, 16f));
                _clearings.Add(new Vector3(side * (FieldInner + FieldOuter) * .5f, end - 10f, 16f));
                _clearings.Add(new Vector3(side * (FieldInner + FieldOuter) * .5f, middle, 16f));
                // An orchard tree or a hay cart at the far corner of the field.
                var corner = Grounded(section, Pick(farmland, ref random), parent, side * (FieldOuter + 3f), start + 4f,
                    random.Range(0f, 360f), 1f, false);
                TrunkCollider(corner, false);
                for (int i = 0; i < 3; i++)
                    Grounded(section, PickOr(clutter, crate, ref random), parent,
                        side * (FieldInner + 2f + random.Range(0f, 6f)), end + 2f + i * 1.6f, random.Range(0f, 360f), 1f, false);
            }
        }

        private void BuildCoveredStall(Transform parent, Vector3 position, float yaw, float scale, ref JourneyRandom random)
        {
            var frame = Prop(PickOr(marketStalls, stall, ref random), parent, position, yaw, scale);
            Prop(PickOr(stallCovers, stallCover, ref random), parent, position, yaw, scale, false);
            if (frame) BoxCollider(frame);
        }

        private void BuildGateSite(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float site = section.EventZ;
            int side = section.EventSide;
            bool flood = section.Event == RoadEvent.Floodgate;
            var steel = Paint(flood ? new Color32(81, 117, 129, 255) : new Color32(142, 106, 73, 255));
            var brace = Paint(new Color32(116, 87, 62, 255));
            var pale = Paint(new Color32(198, 155, 77, 255));
            var red = Paint(new Color32(156, 71, 51, 255));
            Sign(flood ? "FLOODGATE  /  RELAY + WINCH" : "LOGGING ROAD  /  RELEASE CHAINS",
                parent, Point(section, 0, site - 47f), RoadRotation(section, site - 47f).eulerAngles.y, 12.5f);

            if (flood)
                BuildSluice(section, parent, side);

            var structure = NewObject(flood ? "Floodgate housing" : "Logging road barrier", parent);
            Quaternion heading = RoadRotation(section, site);
            structure.SetPositionAndRotation(Point(section, 0, site), heading);
            Cube("Road barrier and structure", structure, structure.position + Vector3.up * 4.24f,
                new Vector3(14.4f, 1f, 2.4f), steel, heading);
            foreach (int bank in new[] { -1, 1 })
            {
                Cube("Gate pier", structure, structure.TransformPoint(new Vector3(bank * 6.4f, 2.05f, 0)),
                    new Vector3(3f, 4.3f, 3.2f), steel, heading);
                for (int i = 0; i < 6; i++)
                {
                    float x = bank * (10.4f + 4.8f * i);
                    float bend = i * .82f + Mathf.Sin(i * 1.1f) * 1.8f;
                    Vector3 place = Point(section, x, site + bend);
                    Cube(flood ? "Flood retaining wall" : "Timber cribbing", structure,
                        place + Vector3.up * (1.14f + i % 2 * .12f), new Vector3(5.35f, 2.58f, 2.7f), steel,
                        heading * Quaternion.Euler(0, bank * 9f * Mathf.Cos(i), 0));
                    var pile = Prop(flood ? rock : timber, structure, Point(section, x, site + bend + 3.1f),
                        heading.eulerAngles.y + random.Range(-22f, 32f), random.Range(1.1f, 1.6f));
                    if (pile) Settle(section, pile, .2f);
                    if (i % 2 == 0)
                        Prop(Pick(woodland, ref random), structure, Point(section, x + bank * 3f, site + 9f + i * 2.1f),
                            random.Range(0f, 360f), random.Range(1.25f, 1.85f));
                }
            }

            var door = NewObject("Lift gate", structure);
            for (int slat = 0; slat < 5; slat++)
            {
                Cube(flood ? "Gate slat" : "Barrier timber", door,
                    structure.TransformPoint(new Vector3(0, .45f + slat * .63f, flood ? 0f : Mathf.Sin(slat) * .19f)),
                    new Vector3(10.3f, .57f, flood ? .38f : .91f), slat == 2 ? red : steel,
                    heading * Quaternion.Euler(0, 0, flood ? 0f : slat % 2 == 0 ? -1.4f : 1.4f), false);
            }
            if (!flood)
            {
                foreach (int bank in new[] { -1, 1 })
                    Cube("Timber strap", door, structure.TransformPoint(new Vector3(bank * 3.35f, 1.66f, -.47f)),
                        new Vector3(.31f, 3.05f, .16f), brace, heading, false);
            }
            var barrier = structure.gameObject.AddComponent<BoxCollider>();
            barrier.center = new Vector3(0, 1.84f, 0);
            barrier.size = new Vector3(10.4f, 3.68f, .8f);
            _challenges.RegisterGate(section.Index, barrier, door, flood ? new Vector3(0, 4.1f, 0) :
                new Vector3(-side * 10.2f, .44f, 1.85f));

            float relayZ = site - random.Range(38f, 54f);
            float relayX = side * random.Range(27f, 32f);
            float winchZ = site - random.Range(7f, 13f);
            float winchX = side * 10.1f;
            BuildStation(section, parent, relayX, relayZ, 0, flood ? "Start relay" : "Release first chain", pale);
            BuildStation(section, parent, winchX, winchZ, 1, flood ? "Operate winch" : "Release second chain", red);
            BuildCoveredStall(parent, Point(section, relayX + side * 6.9f, relayZ + 4.7f),
                heading.eulerAngles.y + side * -67f, 1.25f, ref random);
            Prop(bench, parent, Point(section, relayX + side * 4.3f, relayZ - 4f),
                heading.eulerAngles.y + side * 35f, .95f);
            for (int i = 0; i <= 13; i++)
            {
                float t = i / 13f;
                // The walking route leads from the pull-off across the equipment yard to the relay.
                float x = Mathf.Lerp(winchX, relayX, t) + side * Mathf.Sin(t * Mathf.PI) * 5.7f;
                float z = Mathf.Lerp(winchZ - 2, relayZ, t);
                Vector3 marker = Point(section, x - side * 1.3f, z);
                Cube("Work trail marker", parent, marker + Vector3.up * .47f,
                    new Vector3(.2f, .94f, .22f), pale, Quaternion.identity, false);
                if (i % 3 == 0)
                    Prop(i % 2 == 0 ? crate : timber, parent, Point(section, x + side * 3.9f, z + 3f),
                        random.Range(-12f, 86f), 1f);
            }

            FenceLine(section, parent, fence, _ => -side * 10.6f, site - 32f, site - 6f);
        }

        private void BuildSluice(JourneyRoute.Section section, Transform parent, int side)
        {
            float z = section.EventZ;
            var tone = Paint(new Color32(67, 103, 116, 255));
            Quaternion heading = RoadRotation(section, z);
            Vector3 at = Point(section, -side * 19f, z - 7f);
            at.y = section.RoadHeight(z - 7f);
            var water = WaterPatch("Sluice basin", parent, at + Vector3.down * .7f, heading, 9.5f, 21.5f, 1.8f);
            water.AddComponent<DwarfSimulator.Player.JourneyHazard>();
            for (int i = 0; i < 2; i++)
            {
                float x = -side * (9.5f + i * 19f);
                Vector3 edge = Point(section, x, z - 7f);
                Cube("Concrete canal edge", parent, edge + .38f * Vector3.up, new Vector3(.65f, .82f, 44f),
                    tone, heading);
            }
        }

        private void BuildStation(JourneyRoute.Section section, Transform parent, float x, float z, int part,
            string action, Material color)
        {
            var at = Point(section, x, z);
            Quaternion heading = RoadRotation(section, z);
            var station = Cube(action, parent, at + Vector3.up * .67f, new Vector3(1.5f, 1.34f, 1.08f),
                color, heading);
            var textPosition = at + heading * new Vector3(0, 1.65f, -.8f);
            string label = section.Event == RoadEvent.Floodgate
                ? part == 0 ? "1  RELAY" : "2  WINCH" : part == 0 ? "1  CHAIN" : "2  CHAIN";
            RoadText(label, parent, textPosition, heading.eulerAngles.y, 4.9f, .84f, Color.white);
            Cube("Control panel", parent, at + heading * new Vector3(0, 1.07f, -.57f),
                new Vector3(.64f, .32f, .12f), Paint(new Color32(66, 81, 69, 255)), heading, false);
            var interaction = station.AddComponent<Interactable>();
            interaction.skipSceneAutoSpawning = true;
            _challenges.RegisterStation(section.Index, part, station.GetComponent<BoxCollider>(), interaction, action);
        }

        private void BuildJumpSite(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float z = section.EventZ;
            var amber = Paint(new Color32(223, 172, 81, 255));
            var plank = Paint(new Color32(139, 102, 69, 255));
            Sign("RAVINE  /  KEEP SPEED", parent, Point(section, 0, z - 48f), RoadRotation(section, z).eulerAngles.y, 11.6f);
            for (int i = 0; i < 11; i++)
            {
                float row = z - 23f + i * 1.45f;
                Vector3 at = Point(section, 0, row);
                Vector3 tangent = Point(section, 0, row + .6f) - Point(section, 0, row - .6f);
                Cube("Take-off deck", parent, at + Vector3.up * .075f, new Vector3(9.2f, .18f, 1.42f),
                    i % 4 == 0 ? amber : plank, Quaternion.LookRotation(tangent), false);
            }

            foreach (int side in new[] { -1, 1 })
            {
                for (int i = 0; i < 8; i++)
                {
                    float x = side * (7.2f + i * 5.1f);
                    float variation = random.Range(-3.1f, 3.6f);
                    float scale = i == 0 ? 1.4f : random.Range(1.3f, 2.2f);
                    foreach (float rim in new[] { -11.5f - variation, 14.8f + variation })
                    {
                        var stone = Prop(rock, parent, Point(section, x, z + rim), random.Range(0f, 360f), scale);
                        if (stone) Settle(section, stone, .3f * scale);
                    }
                }
                for (int i = 0; i < 6; i++)
                {
                    float guardZ = z - 40f + i * 4.6f;
                    float x = side * 5.9f;
                    Vector3 foot = Point(section, x, guardZ);
                    Quaternion heading = RoadRotation(section, guardZ);
                    Cube("Ramp guard post", parent, foot + .61f * Vector3.up,
                        new Vector3(.28f, 1.22f, .29f), plank, heading);
                    if (i == 5) continue;
                    Vector3 following = Point(section, x, guardZ + 4.6f);
                    Vector3 direction = following - foot;
                    Cube("Ramp guard rail", parent, (foot + following) * .5f + .91f * Vector3.up,
                        new Vector3(.24f, .26f, direction.magnitude + .05f), plank, Quaternion.LookRotation(direction));
                }
            }

            DriveZone(section, parent, 0, 0, z - 8.5f, 9.3f, true);
            DriveZone(section, parent, 1, 0, z + 13f, 11.2f, true);
            float riverLevel = MainRoadHeight(section, z) - RavineDepth + 1f;
            BuildRiver(section, parent, o => z + 1.5f - Mathf.Sin(o * .105f) * Mathf.InverseLerp(6f, 39f, Mathf.Abs(o)) * 6f,
                100f, 3.6f, riverLevel);
            ChasmHazard(parent, Point(section, 0f, z + 1.5f), RoadRotation(section, z), 220f, 24f, riverLevel + .6f);
            // Slippery downhill runout rewards lifting off after the landing.
            var brakingZone = NewObject("Gravel runout", parent);
            brakingZone.SetPositionAndRotation(Point(section, 0, z + 34f), RoadRotation(section, z + 34f));
            var drag = brakingZone.gameObject.AddComponent<BoxCollider>();
            drag.size = new Vector3(14f, 5f, 17f);
            drag.isTrigger = true;
            brakingZone.gameObject.AddComponent<CarHazardZone>().Configure(.22f, 0f, 0f);
        }

        private void BuildSlalom(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float site = section.EventZ;
            bool sheepDrive = section.Event == RoadEvent.SheepDrive;
            var chevron = Paint(new Color32(210, 156, 56, 255));
            var timberMaterial = Paint(new Color32(114, 81, 53, 255));
            Sign(sheepDrive ? "STOCKYARD  /  FOLLOW ARROWS" : "QUARRY  /  FOLLOW ARROWS",
                parent, Point(section, 0, site - 49f), RoadRotation(section, site - 49f).eulerAngles.y, 12f);
            Quaternion heading = RoadRotation(section, site);
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = side * 7.3f;
                FenceLine(section, parent, sheepDrive ? PickOr(farmFences, fence, ref random) : fence, _ => edge,
                    site - 28f, site + 33f, 1.05f);
            }

            for (int part = 0; part < 3; part++)
            {
                float z = site - 20f + part * 21f;
                int side = (part % 2 == 0 ? 1 : -1) * section.EventSide;
                Vector3 wall = Point(section, side * 3.17f, z);
                // The barricade keeps a simple box collider; what you see is a pile of rocks or a hay wagon.
                Conceal(Cube(sheepDrive ? "Stockyard pen" : "Quarry barricade", parent, wall + Vector3.up * .87f,
                    new Vector3(7.7f, 1.74f, 2.4f), timberMaterial, heading));
                for (int i = -1; i <= 1; i++)
                {
                    var spot = wall + heading * new Vector3(i * 2.5f, 0f, .2f);
                    var prefab = sheepDrive ? PickOr(clutter, crate, ref random)
                        : (i == 0 ? timber : Pick(bigRocks, ref random) ?? rock);
                    var piece = Prop(prefab, parent, spot, heading.eulerAngles.y + random.Range(-20f, 20f),
                        sheepDrive ? 1f : random.Range(.9f, 1.2f), false);
                    if (piece) Settle(section, piece, .15f);
                }
                foreach (int post in new[] { -1, 1 })
                    Cube("Barrier post", parent, wall + heading * new Vector3(post * 3.5f, .9f, -1.23f), new Vector3(.16f, 1.8f, .16f),
                        timberMaterial, heading, false);
                Cube("Reflective barrier", parent, wall + heading * new Vector3(0, 1.49f, -1.23f),
                    new Vector3(7.55f, .37f, .08f), chevron, heading, false);
                RoadText(side > 0 ? "<  " + (part + 1) : (part + 1) + "  >", parent,
                    Point(section, side * 3.2f, z - 1.35f) + Vector3.up * 1.48f, heading.eulerAngles.y, 3.1f, .85f, Color.black);
                DriveZone(section, parent, part, -side * 3.8f, z + 2f, 5f, false);
            }

            if (sheepDrive)
            {
                for (int i = 0; i < 6; i++)
                {
                    float x = section.EventSide * random.Range(9f, 17f);
                    _sheepSpawns.Add(new Pose(Point(section, x, site - 11f + i * 4.1f) + .28f * Vector3.up,
                        Quaternion.Euler(0, random.Range(0f, 360f), 0)));
                }
            }
        }

        private void DriveZone(JourneyRoute.Section section, Transform parent, int part, float x, float z, float width, bool jump,
            float depth = 5.4f)
        {
            DriveZoneAt(section, parent, part, Point(section, x, z) + Vector3.up * 1.5f, RoadRotation(section, z), width, jump, depth);
        }

        private void DriveZoneAt(JourneyRoute.Section section, Transform parent, int part, Vector3 position, Quaternion rotation,
            float width, bool jump, float depth = 5.4f)
        {
            var station = NewObject("Driving check " + (part + 1), parent);
            station.SetPositionAndRotation(position, rotation);
            var trigger = station.gameObject.AddComponent<BoxCollider>();
            trigger.size = new Vector3(width, jump ? 9f : 5f, depth);
            trigger.isTrigger = true;
            station.gameObject.AddComponent<JourneyDriveTrigger>().Configure(_challenges, section.Index, part, jump);
        }
    }
}
