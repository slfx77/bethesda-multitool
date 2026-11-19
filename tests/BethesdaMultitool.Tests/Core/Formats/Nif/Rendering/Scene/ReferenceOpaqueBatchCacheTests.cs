using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

public sealed class ReferenceOpaqueBatchCacheTests
{
    private static readonly ReferenceOpaqueBatchRoute Ordinary = new(
        false, false, false, false, 0f, 0u, 0u, BitConverter.SingleToInt32Bits(16f));

    [Fact]
    public void RepeatedPlacementsResolveEachMaterialAndRouteOnceWithoutChangingOrder()
    {
        var cache = new ReferenceOpaqueBatchCache<object, List<int>>();
        var materials = Enumerable.Range(0, 32).Select(static _ => new object()).ToArray();
        var expected = new Dictionary<(int Material, bool Grass), List<int>>();
        var actual = new Dictionary<(int Material, bool Grass), List<int>>();
        var firstTouches = new List<(int Material, bool Grass)>();
        var expectedFirstTouches = new List<(int Material, bool Grass)>();
        var resolutions = 0;
        const int placements = 8192;
        for (var placement = 0; placement < placements; placement++)
        {
            var material = placement % materials.Length;
            var grass = (placement / materials.Length) % 2 == 1;
            var identity = (material, grass);
            if (!expected.TryGetValue(identity, out var expectedBatch))
            {
                expectedBatch = [];
                expected.Add(identity, expectedBatch);
                expectedFirstTouches.Add(identity);
            }
            expectedBatch.Add(placement);

            var route = Ordinary with { IsGrass = grass };
            var batch = cache.GetOrCreate(materials[material], route, identity, (_, _, key) =>
            {
                resolutions++;
                firstTouches.Add(key);
                var created = new List<int>();
                actual.Add(key, created);
                return created;
            });
            // Placement work is still performed on every hit, in the original order.
            batch.Add(placement);
        }

        Assert.Equal(64, resolutions);
        Assert.Equal(expectedFirstTouches, firstTouches);
        foreach (var (identity, expectedBatch) in expected)
        {
            Assert.Equal(expectedBatch, actual[identity]);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void EveryPlacementAndMutableMaterialInputSeparatesTheRoute(int changedInput)
    {
        var changed = changedInput switch
        {
            0 => Ordinary with { IsGrass = true },
            1 => Ordinary with { InstancedBlendGrass = true },
            2 => Ordinary with { UsesGrassDistanceEnvelope = true },
            3 => Ordinary with { UsesTallGrassWind = true },
            4 => Ordinary with { GrassWaveMultiplier = 0.75f },
            5 => Ordinary with { ExternalEmittanceFormId = 123u },
            6 => Ordinary with { TextureFeatures = 1u << 20 },
            7 => Ordinary with { SpecularExponentBits = BitConverter.SingleToInt32Bits(8f) },
            _ => throw new ArgumentOutOfRangeException(nameof(changedInput)),
        };
        var cache = new ReferenceOpaqueBatchCache<object, object>();
        var material = new object();
        var originalBatch = cache.GetOrCreate(material, Ordinary, 0, static (_, _, _) => new object());
        var changedBatch = cache.GetOrCreate(material, changed, 0, static (_, _, _) => new object());

        Assert.NotSame(originalBatch, changedBatch);
        Assert.Same(originalBatch, cache.GetOrCreate(material, Ordinary, 0, Unexpected));
        Assert.Same(changedBatch, cache.GetOrCreate(material, changed, 0, Unexpected));
    }

    [Fact]
    public void EqualLookingReplacementMaterialsCannotBorrowTheOldBatch()
    {
        var cache = new ReferenceOpaqueBatchCache<string, object>();
        var oldMaterial = new string('x', 3);
        var replacement = new string('x', 3);
        Assert.Equal(oldMaterial, replacement);
        Assert.NotSame(oldMaterial, replacement);

        var oldBatch = cache.GetOrCreate(oldMaterial, Ordinary, 0, static (_, _, _) => new object());
        var newBatch = cache.GetOrCreate(replacement, Ordinary, 0, static (_, _, _) => new object());

        Assert.NotSame(oldBatch, newBatch);
        Assert.Same(newBatch, cache.GetOrCreate(replacement, Ordinary, 0,
            static (_, _, _) => throw new InvalidOperationException("Replacement route should be cached.")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EndingAnAdvanceForcesResolutionUnderTheNextPipelineContext(bool releaseWorld)
    {
        var cache = new ReferenceOpaqueBatchCache<object, object>();
        var material = new object();
        var beforePipelineChange = new object();
        var afterPipelineChange = new object();
        Assert.Same(beforePipelineChange,
            cache.GetOrCreate(material, Ordinary, beforePipelineChange, static (_, _, pipeline) => pipeline));

        if (releaseWorld)
        {
            cache.ReleaseScratch();
        }
        else
        {
            cache.Clear();
        }

        Assert.Same(afterPipelineChange,
            cache.GetOrCreate(material, Ordinary, afterPipelineChange, static (_, _, pipeline) => pipeline));
    }

    [Fact]
    public void FailedResolutionDoesNotPublishAnEntryAndCanRetry()
    {
        var cache = new ReferenceOpaqueBatchCache<object, object>();
        var material = new object();
        var error = new InvalidOperationException("Pipeline unavailable.");
        var thrown = Assert.Throws<InvalidOperationException>(() =>
            cache.GetOrCreate(material, Ordinary, error, static (_, _, failure) => throw failure));
        Assert.Same(error, thrown);

        var completed = new object();
        Assert.Same(completed,
            cache.GetOrCreate(material, Ordinary, completed, static (_, _, value) => value));
    }

    private static object Unexpected(object material, ReferenceOpaqueBatchRoute route, int context) =>
        throw new InvalidOperationException("A repeated route must not resolve again.");
}
