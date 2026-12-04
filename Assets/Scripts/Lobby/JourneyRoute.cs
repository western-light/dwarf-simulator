using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("DwarfSimulator.Interaction.Tests")]

namespace DwarfSimulator.Lobby
{
    internal enum JourneyBiome { City, Farmland, Forest, Mountain, Coast, Beach }

    internal enum RoadEvent
    {
        None, LoggingGate, Floodgate, RavineJump, QuarrySlalom, SheepDrive, RopeBridge, LanternHunt, MushroomBounce,
        Drawbridge
    }

    // An alternative route that leaves the main road and rejoins it further on.
    internal enum ForkKind { None, RopeShortcut, LogTrail, CliffLedge }

    // A side trail that leads nowhere useful... or to something worth the detour.
    internal enum SpurKind { None, Nothing, Treasure, BrokenBridge, Lookout, SkyIsland, Graveyard }

    internal readonly struct Spur
    {
        public const float HalfWidth = 2.6f;
        public readonly SpurKind Kind;
        public readonly float StartZ, Length, Reach;

        public Spur(SpurKind kind, float startZ, float length, float reach)
        {
            Kind = kind;
            StartZ = startZ;
            Length = length;
            Reach = reach;
        }

        public float EndZ => StartZ + Length;
        public int Side => Reach < 0f ? -1 : 1;
        public bool Exists => Kind != SpurKind.None;
        public bool Covers(float z) => Exists && z >= StartZ && z <= EndZ;
        public float Progress(float z) => Mathf.Clamp01((z - StartZ) / Length);

        // Leaves the road at an angle, then bends to run alongside it.
        public float Offset(float z) => Reach * Mathf.Sin(Progress(z) * Mathf.PI * .5f);

        public float Rise(float z)
        {
            float t = Progress(z);
            return Kind == SpurKind.Lookout ? 7.5f * t * t : 0f;
        }

        public bool HasChasm => Kind is SpurKind.BrokenBridge or SpurKind.SkyIsland;

        // Offset relative to the road and station of the feature found at the end of the trail.
        public Vector2 Feature => new(Reach + Side * (HasChasm ? 24f : 7f), EndZ - 2f);
    }

    internal sealed class JourneyRoute
    {
        internal readonly struct Section
        {
            public readonly int Index;
            public readonly JourneyBiome Biome;
            public readonly float Start, Length, StartX, EndX, CrossingX, Bend, StartY, EndY, CrossingY;
            public readonly RoadEvent Event;
            public readonly int EventSide;
            public readonly uint DecorationSeed;
            public readonly ForkKind Fork;
            public readonly float ForkStart, ForkLength, ForkBulge;
            public readonly Spur SpurA, SpurB;
            public readonly float LakeOffset, LakeZ, LakeRadius;

            public Section(int index, JourneyBiome biome, float start, float length, float startX, float endX,
                float crossingX, float bend, float startY, float endY, float crossingY,
                RoadEvent roadEvent, int side, uint decorationSeed,
                ForkKind fork = ForkKind.None, float forkStart = 0f, float forkLength = 0f, float forkBulge = 0f,
                Spur spurA = default, Spur spurB = default,
                float lakeOffset = 0f, float lakeZ = 0f, float lakeRadius = 0f)
            {
                Index = index;
                Biome = biome;
                Start = start;
                Length = length;
                StartX = startX;
                EndX = endX;
                CrossingX = crossingX;
                Bend = bend;
                StartY = startY;
                EndY = endY;
                CrossingY = crossingY;
                Event = roadEvent;
                EventSide = side;
                DecorationSeed = decorationSeed;
                Fork = fork;
                ForkStart = forkStart;
                ForkLength = forkLength;
                ForkBulge = forkBulge;
                SpurA = spurA;
                SpurB = spurB;
                LakeOffset = lakeOffset;
                LakeZ = lakeZ;
                LakeRadius = lakeRadius;
            }

            public float End => Start + Length;
            public float EventZ => Start + Length * .55f;
            public float Progress(float z) => Mathf.Clamp01((z - Start) / Length);

            public float Center(float z) => BaseCenter(z) + Bulge(z);

            private float BaseCenter(float z)
            {
                if (Event == RoadEvent.None)
                    return Mathf.SmoothStep(StartX, EndX, Progress(z));

                // Approach and descent each form a sweeping bend around a straight work site.
                if (z <= EventZ)
                    return Turn(StartX, CrossingX, Bend, Mathf.InverseLerp(Start, EventZ - 66f, z));

                return Turn(CrossingX, EndX, -Bend * .77f, Mathf.InverseLerp(EventZ + 63f, End, z));
            }

            public float RoadHeight(float z)
            {
                if (Biome == JourneyBiome.Beach)
                    return Mathf.Lerp(StartY, EndY, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.50f, .86f, Progress(z))));
                if (Event == RoadEvent.None) return StartY;

                if (z <= EventZ)
                    return Mathf.SmoothStep(StartY, CrossingY, Mathf.InverseLerp(Start, EventZ - 71f, z));
                return Mathf.SmoothStep(CrossingY, EndY, Mathf.InverseLerp(EventZ + 60f, End, z));
            }

            public float SlopeX(float z) => (Center(z + 1f) - Center(z - 1f)) * .5f;

            // The safe main road swings wide around the fork while the risky shortcut keeps a straight line.
            public bool HasFork => Fork != ForkKind.None;
            public float ForkEnd => ForkStart + ForkLength;
            public float ForkMiddle => ForkStart + ForkLength * .5f;
            public int ForkSide => ForkBulge < 0f ? -1 : 1;
            public bool ForkCovers(float z) => HasFork && z > ForkStart && z < ForkEnd;

            public float Bulge(float z)
            {
                if (!ForkCovers(z)) return 0f;
                float arch = Mathf.Sin((z - ForkStart) / ForkLength * Mathf.PI);
                return ForkBulge * arch * arch;
            }

            // Lateral offset of the shortcut relative to the main road.
            public float ForkOffset(float z) => -Bulge(z);

            public bool HasLake => LakeRadius > 0f;

            private static float Turn(float from, float to, float bend, float t)
            {
                float arch = Mathf.Sin(t * Mathf.PI);
                return Mathf.SmoothStep(from, to, t) + arch * arch * bend;
            }
        }

        public readonly List<Section> Sections = new();
        public readonly float ReliefOffset;
        private readonly float _arcRadius;
        private readonly float _arcDirection;

        internal static readonly RoadEvent[] Challenges =
        {
            RoadEvent.LoggingGate, RoadEvent.Floodgate, RoadEvent.RavineJump, RoadEvent.QuarrySlalom,
            RoadEvent.SheepDrive, RoadEvent.RopeBridge, RoadEvent.LanternHunt, RoadEvent.MushroomBounce,
            RoadEvent.Drawbridge
        };

        public JourneyRoute(int seed)
        {
            var random = new JourneyRandom(unchecked((uint)seed));
            ReliefOffset = random.Range(1f, 900f);
            Add(JourneyBiome.City, 225f, 0, 0, 0, 4f, 4f, RoadEvent.None, ref random);

            int count = random.Range(10, 13);
            // Every challenge appears at least once; the remaining slots are random but never repeat back to back.
            var events = new List<RoadEvent>(Challenges);
            while (events.Count < count - 1)
                events.Add(Challenges[random.Range(0, Challenges.Length)]);
            events.Add(RoadEvent.Floodgate);
            // The coast always finishes with the floodgate; shuffle the rest until no challenge repeats back to back.
            for (int attempt = 0; attempt < 200; attempt++)
            {
                for (int i = events.Count - 2; i > 0; i--)
                {
                    int other = random.Range(0, i + 1);
                    (events[i], events[other]) = (events[other], events[i]);
                }
                bool repeats = false;
                for (int i = 1; i < events.Count; i++)
                    repeats |= events[i] == events[i - 1];
                if (!repeats) break;
            }

            for (int i = 0; i < events.Count; i++)
            {
                RoadEvent roadEvent = events[i];
                bool coast = i == events.Count - 1;
                JourneyBiome biome = coast ? JourneyBiome.Coast : roadEvent switch
                {
                    RoadEvent.LoggingGate or RoadEvent.LanternHunt or RoadEvent.MushroomBounce => JourneyBiome.Forest,
                    RoadEvent.RavineJump or RoadEvent.QuarrySlalom or RoadEvent.RopeBridge => JourneyBiome.Mountain,
                    RoadEvent.SheepDrive => JourneyBiome.Farmland,
                    _ => (JourneyBiome)random.Range((int)JourneyBiome.Farmland, (int)JourneyBiome.Forest + 1)
                };

                float length = random.Range(645, 811);
                float fromX = Sections[^1].EndX;
                float side = fromX < -70f ? 1f : fromX > 70f ? -1f : random.Range(0, 2) * 2 - 1;
                float crossingX = Mathf.Clamp(fromX + side * random.Range(100f, 188f), -190f, 190f);
                float endX = Mathf.Clamp(crossingX - side * random.Range(98f, 232f), -185f, 185f);
                float endY = coast ? 4f : random.Range(6f, 23f);
                float crossingY = biome == JourneyBiome.Mountain ? random.Range(30f, 49f) : random.Range(8f, 20f);
                Add(biome, length, endX, crossingX, side * random.Range(48f, 100f), endY, crossingY, roadEvent, ref random);
            }

            Add(JourneyBiome.Beach, 195f, Sections[^1].EndX, 0, 0, -9f, 0, RoadEvent.None, ref random);
            _arcRadius = Sections[^1].End / random.Range(2.42f, 2.82f);
            _arcDirection = random.Range(0, 2) == 0 ? -1f : 1f;
        }

        public Vector3 WorldPosition(float x, float height, float station)
        {
            float angle = station / _arcRadius;
            float cos = Mathf.Cos(angle);
            return new Vector3(_arcDirection * _arcRadius * (1f - cos) + x * cos, height,
                (_arcRadius - _arcDirection * x) * Mathf.Sin(angle));
        }

        public Vector2 CoursePosition(Vector3 world)
        {
            float fromAxis = _arcRadius - world.x * _arcDirection;
            float radius = Mathf.Sqrt(fromAxis * fromAxis + world.z * world.z);
            return new Vector2((_arcRadius - radius) * _arcDirection, Mathf.Atan2(world.z, fromAxis) * _arcRadius);
        }

        private void Add(JourneyBiome biome, float length, float endX, float crossingX, float bend,
            float endY, float crossingY, RoadEvent roadEvent, ref JourneyRandom random)
        {
            float start = Sections.Count == 0 ? 0f : Sections[^1].End;
            float startX = Sections.Count == 0 ? 0f : Sections[^1].EndX;
            float startY = Sections.Count == 0 ? endY : Sections[^1].EndY;
            int side = random.Range(0, 2) == 0 ? -1 : 1;
            uint decoration = random.Next();

            if (roadEvent == RoadEvent.None)
            {
                Sections.Add(new Section(Sections.Count, biome, start, length, startX, endX, crossingX,
                    bend, startY, endY, crossingY, roadEvent, side, decoration));
                return;
            }

            // Landmarks use their own stream so the base route stays stable when features change.
            var plan = new JourneyRandom(decoration ^ 0x5EEDF00Du);
            float eventZ = start + length * .55f;
            // Reserved stretches of road: (from, to, side) where side 0 blocks both sides.
            var busy = new List<Vector3> { new(eventZ - 150f, eventZ + 95f, 0f) };

            ForkKind fork = ForkKind.None;
            float forkStart = 0f, forkLength = 0f, forkBulge = 0f;
            if (plan.Range(0, 100) < 85)
            {
                float approachFrom = start + 55f, approachTo = eventZ - 135f;
                float descentFrom = eventZ + 115f, descentTo = start + length - 45f;
                bool descent = descentTo - descentFrom >= 150f && (plan.Range(0, 3) == 0 || approachTo - approachFrom < 150f);
                float from = descent ? descentFrom : approachFrom;
                float to = descent ? descentTo : approachTo;
                if (to - from >= 150f)
                {
                    forkLength = Mathf.Min(to - from, plan.Range(175f, 240f));
                    forkStart = from + plan.Range(0f, to - from - forkLength);
                    forkBulge = (plan.Range(0, 2) * 2 - 1) * plan.Range(48f, 62f);
                    ForkKind[] kinds = biome switch
                    {
                        JourneyBiome.Mountain => new[] { ForkKind.RopeShortcut, ForkKind.CliffLedge, ForkKind.RopeShortcut },
                        JourneyBiome.Forest => new[] { ForkKind.LogTrail, ForkKind.RopeShortcut, ForkKind.LogTrail },
                        JourneyBiome.Coast => new[] { ForkKind.CliffLedge, ForkKind.RopeShortcut },
                        _ => new[] { ForkKind.LogTrail, ForkKind.CliffLedge, ForkKind.RopeShortcut }
                    };
                    fork = kinds[plan.Range(0, kinds.Length)];
                    // The shortcut and its chasm sit opposite the side the safe road swings towards.
                    busy.Add(new Vector3(forkStart - 30f, forkStart + forkLength + 20f, forkBulge < 0f ? 1f : -1f));
                }
            }

            SpurKind[] spurKinds = biome switch
            {
                JourneyBiome.Forest => new[] { SpurKind.Treasure, SpurKind.Nothing, SpurKind.Graveyard, SpurKind.SkyIsland, SpurKind.Lookout },
                JourneyBiome.Mountain => new[] { SpurKind.Lookout, SpurKind.BrokenBridge, SpurKind.SkyIsland, SpurKind.Treasure, SpurKind.Nothing },
                JourneyBiome.Coast => new[] { SpurKind.Lookout, SpurKind.Treasure, SpurKind.BrokenBridge, SpurKind.SkyIsland },
                _ => new[] { SpurKind.Treasure, SpurKind.Nothing, SpurKind.Lookout, SpurKind.Graveyard, SpurKind.SkyIsland }
            };
            var spurs = new Spur[2];
            int spurCount = plan.Range(1, 3);
            for (int s = 0, attempt = 0; s < spurCount && attempt < 12; attempt++)
            {
                float spurLength = plan.Range(52f, 78f);
                float spurStart = plan.Range(start + 40f, start + length - 115f);
                if (Overlaps(busy, spurStart - 25f, spurStart + spurLength + 35f, 0)) continue;
                float reach = (plan.Range(0, 2) * 2 - 1) * plan.Range(34f, 58f);
                spurs[s++] = new Spur(spurKinds[plan.Range(0, spurKinds.Length)], spurStart, spurLength, reach);
                busy.Add(new Vector3(spurStart - 25f, spurStart + spurLength + 35f, reach < 0f ? -1f : 1f));
            }

            float lakeOffset = 0f, lakeZ = 0f, lakeRadius = 0f;
            int lakeChance = biome == JourneyBiome.Mountain ? 35 : 65;
            bool wantsLake = plan.Range(0, 100) < lakeChance;
            for (int attempt = 0; wantsLake && attempt < 12 && lakeRadius == 0f; attempt++)
            {
                float radius = plan.Range(13f, 24f);
                float z = plan.Range(start + 70f + radius, start + length - 70f - radius);
                int lakeSide = plan.Range(0, 2) * 2 - 1;
                float offset = lakeSide * (radius + plan.Range(19f, 40f));
                if (Overlaps(busy, z - radius - 18f, z + radius + 18f, lakeSide)) continue;
                lakeRadius = radius;
                lakeZ = z;
                lakeOffset = offset;
            }

            Sections.Add(new Section(Sections.Count, biome, start, length, startX, endX, crossingX,
                bend, startY, endY, crossingY, roadEvent, side, decoration,
                fork, forkStart, forkLength, forkBulge, spurs[0], spurs[1], lakeOffset, lakeZ, lakeRadius));
        }

        // A side of 0 asks for the whole width of the road; otherwise only reservations on that side (or both) count.
        private static bool Overlaps(List<Vector3> busy, float from, float to, int side)
        {
            foreach (var range in busy)
                if (from < range.y && to > range.x && (side == 0 || range.z == 0f || (int)range.z == side))
                    return true;
            return false;
        }
    }

    // Fixed integer algorithm so signed seeds produce the same route on every platform.
    internal struct JourneyRandom
    {
        private uint _state;

        public JourneyRandom(uint seed) => _state = seed;

        public uint Next()
        {
            unchecked
            {
                uint value = (_state += 0x9E3779B9u);
                value = (value ^ (value >> 16)) * 0x21F0AAADu;
                value = (value ^ (value >> 15)) * 0x735A2D97u;
                return value ^ (value >> 15);
            }
        }

        public int Range(int min, int max) => min + (int)(Next() % (uint)(max - min));
        public float Range(float min, float max) => min + (max - min) * ((Next() >> 8) * (1f / 16777216f));
    }
}
