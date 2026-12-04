using DwarfSimulator.Car;
using DwarfSimulator.Player;
using UnityEngine;

namespace DwarfSimulator.Lobby
{
    // Campfire checkpoints: a levelled clearing beside the road with one parking bay per crew, a fire ringed by
    // tents and seats, and the upgrade caches. Everything is laid out relative to the road edge so nothing overlaps.
    public sealed partial class ProceduralJourney
    {
        private const float CampHalfLength = 20f;
        private const float CampDepth = 30f;
        private const float BaySpacing = 3.5f;
        private const float BayOffset = 3.1f;
        private const float FireOffset = 18f;

        private static float CampZ(JourneyRoute.Section section) => section.EventZ - 86f;
        private static int CampSide(JourneyRoute.Section section) => -section.EventSide;

        // Course offset of a point measured from the road edge on the camp side.
        private float CampOffset(JourneyRoute.Section section, float fromEdge, float z) =>
            CampSide(section) * (RoadHalfWidth(section, z) + fromEdge);

        private void ApplyCampPad(JourneyRoute.Section section, float offset, float z, ref float elevation, ref GroundHint hint)
        {
            float along = Mathf.Abs(z - CampZ(section));
            if (along > CampHalfLength + 70f) return;
            float edge = RoadHalfWidth(section, z);
            float lateral = offset * CampSide(section) - edge;
            if (lateral < -edge || lateral > CampDepth + 70f) return;
            float target = MainRoadHeight(section, z) + .03f;
            // The clearing blends out over a distance that grows with the height it has to cut or fill.
            float apron = 10f + Mathf.Abs(target - elevation) * 1.4f;
            if (along > CampHalfLength + apron || lateral > CampDepth + apron) return;
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CampHalfLength + apron, CampHalfLength, along)) *
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CampDepth + apron, CampDepth, lateral));
            elevation = Mathf.Lerp(elevation, target, weight);
            // Gravel exactly under the parking bays, trampled ground around the fire.
            float bays = Mathf.Abs(z - (CampZ(section) - 8f));
            float gravel = Mathf.InverseLerp(.2f, 1f, lateral) * Mathf.InverseLerp(BayOffset + BaySpacing * 3.5f + 1.2f,
                BayOffset + BaySpacing * 3.5f, lateral) * Mathf.InverseLerp(4.4f, 3.2f, bays);
            float trodden = Mathf.InverseLerp(10f, 5f, Vector2.Distance(new Vector2(lateral, z),
                new Vector2(FireOffset, CampZ(section) + 5f)));
            hint.Camp = Mathf.Max(hint.Camp, Mathf.Max(gravel * .95f, trodden * .6f) * weight);
        }

        private bool InsideCamp(JourneyRoute.Section section, float offset, float z, float margin)
        {
            if (section.Event == RoadEvent.None) return false;
            if (Mathf.Abs(z - CampZ(section)) > CampHalfLength + 3f + margin) return false;
            float lateral = offset * CampSide(section) - RoadHalfWidth(section, z);
            return lateral > -1f - margin && lateral < CampDepth + 2f + margin;
        }

        private void BuildCountryCamp(JourneyRoute.Section section, Transform parent, ref JourneyRandom random)
        {
            float z = CampZ(section);
            string label = JourneyChallengeBoard.Title(section.Event) + " Camp";
            var camp = NewObject("Camp - " + label, parent);
            BuildCampSite(section, camp, section.Index, z, CampSide(section), label, false, ref random);
        }

        // Shared by the countryside camps and the finish on the beach.
        private void BuildCampSite(JourneyRoute.Section section, Transform camp, int checkpoint, float z, int side,
            string label, bool finish, ref JourneyRandom random)
        {
            Quaternion heading = RoadRotation(section, z);
            float yaw = heading.eulerAngles.y;
            float Edge(float fromEdge, float station) => side * (RoadHalfWidth(section, station) + fromEdge);

            // Parking bays, nearest the road, one per crew in team order.
            float bayZ = z - 8f;
            var parking = NewObject("Vehicle recovery", camp);
            parking.SetPositionAndRotation(Point(section, Edge(BayOffset + BaySpacing * 1.5f, bayZ), bayZ) + Vector3.up * .55f, heading);
            var bays = new Transform[JourneyTeams.TeamCount];
            var line = Paint(new Color32(236, 232, 214, 255));
            for (int i = 0; i <= JourneyTeams.TeamCount; i++)
            {
                float across = BayOffset - BaySpacing * .5f + i * BaySpacing;
                Cube("Bay line", camp, Point(section, Edge(across, bayZ), bayZ) + Vector3.up * .04f,
                    new Vector3(.14f, .05f, 5.4f), line, heading, false);
            }
            for (int i = 0; i < JourneyTeams.TeamCount; i++)
            {
                int team = i + 1;
                float across = BayOffset + i * BaySpacing;
                var bay = NewObject($"Team {team} bay", parking);
                bay.SetPositionAndRotation(Point(section, Edge(across, bayZ), bayZ) + Vector3.up * .55f, heading);
                bays[i] = bay;
                Color color = JourneyTeams.TeamColor(team);
                Cube("Bay colour", camp, Point(section, Edge(across, bayZ - 2.5f), bayZ - 2.5f) + Vector3.up * .04f,
                    new Vector3(BaySpacing - .5f, .05f, .3f), Paint(color), heading, false);
                GroundText(team.ToString(), camp, Point(section, Edge(across, bayZ - 1.4f), bayZ - 1.4f), yaw, 1.4f, color);
            }

            // The fire and its ring of seats.
            Vector3 firePosition = Point(section, Edge(finish ? 12f : FireOffset, z + 5f), z + 5f);
            var fire = Prop(campfire, camp, firePosition, 0f, 1f);
            var spawns = new Transform[8];
            for (int i = 0; i < spawns.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / spawns.Length + .2f;
                var spot = NewObject("Respawn point", camp);
                Vector3 at = firePosition + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 4.4f;
                at.y = GroundHeight(section, at) + .15f;
                spot.SetPositionAndRotation(at, Quaternion.LookRotation(Flat(firePosition - at)));
                spawns[i] = spot;
            }
            if (fire)
            {
                var checkpointView = fire.GetComponent<CampfireCheckpoint>();
                checkpointView.Configure(checkpoint, label, parking, finish, finish ? 16f : 10f, bays, spawns);
                checkpointView.ActivationBlock = player => _challenges.MissingObjective(player.JourneyTeam, checkpoint);
            }
            var stone = Paint(new Color32(120, 116, 110, 255));
            for (int i = 0; i < 9; i++)
            {
                float angle = i * Mathf.PI * 2f / 9f;
                Cube("Fire ring stone", camp, firePosition + new Vector3(Mathf.Cos(angle) * 1.35f, .1f, Mathf.Sin(angle) * 1.35f),
                    new Vector3(.45f, .28f, .38f), stone, Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f), false);
            }
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Mathf.PI * 2f / 3f + .5f;
                Vector3 seat = firePosition + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 3.1f;
                float face = Quaternion.LookRotation(Flat(firePosition - seat)).eulerAngles.y;
                // The long side of each bench is tangent to the ring.
                var log = Prop(bench, camp, seat, face, 1f);
                if (log) Settle(section, log, .05f);
            }

            if (!finish)
            {
                // Tents on the far side of the fire, each opening towards it.
                foreach (var (across, station, size) in new[] { (24f, z - 3f, .95f), (26f, z + 5f, 1.12f), (24f, z + 13f, .95f) })
                {
                    Vector3 at = Point(section, Edge(across, station), station);
                    float face = Quaternion.LookRotation(Flat(firePosition - at)).eulerAngles.y;
                    var placed = Prop(tent, camp, at, face, size);
                    if (placed) Settle(section, placed, .05f);
                }

                // Each crew finds its upgrade cache right behind its parking bay.
                for (int i = 0; i < JourneyTeams.TeamCount; i++)
                {
                    float station = bayZ - 5.2f;
                    NewObject("Upgrade cache", camp).gameObject.AddComponent<LootSpawnPoint>().Configure(
                        Point(section, Edge(BayOffset + i * BaySpacing, station), station) + Vector3.up * .1f,
                        (int)((section.DecorationSeed + (uint)i) % (uint)Mathf.Max(1, CarUpgradeCatalog.Count)) + 1);
                }

                // Camp life: a supply corner, lanterns by the tents and a banner at the entrance.
                foreach (var (across, station) in new[] { (14.5f, z + 12f), (12.5f, z + 15.5f), (16.5f, z + 16.5f),
                             (10.5f, z + 11f), (21f, z - 7f), (21.5f, z + 17f) })
                {
                    var placed = Prop(PickOr(campProps, crate, ref random), camp, Point(section, Edge(across, station), station),
                        random.Range(0f, 360f), 1f);
                    if (placed) Settle(section, placed, .03f);
                }
                Prop(lampPost, camp, Point(section, Edge(.9f, z - CampHalfLength + 2f), z - CampHalfLength + 2f), yaw, 1f);
                Prop(lampPost, camp, Point(section, Edge(.9f, z + CampHalfLength - 2f), z + CampHalfLength - 2f), yaw, 1f);
                SmallSign(camp, Point(section, Edge(1.2f, z - CampHalfLength - 4f), z - CampHalfLength - 4f), yaw,
                    "CAMP  " + label.ToUpperInvariant(), new Color32(126, 84, 52, 255));

                // A low fence closes the back of the clearing without blocking the view.
                FenceLine(section, camp, PickOr(farmFences, fence, ref random), station => Edge(CampDepth - .5f, station),
                    z - CampHalfLength + 2f, z + CampHalfLength - 2f, .9f);
            }

            // Keep trees and rocks out of the clearing.
            _clearings.Add(new Vector3(Edge(CampDepth * .5f, z), z, CampHalfLength + 6f));
            _clearings.Add(new Vector3(Edge(CampDepth * .5f, z - 12f), z - 12f, 16f));
            _clearings.Add(new Vector3(Edge(CampDepth * .5f, z + 12f), z + 12f, 16f));
        }
    }
}
