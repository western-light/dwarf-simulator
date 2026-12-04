using System;
using System.Collections.Generic;
using DwarfSimulator.Car;
using DwarfSimulator.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Lobby
{
    // The start: crews gather on a paved town square around a fountain, walk to the car park next door and
    // drive out along a busy main street lined with shops before the road leaves for the countryside.
    // Course coordinates: x is the offset from the road axis (positive to the right), z the station along it.
    public sealed partial class ProceduralJourney
    {
        private const float TownBackZ = -110f;
        private const float TownStreetZ = 62f;
        private const float TownEndZ = 165f;
        private const float TownStreetHalfWidth = 8f;
        private const float SidewalkOuter = 12.5f;

        private const float SquareWest = -30f, SquareEast = 8.5f, SquareSouth = 6f, SquareNorth = TownStreetZ;
        private const float SquareCenterX = -10.5f, SquareCenterZ = 33f;
        private const float ParkingWest = 9.5f, ParkingEast = 33f;
        private const float ParkingCenterX = 21f, ParkingFrontZ = 50f;
        private const float TeamBayZ = 48f, TeamBayX = 13.2f, TeamBaySpacing = 3.6f;

        private static readonly Color32 Asphalt = new(78, 82, 88, 255);
        private static readonly Color32 Pavement = new(184, 174, 156, 255);
        private static readonly Color32 PavementDark = new(160, 150, 134, 255);
        private static readonly Color32 Sidewalk = new(176, 172, 164, 255);
        private static readonly Color32 Concrete = new(150, 147, 140, 255);

        private float TownGround(JourneyRoute.Section section, float offset, float z, float elevation, float road,
            float rolling, float ridge)
        {
            float distance = Mathf.Abs(offset);
            float flat = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(135f, 98f, distance)) *
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TownEndZ + 45f, TownEndZ + 8f, z)) *
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TownBackZ + 25f, TownBackZ + 60f, z));
            elevation = Mathf.Lerp(elevation, road, flat);
            // Wooded hills close the view behind the city hall.
            float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-48f, TownBackZ + 8f, z));
            return elevation + back * (10f + 26f * ridge + 9f * rolling);
        }

        private bool TryTownColor(float offset, float z, Vector3 point, out Color32 color)
        {
            color = default;
            float distance = Mathf.Abs(offset);
            float grain = .94f + .1f * Mathf.PerlinNoise(offset * .21f + 3.1f, z * .19f);
            if (z > TownEndZ + 6f || z < -16f) return false;
            if (z < SquareNorth && z >= SquareSouth - .5f)
            {
                if (offset >= SquareWest && offset <= SquareEast) color = Pavement;
                else if (offset > SquareEast && offset <= ParkingEast + 1f) color = Asphalt;
                else if (offset > SquareWest - 22f && offset < ParkingEast + 22f) color = Concrete;
                else return false;
            }
            else if (z < SquareSouth)
            {
                if (offset < -75f || offset > 55f) return false;
                color = PavementDark;
            }
            else if (distance <= TownStreetHalfWidth) color = Asphalt;
            else if (distance <= SidewalkOuter) color = Sidewalk;
            else if (distance <= 52f && z < TownEndZ) color = Concrete;
            else return false;
            color = (Color)color * grain;
            return true;
        }

        private void BuildTown(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            var town = NewObject("Town", parent);
            BuildSquare(section, town, ref random);
            BuildCarPark(section, town, ref random);
            BuildMainStreet(section, town, ref random);
            BuildTownBlocks(section, town, ref random);

            Sign("COAST ROAD", town, Point(section, 0f, TownEndZ + 4f), RoadRotation(section, TownEndZ + 4f).eulerAngles.y, 15f);
            SmallSign(town, Point(section, TownStreetHalfWidth + 2.4f, TownEndZ - 6f), RoadRotation(section, TownEndZ).eulerAngles.y,
                "LEAVING TOWN - DRIVE SAFE", new Color32(64, 104, 150, 255));

            // Countryside between the last houses and the first stage.
            for (float z = TownEndZ + 12f; z < section.End - 6f; z += 9f)
                foreach (int side in new[] { -1, 1 })
                {
                    float offset = side * random.Range(11f, 26f);
                    var tree = Grounded(section, Pick(forestTrees, ref random), town, offset, z + random.Range(-3f, 3f),
                        random.Range(0f, 360f), random.Range(.9f, 1.3f), false);
                    TrunkCollider(tree, true);
                    Grounded(section, Pick(undergrowth, ref random), town, side * random.Range(8f, 14f), z + 4f,
                        random.Range(0f, 360f), random.Range(.8f, 1.2f), false, false, .25f);
                }
            BuildSky(section, parent, ref random);
            AddFlock(section, parent, ref random);
        }

        // ---------------------------------------------------------------- square

        private void BuildSquare(JourneyRoute.Section section, Transform town, ref JourneyRandom random)
        {
            var square = NewObject("Town square", town);
            // Paving: alternating flagstones with a darker ring around the fountain.
            FlatPatch("Square paving", square, section, SquareWest, SquareEast, SquareSouth, SquareNorth, 3.2f, (x, z, i, j) =>
            {
                float ring = Vector2.Distance(new Vector2(x, z), new Vector2(SquareCenterX, SquareCenterZ));
                if (ring < 6.5f) return new Color32(206, 196, 176, 255);
                if (ring < 10f) return (i + j) % 2 == 0 ? new Color32(146, 136, 122, 255) : new Color32(160, 148, 132, 255);
                return (i + j) % 2 == 0 ? Pavement : new Color32(198, 188, 170, 255);
            });
            FlatPatch("Forecourt", square, section, SquareWest - 14f, ParkingEast + 6f, -12f, SquareSouth, 2.4f,
                (x, z, i, j) => (i + j) % 2 == 0 ? PavementDark : new Color32(150, 140, 125, 255));

            BuildFountain(section, square);

            // Benches facing the fountain, trees in planters at the diagonals and lamps around the edge.
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f + Mathf.PI / 8f;
                var at = Point(section, SquareCenterX + Mathf.Cos(angle) * 12.5f, SquareCenterZ + Mathf.Sin(angle) * 12.5f);
                var center = Point(section, SquareCenterX, SquareCenterZ);
                float face = Quaternion.LookRotation(Flat(center - at)).eulerAngles.y;
                if (i % 2 == 0) Prop(PickOr(cityTrees, Pick(forestTrees, ref random), ref random), square, at, random.Range(0f, 360f), 1f);
                else Prop(bench, square, at, face, 1.1f);
            }
            float yaw = RoadRotation(section, SquareCenterZ).eulerAngles.y;
            for (float z = SquareSouth + 4f; z < SquareNorth - 2f; z += 11f)
            {
                Prop(PickOr(streetLamps, lampPost, ref random), square, Point(section, SquareWest + 2f, z), yaw + 90f, 1f);
                Prop(PickOr(streetLamps, lampPost, ref random), square, Point(section, SquareEast - .8f, z + 5f), yaw - 90f, 1f);
            }

            // A small market along the west side.
            for (float z = SquareSouth + 9f; z < SquareNorth - 8f; z += 8.5f)
            {
                BuildCoveredStall(square, Point(section, SquareWest + 6.5f, z), yaw + 90f, 1.15f, ref random);
                Prop(PickOr(clutter, crate, ref random), square, Point(section, SquareWest + 4f, z + 3.2f), random.Range(0f, 360f), .9f);
            }

            // Café corner by the street: a food stand, tables and parasols.
            Prop(hotdogStand, square, Point(section, SquareCenterX + 6f, SquareNorth - 5f), yaw + 180f, 1f);
            for (int i = 0; i < 3; i++)
                Prop(PickOr(streetFurniture, bench, ref random), square, Point(section, SquareCenterX - 6f + i * 4f, SquareNorth - 9.5f),
                    yaw + random.Range(-20f, 20f), 1f);

            // Team banners between the square and the car park show crews where to go.
            for (int i = 0; i < JourneyTeams.TeamCount; i++)
            {
                int team = i + 1;
                Vector3 foot = Point(section, SquareEast + .2f, TeamStartZ(i) + 2.4f);
                Cube("Banner pole", square, foot + Vector3.up * 2.4f, new Vector3(.14f, 4.8f, .14f), Paint(new Color32(90, 70, 52, 255)),
                    Quaternion.Euler(0f, yaw, 0f));
                Cube("Team banner", square, foot + Vector3.up * 3.6f + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, -.6f),
                    new Vector3(.06f, 1.9f, 1.1f), Paint(JourneyTeams.TeamColor(team)), Quaternion.Euler(0f, yaw, 0f), false);
                GroundText("TEAM " + team, square, Point(section, SquareEast - 3.6f, TeamStartZ(i)), yaw + 90f, 3.2f,
                    JourneyTeams.TeamColor(team));
            }

            Prop(PickOr(banners, null, ref random), square, Point(section, SquareCenterX - 9f, SquareSouth + 2f), yaw, 1.3f);
            Prop(PickOr(banners, null, ref random), square, Point(section, SquareCenterX + 9f, SquareSouth + 2f), yaw, 1.3f);
            AddMotes(square, Point(section, SquareCenterX, SquareCenterZ) + Vector3.up * 2.2f, MoteKind.Butterflies, ref random);
            AddMotes(square, Point(section, SquareWest + 8f, SquareSouth + 10f) + Vector3.up * 1.6f, MoteKind.Butterflies, ref random);
        }

        private void BuildFountain(JourneyRoute.Section section, Transform parent)
        {
            Vector3 center = Point(section, SquareCenterX, SquareCenterZ);
            var stone = Paint(new Color32(176, 168, 154, 255));
            var basin = Disc("Fountain basin", parent, center + Vector3.up * .35f, new Vector3(9.5f, .35f, 9.5f), stone, true);
            Disc("Fountain water", parent, center + Vector3.up * .62f, new Vector3(8.6f, .03f, 8.6f), Glow(new Color(.35f, .7f, .82f), .25f), false);
            Disc("Fountain pedestal", parent, center + Vector3.up * 1.2f, new Vector3(1.8f, 1.2f, 1.8f), stone, true);
            Disc("Fountain bowl", parent, center + Vector3.up * 2.4f, new Vector3(3.6f, .18f, 3.6f), stone, false);
            Disc("Fountain spill", parent, center + Vector3.up * 2.56f, new Vector3(3.2f, .02f, 3.2f), Glow(new Color(.45f, .78f, .9f), .35f), false);
            var monument = Prop(statue, parent, center + Vector3.up * 2.6f, RoadRotation(section, SquareCenterZ).eulerAngles.y + 180f, .75f, false);
            if (monument) TrunkCollider(monument, false);
            var sparkle = new JourneyRandom(0x51A7E5u);
            AddMotes(parent, center + Vector3.up * 1.4f, MoteKind.Spores, ref sparkle);
            basin.name = "Fountain basin";
        }

        private GameObject Disc(string name, Transform parent, Vector3 position, Vector3 scale, Material material, bool solid)
        {
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = name;
            disc.transform.SetParent(parent, false);
            disc.transform.SetPositionAndRotation(position, Quaternion.identity);
            disc.transform.localScale = scale;
            disc.GetComponent<Renderer>().sharedMaterial = material;
            // A scaled capsule turns into a sphere; a convex hull of the cylinder keeps the real shape.
            Discard(disc.GetComponent<Collider>());
            if (solid)
            {
                var hull = disc.AddComponent<MeshCollider>();
                hull.sharedMesh = disc.GetComponent<MeshFilter>().sharedMesh;
                hull.convex = true;
            }
            else disc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            return disc;
        }

        // ---------------------------------------------------------------- car park

        private static float TeamStartZ(int index) => 25f + index * 6.5f;

        private void BuildCarPark(JourneyRoute.Section section, Transform town, ref JourneyRandom random)
        {
            var lot = NewObject("Car park", town);
            FlatPatch("Car park surface", lot, section, ParkingWest, ParkingEast, SquareSouth, SquareNorth, 4f,
                (x, z, i, j) => (i * 7 + j * 3) % 5 == 0 ? new Color32(84, 88, 95, 255) : Asphalt);
            float yaw = RoadRotation(section, TeamBayZ).eulerAngles.y;
            var white = Paint(new Color32(232, 230, 220, 255));

            // Rows of bays: the crews' row at the front (nothing in their way), parked cars further back.
            foreach (float row in new[] { TeamBayZ, 30f, 17f })
            {
                for (int i = 0; i <= 6; i++)
                {
                    float x = TeamBayX - TeamBaySpacing * .5f + i * TeamBaySpacing;
                    Cube("Bay line", lot, Point(section, x, row) + Vector3.up * .05f, new Vector3(.13f, .04f, 5.2f), white,
                        RoadRotation(section, row), false);
                }
            }
            for (int i = 0; i < JourneyTeams.TeamCount; i++)
            {
                int team = i + 1;
                Color color = JourneyTeams.TeamColor(team);
                float x = TeamBayX + i * TeamBaySpacing;
                Cube("Bay colour", lot, Point(section, x, TeamBayZ - 2.5f) + Vector3.up * .05f,
                    new Vector3(TeamBaySpacing - .5f, .04f, .3f), Paint(color), RoadRotation(section, TeamBayZ), false);
                GroundText(team.ToString(), lot, Point(section, x, TeamBayZ - 1.2f), yaw, 1.5f, color);
            }
            GroundText("EXIT", lot, Point(section, ParkingCenterX, SquareNorth - 4f), yaw, 4f, Color.white);
            GroundText("^", lot, Point(section, ParkingCenterX, SquareNorth - 7f), yaw, 3f, Color.white);

            for (int row = 0; row < 2; row++)
            {
                float z = row == 0 ? 30f : 17f;
                for (int i = 0; i < 6; i++)
                {
                    if (random.Range(0, 100) > 72) continue;
                    float x = TeamBayX + i * TeamBaySpacing;
                    float face = yaw + (random.Range(0, 2) == 0 ? 0f : 180f);
                    ParkedCar(section, lot, x, z, face, ref random);
                }
            }

            // Bollards separate the square from the car park but let people through.
            var post = Paint(new Color32(66, 70, 76, 255));
            for (float z = SquareSouth + 2f; z < SquareNorth - 1f; z += 3.2f)
                Cube("Bollard", lot, Point(section, ParkingWest - .4f, z) + Vector3.up * .45f, new Vector3(.24f, .9f, .24f), post,
                    RoadRotation(section, z));
            // A low wall closes the back and the far side.
            var wall = Paint(new Color32(140, 128, 112, 255));
            Cube("Car park wall", lot, Point(section, ParkingCenterX + 1f, SquareSouth - .4f) + Vector3.up * .5f,
                new Vector3(ParkingEast - ParkingWest + 2f, 1f, .5f), wall, RoadRotation(section, SquareSouth));
            for (float z = SquareSouth; z < SquareNorth - 6f; z += 8f)
            {
                Cube("Car park wall", lot, Point(section, ParkingEast + .6f, z + 4f) + Vector3.up * .5f, new Vector3(.5f, 1f, 8f), wall,
                    RoadRotation(section, z + 4f));
                if (cityTrees is { Length: > 0 })
                    Prop(Pick(cityTrees, ref random), lot, Point(section, ParkingEast + 2.6f, z + 4f), random.Range(0f, 360f), 1f);
            }
            Prop(PickOr(streetLamps, lampPost, ref random), lot, Point(section, ParkingWest + 1f, TeamBayZ + 6f), yaw, 1f);
            Prop(PickOr(streetLamps, lampPost, ref random), lot, Point(section, ParkingEast - 1f, TeamBayZ + 6f), yaw, 1f);
        }

        private void ParkedCar(JourneyRoute.Section section, Transform parent, float x, float z, float yaw, ref JourneyRandom random)
        {
            var car = Prop(Pick(parkedCars, ref random), parent, Point(section, x, z), yaw, 1f);
            if (!car) return;
            Settle(section, car, 0f);
            BoxCollider(car, .95f);
        }

        // ---------------------------------------------------------------- main street

        private void BuildMainStreet(JourneyRoute.Section section, Transform town, ref JourneyRandom random)
        {
            var street = NewObject("Main street", town);
            var white = Paint(new Color32(236, 234, 226, 255));
            // Zebra crossings at both ends of the shopping street.
            foreach (float z in new[] { TownStreetZ + 4f, 128f })
            {
                for (float x = -TownStreetHalfWidth + 1f; x < TownStreetHalfWidth - .5f; x += 1.4f)
                    Cube("Crossing stripe", street, Point(section, x, z) + Vector3.up * .05f, new Vector3(.7f, .04f, 3.2f), white,
                        RoadRotation(section, z), false);
            }

            for (float z = TownStreetZ + 6f; z < TownEndZ - 4f; z += 8f)
            {
                float yaw = RoadRotation(section, z).eulerAngles.y;
                foreach (int side in new[] { -1, 1 })
                {
                    // The corner by the car park stays clear: that is where the crews pull out.
                    if (side > 0 && z < TownStreetZ + 18f) continue;
                    float x = side * (TownStreetHalfWidth + 1.3f);
                    int slot = Mathf.RoundToInt(z / 8f) % 4;
                    if (slot == 0) Prop(PickOr(streetLamps, lampPost, ref random), street, Point(section, x, z), yaw - side * 90f, 1f);
                    else if (slot == 2 && cityTrees is { Length: > 0 })
                        Prop(Pick(cityTrees, ref random), street, Point(section, side * (TownStreetHalfWidth + 2.2f), z),
                            random.Range(0f, 360f), random.Range(.9f, 1.1f));
                    else if (random.Range(0, 100) < 70)
                        Prop(Pick(streetFurniture, ref random), street, Point(section, side * (TownStreetHalfWidth + 2.6f), z),
                            yaw - side * 90f, 1f);
                }
            }
            Prop(busStop, street, Point(section, -(TownStreetHalfWidth + 2.3f), 104f), RoadRotation(section, 104f).eulerAngles.y + 90f, 1f);

            // Parked cars along the kerb make the street feel lived in and give drivers something to dodge.
            for (float z = 92f; z < TownEndZ - 12f; z += 15f)
                foreach (int side in new[] { -1, 1 })
                    if (random.Range(0, 100) < 45)
                        ParkedCar(section, street, side * (TownStreetHalfWidth - 1.3f), z + random.Range(-3f, 3f),
                            RoadRotation(section, z).eulerAngles.y + (side > 0 ? 0f : 180f), ref random);

            // Road works on the pavement near the end of town.
            for (int i = 0; i < 5; i++)
                Prop(Pick(roadWorks, ref random), street, Point(section, TownStreetHalfWidth + .6f, 140f + i * 2.2f),
                    RoadRotation(section, 140f).eulerAngles.y + random.Range(-15f, 15f), 1f, false);
        }

        // ---------------------------------------------------------------- buildings

        private void BuildTownBlocks(JourneyRoute.Section section, Transform town, ref JourneyRandom random)
        {
            var blocks = NewObject("Buildings", town);
            var shops = cityShops is { Length: > 0 } ? cityShops : cityBuildings;
            var homes = Merge(cityBuildings, cityShops);
            var towers = cityOffices is { Length: > 0 } ? cityOffices : cityBuildings;

            // City hall closes the square; shops and apartments complete the back row.
            float hallWidth = 0f;
            if (cityHall)
            {
                var hall = Frontage(section, cityHall, blocks, SquareCenterX, SquareSouth - 4f, 0f, out hallWidth, out _);
                if (hall) BoxCollider(hall, .98f);
            }
            Row(section, blocks, homes, SquareCenterX - hallWidth * .5f - 1f, -78f, SquareSouth - 4f, true, 0f, ref random);
            Row(section, blocks, shops, SquareCenterX + hallWidth * .5f + 1f, 58f, SquareSouth - 4f, true, 0f, ref random);
            Row(section, blocks, towers, -95f, 75f, -34f, true, 0f, ref random, 6f);

            // Square and car park sides.
            Row(section, blocks, shops, SquareSouth, SquareNorth - 3f, SquareWest - 2.5f, false, 90f, ref random);
            Row(section, blocks, homes, SquareSouth, SquareNorth - 3f, ParkingEast + 6.5f, false, -90f, ref random);

            // Main street frontages, then a taller second row for the skyline.
            Row(section, blocks, Merge(shops, homes), TownStreetZ + 4f, TownEndZ - 2f, -(SidewalkOuter + 1f), false, 90f, ref random);
            Row(section, blocks, Merge(shops, homes), TownStreetZ + 16f, TownEndZ - 2f, SidewalkOuter + 1f, false, -90f, ref random);
            Row(section, blocks, towers, TownStreetZ + 2f, TownEndZ + 6f, -46f, false, 90f, ref random, 4f);
            Row(section, blocks, towers, TownStreetZ + 6f, TownEndZ + 6f, 50f, false, -90f, ref random, 4f);
        }

        private static GameObject[] Merge(GameObject[] first, GameObject[] second)
        {
            if (first is not { Length: > 0 }) return second;
            if (second is not { Length: > 0 }) return first;
            var merged = new GameObject[first.Length + second.Length];
            first.CopyTo(merged, 0);
            second.CopyTo(merged, first.Length);
            return merged;
        }

        // Fills a straight line with buildings packed side by side, each one's front flush with the line.
        // across == false: the line runs along the road at a fixed offset; true: across the road at a fixed station.
        private void Row(JourneyRoute.Section section, Transform parent, GameObject[] pool, float from, float to, float line,
            bool across, float facing, ref JourneyRandom random, float gap = 1.2f)
        {
            if (pool is not { Length: > 0 }) return;
            float direction = Mathf.Sign(to - from);
            float cursor = from;
            for (int guard = 0; guard < 40 && (to - cursor) * direction > 3f; guard++)
            {
                var prefab = Pick(pool, ref random);
                if (!prefab) continue;
                if (!TryMeasure(prefab, out var size)) continue;
                float width = size.x;
                if ((to - cursor) * direction < width * .8f) break;
                float middle = cursor + direction * width * .5f;
                float offset = across ? middle : line;
                float z = across ? line : middle;
                var building = Frontage(section, prefab, parent, offset, z, facing, out _, out _);
                if (building) StackFloors(building, BoxCollider(building, .97f), ref random);
                cursor += direction * (width + gap + random.Range(0f, 1.5f));
            }
        }

        // Shops are a single storey: like the original city, flats are stacked on top of most of them.
        private void StackFloors(GameObject shop, UnityEngine.BoxCollider box, ref JourneyRandom random)
        {
            if (cityApartments is not { Length: > 0 } || !shop.name.Contains("Shop")) return;
            int floors = random.Range(0, 3);
            if (floors == 0) return;
            var storey = Pick(cityApartments, ref random);
            if (!storey || !TryMeasure(storey, out var size)) return;
            Vector3 pivot = shop.transform.position + Vector3.up * ShopStoreyHeight;
            for (int i = 0; i < floors; i++)
            {
                var floor = Prop(storey, shop.transform.parent, pivot, 0f, 1f, false);
                if (!floor) return;
                floor.transform.rotation = shop.transform.rotation;
                pivot += Vector3.up * size.y;
            }
            // One box covers the whole block so nobody climbs into the gap between floors.
            if (!box) return;
            float extra = (ShopStoreyHeight + floors * size.y) / Mathf.Max(.01f, shop.transform.lossyScale.y) - box.size.y;
            if (extra <= 0f) return;
            box.size += Vector3.up * extra;
            box.center += Vector3.up * extra * .5f;
        }

        private const float ShopStoreyHeight = 3f;

        private readonly Dictionary<GameObject, Vector3> _footprints = new();
        private readonly Dictionary<GameObject, Bounds> _localBounds = new();

        // Width (x), height (y) and depth (z) of a prefab in its own heading.
        private bool TryMeasure(GameObject prefab, out Vector3 size)
        {
            if (_footprints.TryGetValue(prefab, out size)) return size != Vector3.zero;
            size = Vector3.zero;
            if (TryLocalBounds(prefab, out var bounds)) size = bounds.size;
            _footprints[prefab] = size;
            return size != Vector3.zero;
        }

        private bool TryLocalBounds(GameObject prefab, out Bounds bounds)
        {
            if (_localBounds.TryGetValue(prefab, out bounds)) return bounds.size != Vector3.zero;
            bounds = default;
            bool found = false;
            var meshes = prefab.GetComponentsInChildren<MeshFilter>(true);
            var root = prefab.transform;
            // Bounds in the prefab's own frame, ignoring its world placement and the corrective root rotation.
            var toRoot = Matrix4x4.TRS(Vector3.zero, root.localRotation, root.localScale) * root.worldToLocalMatrix;
            foreach (var filter in meshes)
            {
                if (!filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out _)) continue;
                var matrix = toRoot * filter.transform.localToWorldMatrix;
                var local = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
                    if (!found) bounds = new Bounds(point, Vector3.zero);
                    else bounds.Encapsulate(point);
                    found = true;
                }
            }
            if (!found) bounds = default;
            _localBounds[prefab] = bounds;
            return found;
        }

        // Places a building so the middle of its front face (local +Z) sits on the given course point,
        // facing `facing` degrees from the road heading (0 = down the road, 90 = towards +x... i.e. to the right).
        private GameObject Frontage(JourneyRoute.Section section, GameObject prefab, Transform parent, float offset, float z,
            float facing, out float width, out float depth)
        {
            width = depth = 0f;
            if (!prefab || !TryLocalBounds(prefab, out var bounds)) return null;
            width = bounds.size.x;
            depth = bounds.size.z;
            float yaw = RoadRotation(section, z).eulerAngles.y + facing;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 front = Point(section, offset, z);
            Vector3 pivot = front - rotation * new Vector3(bounds.center.x, 0f, bounds.max.z);
            pivot.y = front.y - bounds.min.y - .05f;
            var building = Prop(prefab, parent, pivot, yaw, 1f);
            if (building) Settle(section, building, .12f);
            return building;
        }

        // A thin coloured patchwork lying a few centimetres above the ground (paving, car park surface).
        private void FlatPatch(string name, Transform parent, JourneyRoute.Section section, float west, float east, float south,
            float north, float cell, Func<float, float, int, int, Color32> paint)
        {
            int columns = Mathf.Max(1, Mathf.RoundToInt((east - west) / cell));
            int rows = Mathf.Max(1, Mathf.RoundToInt((north - south) / cell));
            float cx = (east - west) / columns, cz = (north - south) / rows;
            var vertices = new List<Vector3>(columns * rows * 4);
            var colors = new List<Color32>(vertices.Capacity);
            var triangles = new List<int>(columns * rows * 6);
            var normals = new List<Vector3>(vertices.Capacity);
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < columns; i++)
                {
                    float x0 = west + i * cx, z0 = south + j * cz;
                    var color = paint(x0 + cx * .5f, z0 + cz * .5f, i, j);
                    int index = vertices.Count;
                    const float gap = .04f;
                    vertices.Add(Point(section, x0 + gap, z0 + gap) + Vector3.up * .035f);
                    vertices.Add(Point(section, x0 + gap, z0 + cz - gap) + Vector3.up * .035f);
                    vertices.Add(Point(section, x0 + cx - gap, z0 + gap) + Vector3.up * .035f);
                    vertices.Add(Point(section, x0 + cx - gap, z0 + cz - gap) + Vector3.up * .035f);
                    for (int k = 0; k < 4; k++)
                    {
                        colors.Add(color);
                        normals.Add(Vector3.up);
                    }
                    AddQuad(triangles, index, index + 1, index + 2, index + 3);
                }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            _generatedAssets.Add(mesh);
            var patch = NewObject(name, parent).gameObject;
            patch.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = patch.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = terrainMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------------------------------------------------------------- crews

        private void PlaceCrews(JourneyRoute.Section town)
        {
            var teams = GetComponent<JourneyTeams>();
            for (int i = 0; i < cars.Length; i++)
            {
                int team = i + 1;
                var car = cars[i];
                car.JourneyTeam = team;
                float x = TeamBayX + i * TeamBaySpacing;
                var position = Point(town, x, TeamBayZ) + Vector3.up * .55f;
                Quaternion rotation = RoadRotation(town, TeamBayZ);
                car.transform.SetPositionAndRotation(position, rotation);
                car.GetComponent<Rigidbody>().position = position;
                car.GetComponent<Rigidbody>().rotation = rotation;

                // Crews start on the square, facing their car across the bollards.
                float startZ = TeamStartZ(i);
                for (int seat = 0; seat < JourneyTeams.PlayersPerTeam; seat++)
                {
                    var spawn = Point(town, SquareEast - 5.5f, startZ + (seat == 0 ? -.95f : .95f)) + Vector3.up * .16f;
                    teams.SetStart(i * JourneyTeams.PlayersPerTeam + seat, spawn,
                        Quaternion.LookRotation(Flat(position - spawn)));
                }

                var color = JourneyTeams.TeamColor(team);
                var plate = NewObject("Crew plate", car.transform);
                plate.localPosition = new Vector3(0, 1.6f, 0);
                plate.gameObject.AddComponent<PlayerNameBillboard>();
                RoadText($"TEAM {team}", plate, plate.position, 0f, 2.9f, .44f, color);
            }
        }
    }
}
