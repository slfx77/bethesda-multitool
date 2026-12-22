using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The drawn broadphase leaves out grass that lies wholly beyond the grass hard end. What it leaves out is
///     checked against the drawn cull's own rule (<see cref="ReferencePlacementReach12.IsOutsideReach" />): only
///     placements that rule rejects may go, and the rest keep their order. A bucket is a quarter cell, 1,024 units.
/// </summary>
public sealed class ReferencePlacementGrassReachTests
{
    private const float RenderRadius = 65_536f;
    private const float BroadphaseReach = 200_000f;
    private const float Slack = 512f;

    // Skyrim's envelope: the hard end is 4,500 units, 5,012 with the slack.
    private static readonly GrassDistanceEnvelope Envelope = new(3_500f, 1_000f);

    [Fact]
    public void GrassBeyondTheHardEndIsLeftOutAndTheRestKeepsItsOrder()
    {
        RenderableReference[] placements =
        [
            Rock(1, new Vector3(100f, 100f, 0f)),
            Grass(2, new Vector3(200f, 100f, 0f)),
            Grass(3, new Vector3(300f, 100f, 0f)),
            Rock(4, new Vector3(400f, 100f, 0f)),
            Grass(5, new Vector3(500f, 100f, 0f)),
            Rock(6, new Vector3(600f, 100f, 0f))
        ];
        var index = ReferencePlacementSpatialIndex.Build(placements);
        var ranges = new List<ReferencePlacementRange>();

        var count = index.QueryRanges(20_000f, 100f, BroadphaseReach, null, 0f, ranges,
            grassReachSquared: ReachSquared());

        Assert.Equal(3, count);
        Assert.Equal(
            new[]
            {
                new ReferencePlacementRange(0, 1), new ReferencePlacementRange(3, 1),
                new ReferencePlacementRange(5, 1)
            },
            ranges);
        // One bucket (72 bytes with its grass terms), two mesh groups and two runs of grass.
        Assert.Equal(72 + (2 * 12) + (2 * 8), index.EstimatedBytes);
    }

    [Fact]
    public void GrassWithinTheHardEndKeepsTheWholeBucket()
    {
        RenderableReference[] placements =
        [
            Rock(1, new Vector3(100f, 100f, 0f)),
            Grass(2, new Vector3(200f, 100f, 0f)),
            Grass(3, new Vector3(900f, 100f, 0f))
        ];
        var index = ReferencePlacementSpatialIndex.Build(placements);
        var ranges = new List<ReferencePlacementRange>();

        // The nearest grass origin (x 900) is 5,012 units from x 5,912: exactly the reach, which the rule passes.
        var count = index.QueryRanges(5_912f, 100f, BroadphaseReach, null, 0f, ranges,
            grassReachSquared: ReachSquared());

        Assert.Equal(3, count);
        Assert.Equal(new[] { new ReferencePlacementRange(0, 3) }, ranges);

        ranges.Clear();
        Assert.Equal(1, index.QueryRanges(5_913f, 100f, BroadphaseReach, null, 0f, ranges,
            grassReachSquared: ReachSquared()));
        Assert.Equal(new[] { new ReferencePlacementRange(0, 1) }, ranges);
    }

    [Fact]
    public void TheDistanceIsToTheOriginsNotToTheStoredBounds()
    {
        // The stored sphere sits in the bucket at x 100; the origin, which the hard end measures, at x 19,000.
        var placement = Grass(1, new Vector3(19_000f, 100f, 0f), boundsCenter: new Vector3(100f, 100f, 0f));
        var index = ReferencePlacementSpatialIndex.Build([placement]);
        var ranges = new List<ReferencePlacementRange>();

        Assert.Equal(1, index.QueryRanges(20_000f, 100f, BroadphaseReach, null, 0f, ranges,
            grassReachSquared: ReachSquared()));
        Assert.False(Rejected(in placement, 20_000f, 100f));

        ranges.Clear();
        Assert.Equal(0, index.QueryRanges(100f, 100f, BroadphaseReach, null, 0f, ranges,
            grassReachSquared: ReachSquared()));
        Assert.True(Rejected(in placement, 100f, 100f));
    }

    [Fact]
    public void AnOriginThatIsNotFiniteIsLeftOutAsTheRuleRejectsIt()
    {
        var placement = Grass(1, new Vector3(float.NaN, 100f, 0f), boundsCenter: new Vector3(100f, 100f, 0f));
        var index = ReferencePlacementSpatialIndex.Build([placement]);
        var ranges = new List<ReferencePlacementRange>();

        Assert.Equal(0, index.QueryRanges(100f, 100f, BroadphaseReach, null, 0f, ranges,
            grassReachSquared: ReachSquared()));
        Assert.True(Rejected(in placement, 100f, 100f));
    }

    [Fact]
    public void WithoutAnEnvelopeNoGrassIsLeftOut()
    {
        RenderableReference[] placements =
        [
            Grass(1, new Vector3(100f, 100f, 0f)),
            Rock(2, new Vector3(200f, 100f, 0f))
        ];
        var index = ReferencePlacementSpatialIndex.Build(placements);
        GrassDistanceEnvelope none = default;
        var reach = GrassDistanceCullPolicy.ReachSquared(in none, RenderRadius, Slack);
        var ranges = new List<ReferencePlacementRange>();

        Assert.True(float.IsPositiveInfinity(reach));
        Assert.Equal(2, index.QueryRanges(90_000f, 100f, BroadphaseReach, null, 0f, ranges,
            grassReachSquared: reach));
        Assert.Equal(new[] { new ReferencePlacementRange(0, 2) }, ranges);
    }

    /// <summary>
    ///     Four cells of mixed placements, queried from 400 centres: the ranges name a subsequence of what the
    ///     query without a grass reach names, and every placement missing from it is one the cull's rule rejects.
    /// </summary>
    [Fact]
    public void OnlyPlacementsTheCullRejectsAreLeftOut()
    {
        var random = new Random(20261222);
        var placements = new List<RenderableReference>();
        for (var i = 0; i < 6_000; i++)
        {
            var origin = new Vector3(
                (float)(random.NextDouble() * 8_192.0), (float)(random.NextDouble() * 8_192.0), 0f);
            // One in eight stored spheres sits up to 600 units from its origin, in another bucket.
            var center = i % 8 == 0
                ? origin + new Vector3((float)(random.NextDouble() * 1_200.0) - 600f, 300f, 0f)
                : origin;
            placements.Add(i % 3 == 0 ? Rock((uint)i, origin, center) : Grass((uint)i, origin, center));
        }

        // The order BuildPlacementList gives: by bucket, and within a bucket an order that mixes grass and rocks.
        var sorted = placements
            .OrderBy(p => ReferencePlacementSpatialIndex.BucketKeyOf(p).bx)
            .ThenBy(p => ReferencePlacementSpatialIndex.BucketKeyOf(p).by)
            .ThenBy(p => p.FormId % 5)
            .ToArray();
        var index = ReferencePlacementSpatialIndex.Build(sorted);
        var all = new List<ReferencePlacementRange>();
        var kept = new List<ReferencePlacementRange>();
        var leftOut = 0;

        for (var query = 0; query < 400; query++)
        {
            var centerX = (float)((random.NextDouble() * 30_000.0) - 10_000.0);
            var centerY = (float)((random.NextDouble() * 30_000.0) - 10_000.0);
            all.Clear();
            kept.Clear();
            var allCount = index.QueryRanges(centerX, centerY, BroadphaseReach, null, 0f, all);
            var keptCount = index.QueryRanges(centerX, centerY, BroadphaseReach, null, 0f, kept,
                grassReachSquared: ReachSquared());

            var keptIndexes = Indexes(kept);
            Assert.Equal(keptCount, keptIndexes.Count);
            var next = 0;
            foreach (var i in Indexes(all))
            {
                if (next < keptIndexes.Count && keptIndexes[next] == i)
                {
                    next++;
                    continue;
                }

                leftOut++;
                Assert.True(sorted[i].IsGrass);
                Assert.True(Rejected(in sorted[i], centerX, centerY));
            }

            Assert.Equal(keptIndexes.Count, next);
            Assert.Equal(sorted.Length, allCount);
        }

        // The centres reach well past the hard end, so the run exercises the rule and not only the whole buckets.
        Assert.True(leftOut > 100_000);
    }

    private static List<int> Indexes(List<ReferencePlacementRange> ranges)
    {
        var indexes = new List<int>();
        foreach (var range in ranges)
        {
            for (var i = range.Start; i < range.Start + range.Count; i++)
            {
                indexes.Add(i);
            }
        }

        return indexes;
    }

    private static float ReachSquared() => GrassDistanceCullPolicy.ReachSquared(in Envelope, RenderRadius, Slack);

    /// <summary>The drawn cull's verdict, with its tolerant slack and no small-prop cutoff.</summary>
    private static bool Rejected(in RenderableReference placement, float centerX, float centerY) =>
        ReferencePlacementReach12.IsOutsideReach(
            in placement, placement.BoundsCenter, placement.BoundsRadius, centerX, centerY, RenderRadius,
            exitMargin: 4_096f, frustumCullMargin: 512f, axisSlack: Slack, radialSlack: Slack, in Envelope,
            distanceLod: false, smallPropLodRadius: 96f, smallPropCutoffSquared: 0f, out _, out _);

    private static RenderableReference Rock(uint formId, Vector3 origin, Vector3? boundsCenter = null) =>
        Placement(formId, origin, boundsCenter ?? origin, "meshes\\rock.nif", isGrass: false);

    private static RenderableReference Grass(uint formId, Vector3 origin, Vector3? boundsCenter = null) =>
        Placement(formId, origin, boundsCenter ?? origin, "meshes\\landscape\\grass\\fern.nif", isGrass: true);

    private static RenderableReference Placement(uint formId, Vector3 origin, Vector3 boundsCenter, string model,
        bool isGrass) =>
        new(
            formId,
            Matrix4x4.CreateTranslation(origin),
            model,
            boundsCenter,
            32f,
            isGrass ? 2u : 1u,
            false,
            false,
            false,
            PlacedObjectCategory.Static,
            IsGrass: isGrass);
}
