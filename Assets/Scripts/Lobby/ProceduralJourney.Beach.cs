using TMPro;
using UnityEngine;

namespace DwarfSimulator.Lobby
{
    // The finish: the road rolls down to Sunset Beach, crews park beside the finish fire and the party is on the sand.
    public sealed partial class ProceduralJourney
    {
        private void BuildBeach(JourneyRoute.Section section, Transform parent, int checkpoint, ref JourneyRandom random)
        {
            float finishZ = section.Start + 66f;
            var finish = NewObject("Sunset Beach", parent);
            Sign("SUNSET BEACH", finish, Point(section, 0, finishZ - 22f), RoadRotation(section, finishZ - 22f).eulerAngles.y, 14f);
            BuildCampSite(section, finish, checkpoint, finishZ, 1, "Sunset Beach", true, ref random);

            float yaw = RoadRotation(section, finishZ).eulerAngles.y;
            // Snack kiosks and benches on the other side of the road.
            BuildCoveredStall(finish, Point(section, -(RoadHalfWidth(section, finishZ) + 7f), finishZ - 4f), yaw + 90f, 1.3f, ref random);
            BuildCoveredStall(finish, Point(section, -(RoadHalfWidth(section, finishZ) + 7.5f), finishZ + 6f), yaw + 90f, 1.1f, ref random);
            Prop(bench, finish, Point(section, -(RoadHalfWidth(section, finishZ) + 3f), finishZ + 12f), yaw + 90f, 1.2f);
            Prop(bench, finish, Point(section, -(RoadHalfWidth(section, finishZ) + 3f), finishZ - 12f), yaw + 90f, 1.2f);
            foreach (int side in new[] { -1, 1 })
            {
                var tree = Grounded(section, palm, finish, side * (RoadHalfWidth(section, finishZ) + 2.2f), finishZ + 18f,
                    random.Range(0f, 360f), 1.6f, false);
                TrunkCollider(tree, true);
                tree = Grounded(section, palm, finish, side * (RoadHalfWidth(section, finishZ) + 2.6f), finishZ - 36f,
                    random.Range(0f, 360f), 1.4f, false);
                TrunkCollider(tree, true);
            }

            // Sunbeds, parasols and toys on the sand above the waterline, palms further back.
            var sand = NewObject("Beach life", parent);
            for (int i = 0; i < 70; i++)
            {
                float z = random.Range(section.Start + 15f, section.End - 10f);
                int side = random.Range(0, 2) * 2 - 1;
                float offset = side * random.Range(RoadHalfWidth(section, z) + 4f, 70f);
                if (Mathf.Abs(z - finishZ) < 30f && (side > 0 || z > finishZ + 12f) && Mathf.Abs(offset) < 45f) continue;
                var at = Point(section, offset, z);
                if (at.y < SeaLevel + .5f) continue;
                bool shade = i % 3 == 0;
                var prefab = shade ? palm : PickOr(beachProps, Pick(beach, ref random), ref random);
                var placed = Prop(prefab, sand, at, random.Range(0f, 360f), shade ? random.Range(1.1f, 1.6f) : 1f, shade);
                if (!placed) continue;
                Settle(section, placed, .06f);
                if (shade) TrunkCollider(placed, true);
            }

            BuildPodium(section, finish, -(RoadHalfWidth(section, finishZ) + 11f), finishZ + 22f, yaw - 90f);

            AddFlock(section, parent, ref random);
            BuildBeachPier(section, parent, ref random);
            BuildSky(section, parent, ref random);
            for (int i = 0; i < 3; i++)
                AddMotes(parent, Point(section, random.Range(-30f, 30f), section.Start + random.Range(20f, 120f)) + Vector3.up * 1.6f,
                    MoteKind.Butterflies, ref random);
        }

        // Three steps facing the road; JourneyPodium raises each crew's flag and name in the order they finished.
        private void BuildPodium(JourneyRoute.Section section, Transform parent, float offset, float z, float yaw)
        {
            var root = NewObject("Podium", parent);
            Vector3 center = Point(section, offset, z);
            center.y = Mathf.Max(center.y, SeaLevel + .6f);
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            var stone = Paint(new Color32(236, 228, 210, 255));
            var trim = Paint(new Color32(61, 110, 104, 255));
            var pole = Paint(new Color32(122, 91, 65, 255));
            var cloth = Paint(Color.white);
            var gold = new Color32(255, 205, 64, 255);
            // Place 1 in the middle, 2 on its left, 3 on its right (as seen from the road).
            float[] across = { 0f, -2.6f, 2.6f };
            float[] heights = { 1.5f, 1f, .6f };
            string[] numbers = { "1", "2", "3" };
            var flags = new Renderer[3];
            var labels = new TMP_Text[3];
            Cube("Podium base", root, center + Vector3.down * .3f, new Vector3(9f, .7f, 4.4f), trim, facing);
            for (int place = 0; place < 3; place++)
            {
                float h = heights[place];
                Vector3 step = center + facing * new Vector3(across[place], 0f, 0f);
                Cube("Podium step " + numbers[place], root, step + Vector3.up * (h * .5f), new Vector3(2.5f, h, 2.6f), stone, facing);
                // A half step in front so gnomes can hop up.
                Cube("Podium stair", root, step + facing * new Vector3(0f, h * .25f, -1.75f), new Vector3(1.6f, h * .5f, .9f),
                    stone, facing);
                RoadText(numbers[place], root, step + facing * new Vector3(0f, h * .55f, -1.32f), yaw, 1.2f, Mathf.Min(.9f, h * .8f),
                    place == 0 ? (Color)gold : trim.color);
                Vector3 top = step + Vector3.up * h;
                Cube("Flag pole", root, top + facing * new Vector3(0f, 1.6f, 1.05f), new Vector3(.12f, 3.2f, .12f), pole, facing, false);
                var flag = Cube("Team flag", root, top + facing * new Vector3(.62f, 2.75f, 1.05f), new Vector3(1.1f, .7f, .05f), cloth,
                    facing, false);
                flags[place] = flag.GetComponent<Renderer>();
                labels[place] = RoadText("?", root, top + facing * new Vector3(0f, 3.55f, 1.0f), yaw, 2.2f, .45f, Color.white);
            }
            Sign("PODIUM", root, center + facing * new Vector3(0f, 0f, 3.4f), yaw, 6f);
            var lights = Glow(new Color(1f, .85f, .45f), 2f);
            for (int i = -1; i <= 1; i += 2)
                Cube("Podium lamp", root, center + facing * new Vector3(i * 4.9f, .55f, -1.6f), new Vector3(.3f, .3f, .3f), lights, facing, false);
            root.gameObject.AddComponent<JourneyPodium>().Configure(_challenges, flags, labels);
        }

        private void BuildBeachPier(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            var pier = NewObject("Pier", parent);
            var wood = Paint(new Color32(153, 113, 78, 255));
            var saltwood = Paint(new Color32(184, 145, 105, 255));
            float start = section.Start + 113f;
            for (int i = 0; i < 31; i++)
            {
                float z = start + i * 1.48f;
                Vector3 deck = Point(section, -30f, z);
                deck.y = Mathf.Max(.54f, deck.y + .1f);
                Quaternion heading = RoadRotation(section, z);
                Cube("Boardwalk plank", pier, deck, new Vector3(3.9f, .19f, 1.46f), i % 4 == 0 ? wood : saltwood, heading);
                if (i % 4 != 0) continue;
                foreach (int side in new[] { -1, 1 })
                    Cube("Pier piling", pier, deck + heading * new Vector3(side * 1.78f, -1.05f, 0), new Vector3(.35f, 3f, .35f), wood, heading);
            }
            Vector3 end = Point(section, -30f, start + 46f);
            end.y = Mathf.Max(.54f, end.y + .1f);
            Prop(rowboat, pier, end + RoadRotation(section, start + 46f) * new Vector3(3.2f, -.75f, 0f), random.Range(0f, 360f), 1f, false);
        }
    }
}
