using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     A cell's placement list is ordered by bucket, then model path, and placements equal in both stand exactly
///     where the bake's earlier sort of the list itself left them. A bucket is a quarter cell, 1,024 units.
/// </summary>
public sealed class ReferencePlacementOrderTests
{
    private static readonly string[] Models =
    [
        "meshes\\rock.nif", "meshes\\fence.nif", "meshes\\landscape\\grass\\fern.nif", "meshes\\Rock.nif"
    ];

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(18)]
    [InlineData(33)]
    [InlineData(100)]
    [InlineData(257)]
    [InlineData(1_000)]
    [InlineData(4_097)]
    [InlineData(20_000)]
    public void TheOrderIsTheOneTheSortOfTheListItselfGave(int count)
    {
        for (var seed = 1; seed <= 6; seed++)
        {
            var bake = Bake(count, firstFormId: 1, seed);

            var sorted = ReferencePlacementOrder.Sort(bake);

            Assert.Equal(EarlierSort(bake).Select(static p => p.FormId), sorted.Select(static p => p.FormId));
        }
    }

    [Fact]
    public void PlacementsOfOneModelInOneBucketAreNotKeptInBakeOrder()
    {
        // This is what makes the check above a real one: past 16 entries the sort moves equal placements around,
        // so a list in bake order among equals would not be the earlier list.
        var bake = Bake(20_000, firstFormId: 1, seed: 7);

        var sorted = ReferencePlacementOrder.Sort(bake);

        var equalNeighbors = 0;
        var outOfBakeOrder = 0;
        for (var i = 1; i < sorted.Length; i++)
        {
            if (ReferencePlacementSpatialIndex.BucketKeyOf(in sorted[i - 1]) ==
                ReferencePlacementSpatialIndex.BucketKeyOf(in sorted[i]) &&
                string.Equals(sorted[i - 1].ModelPath, sorted[i].ModelPath, StringComparison.Ordinal))
            {
                equalNeighbors++;
                if (sorted[i - 1].FormId > sorted[i].FormId)
                {
                    outOfBakeOrder++;
                }
            }
        }

        // 49 buckets and 4 models over 20,000 placements.
        Assert.True(equalNeighbors > 19_000);
        Assert.True(outOfBakeOrder > 0);
    }

    [Fact]
    public void BucketsAscendThenModelPathsByOrdinal()
    {
        var sorted = ReferencePlacementOrder.Sort(Bake(2_000, firstFormId: 1, seed: 7));

        for (var i = 1; i < sorted.Length; i++)
        {
            var before = ReferencePlacementSpatialIndex.BucketKeyOf(in sorted[i - 1]);
            var after = ReferencePlacementSpatialIndex.BucketKeyOf(in sorted[i]);
            Assert.True(before.bx <= after.bx);
            if (before.bx == after.bx)
            {
                Assert.True(before.by <= after.by);
                if (before.by == after.by)
                {
                    Assert.True(string.CompareOrdinal(sorted[i - 1].ModelPath, sorted[i].ModelPath) <= 0);
                }
            }
        }
    }

    [Fact]
    public void NegativeBucketsComeBeforePositiveOnesOnBothAxes()
    {
        RenderableReference[] bake =
        [
            At(1, 100f, 100f), At(2, -100f, 100f), At(3, 100f, -100f), At(4, -100f, -100f),
            At(5, -3_000f, 5_000f), At(6, 5_000f, -3_000f)
        ];

        var sorted = ReferencePlacementOrder.Sort(bake);

        // Buckets (-3, 4), (-1, -1), (-1, 0), (0, -1), (0, 0), (4, -3).
        Assert.Equal(new uint[] { 5, 4, 2, 3, 1, 6 }, sorted.Select(static p => p.FormId));
    }

    [Fact]
    public void NoneAndOnePlacement()
    {
        Assert.Empty(ReferencePlacementOrder.Sort([]));
        var one = At(9, 5f, 5f);
        Assert.Equal(new[] { one }, ReferencePlacementOrder.Sort([one]));
    }

    [Fact]
    public void TheSourceIsLeftAsItIs()
    {
        var bake = Bake(300, firstFormId: 1, seed: 5);
        var before = bake.ToArray();

        _ = ReferencePlacementOrder.Sort(bake);

        Assert.Equal(before, bake);
    }

    /// <summary>
    ///     The bake's sort before <see cref="ReferencePlacementOrder" />: the list sorted in place by its entries.
    /// </summary>
    private static List<RenderableReference> EarlierSort(RenderableReference[] bake)
    {
        var built = new List<RenderableReference>(bake);
        built.Sort(static (a, b) =>
        {
            var ak = ReferencePlacementSpatialIndex.BucketKeyOf(in a);
            var bk = ReferencePlacementSpatialIndex.BucketKeyOf(in b);
            var byX = ak.bx.CompareTo(bk.bx);
            if (byX != 0)
            {
                return byX;
            }

            var byY = ak.by.CompareTo(bk.by);
            return byY != 0 ? byY : string.CompareOrdinal(a.ModelPath, b.ModelPath);
        });
        return built;
    }

    /// <summary>Placements over the 7 x 7 buckets around the origin, with form ids in bake order.</summary>
    private static RenderableReference[] Bake(int count, uint firstFormId, int seed)
    {
        var random = new Random((seed * 7_919) + count);
        var bake = new RenderableReference[count];
        for (var i = 0; i < count; i++)
        {
            bake[i] = At(
                firstFormId + (uint)i,
                (random.NextSingle() * 7_168f) - 3_584f,
                (random.NextSingle() * 7_168f) - 3_584f,
                Models[random.Next(Models.Length)]);
        }

        return bake;
    }

    private static RenderableReference At(uint formId, float x, float y, string model = "meshes\\rock.nif") =>
        new(
            formId,
            Matrix4x4.CreateTranslation(x, y, 0f),
            model,
            new Vector3(x, y, 0f),
            32f,
            1u,
            false,
            false,
            false,
            PlacedObjectCategory.Static);
}
