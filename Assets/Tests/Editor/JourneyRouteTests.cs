using System.Collections.Generic;
using System.Linq;
using DwarfSimulator.Lobby;
using NUnit.Framework;
using UnityEngine;

public class JourneyRouteTests
{
    [TestCase(0)]
    [TestCase(-173)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void SeedRepeatsRouteIncludingEventsAndDecoration(int seed)
    {
        var route = new JourneyRoute(seed);
        var replay = new JourneyRoute(seed);
        Assert.That(replay.ReliefOffset, Is.EqualTo(route.ReliefOffset));
        Assert.That(replay.Sections, Is.EqualTo(route.Sections));
        Assert.That(replay.WorldPosition(92f, 27f, 5300f), Is.EqualTo(route.WorldPosition(92f, 27f, 5300f)));
    }

    [Test]
    public void EveryRouteHasLongWindingApproachesAndAllChallengeTypes()
    {
        var lengths = new HashSet<int>();
        var counts = new HashSet<int>();
        for (int seed = -100; seed <= 100; seed++)
        {
            var route = new JourneyRoute(seed);
            var sections = route.Sections;
            Assert.That(sections[0].Biome, Is.EqualTo(JourneyBiome.City));
            Assert.That(sections[^1].Biome, Is.EqualTo(JourneyBiome.Beach));
            var events = sections.Skip(1).SkipLast(1).Select(section => section.Event).ToList();
            Assert.That(events.Distinct(), Is.EquivalentTo(JourneyRoute.Challenges));
            Assert.That(events[^1], Is.EqualTo(RoadEvent.Floodgate));
            for (int i = 1; i < events.Count; i++)
                Assert.That(events[i], Is.Not.EqualTo(events[i - 1]), $"seed {seed} repeats a challenge back to back");
            counts.Add(sections.Count);

            float distance = 0f;
            float lateralSwing = 0f;
            Vector3 last = route.WorldPosition(0, 0, 0);
            for (int i = 0; i < sections.Count; i++)
            {
                var section = sections[i];
                if (i > 0)
                {
                    var before = sections[i - 1];
                    Assert.That(section.Start, Is.EqualTo(before.End));
                    Assert.That(section.Center(section.Start), Is.EqualTo(before.Center(before.End)).Within(.001f));
                    Assert.That(section.RoadHeight(section.Start), Is.EqualTo(before.RoadHeight(before.End)).Within(.001f));
                }
                if (section.Event != RoadEvent.None)
                {
                    Assert.That(section.SlopeX(section.EventZ - 44f), Is.EqualTo(0f));
                    Assert.That(section.SlopeX(section.EventZ + 44f), Is.EqualTo(0f));
                    Assert.That(section.EventZ - 86f, Is.GreaterThan(section.Start + 200f));
                }
                for (float z = section.Start; z <= section.End; z += 10f)
                {
                    float x = section.Center(z);
                    var point = route.WorldPosition(x, section.RoadHeight(z), z);
                    var roundtrip = route.CoursePosition(point);
                    Assert.That(roundtrip.x, Is.EqualTo(x).Within(.003f));
                    Assert.That(roundtrip.y, Is.EqualTo(z).Within(.003f));
                    lateralSwing = Mathf.Max(lateralSwing, Mathf.Abs(section.SlopeX(z)));
                    distance += Vector3.Distance(last, point);
                    last = point;
                }
            }

            Assert.That(lateralSwing, Is.GreaterThan(1.15f));
            Assert.That(distance, Is.InRange(6800f, 14000f));
            Vector3 end = route.WorldPosition(sections[^1].EndX, sections[^1].EndY, sections[^1].End);
            Assert.That(Mathf.Abs(end.x), Is.GreaterThan(4000f));
            Assert.That(end.z, Is.LessThan(sections[^1].End * .35f));
            lengths.Add(Mathf.RoundToInt(distance));
        }

        Assert.That(counts, Is.EquivalentTo(new[] { 12, 13, 14 }));
        Assert.That(lengths.Count, Is.GreaterThan(140));
    }

    [Test]
    public void ForksSideTrailsAndLakesStayClearOfSeamsCampsAndEachOther()
    {
        int forks = 0, spurs = 0, lakes = 0;
        var forkKinds = new HashSet<ForkKind>();
        var spurKinds = new HashSet<SpurKind>();
        for (int seed = -60; seed <= 60; seed++)
        {
            foreach (var section in new JourneyRoute(seed).Sections)
            {
                // (from, to, side): side 0 covers both sides of the road.
                var busy = new List<(float from, float to, int side)> { (section.EventZ - 140f, section.EventZ + 90f, 0) };
                if (section.HasFork)
                {
                    forks++;
                    forkKinds.Add(section.Fork);
                    Assert.That(section.ForkStart, Is.GreaterThan(section.Start + 40f));
                    Assert.That(section.ForkEnd, Is.LessThan(section.End - 40f));
                    Assert.That(Mathf.Abs(section.ForkBulge), Is.InRange(46f, 64f));
                    Assert.That(section.Bulge(section.ForkStart), Is.EqualTo(0f));
                    Assert.That(section.Bulge(section.ForkEnd), Is.EqualTo(0f));
                    Assert.That(Mathf.Abs(section.Bulge(section.ForkMiddle)), Is.EqualTo(Mathf.Abs(section.ForkBulge)).Within(.01f));
                    Assert.That(section.ForkStart > section.EventZ + 90f || section.ForkEnd < section.EventZ - 120f);
                    busy.Add((section.ForkStart, section.ForkEnd, -section.ForkSide));
                }
                foreach (var spur in new[] { section.SpurA, section.SpurB }.Where(spur => spur.Exists))
                {
                    spurs++;
                    spurKinds.Add(spur.Kind);
                    Assert.That(spur.StartZ, Is.GreaterThan(section.Start + 30f));
                    Assert.That(spur.EndZ, Is.LessThan(section.End - 30f));
                    Assert.That(Mathf.Abs(spur.Reach), Is.InRange(34f, 58f));
                    Assert.That(spur.Offset(spur.StartZ), Is.EqualTo(0f));
                    Assert.That(spur.Offset(spur.EndZ), Is.EqualTo(spur.Reach).Within(.001f));
                    foreach (var (from, to, _) in busy)
                        Assert.That(spur.EndZ < from || spur.StartZ > to, $"seed {seed}: side trail overlaps another landmark");
                    busy.Add((spur.StartZ, spur.EndZ, spur.Side));
                }
                if (section.HasLake)
                {
                    lakes++;
                    Assert.That(Mathf.Abs(section.LakeOffset), Is.GreaterThan(section.LakeRadius + 18f));
                    int lakeSide = section.LakeOffset < 0f ? -1 : 1;
                    foreach (var (from, to, side) in busy)
                        Assert.That(section.LakeZ + section.LakeRadius < from || section.LakeZ - section.LakeRadius > to ||
                            (side != 0 && side != lakeSide), $"seed {seed}: lake overlaps a landmark");
                }
            }
        }

        Assert.That(forks, Is.GreaterThan(400));
        Assert.That(spurs, Is.GreaterThan(600));
        Assert.That(lakes, Is.GreaterThan(250));
        Assert.That(forkKinds, Is.EquivalentTo(new[] { ForkKind.RopeShortcut, ForkKind.LogTrail, ForkKind.CliffLedge }));
        Assert.That(spurKinds.Count, Is.EqualTo(6));
    }
}
