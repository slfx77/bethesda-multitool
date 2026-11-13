// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>Art-source replacement cannot publish an index over an invalidated placement array.</summary>
public sealed class WorldCombinedArtPublicationTests
{
    /// <summary>Replays the stale-array/new-generation combination for both publication and clearing of art.</summary>
    /// <param name="initialCombined">Whether the old array contains combined art rather than individual references.</param>
    /// <param name="rebakeFirst">Whether the replacement list is installed before the stale index arrives.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void NewGenerationCannotAdoptAnIndexBuiltFromTheOldList(bool initialCombined, bool rebakeFirst)
    {
        var cell = Cell();
        var cache = new WorldRenderCache { Game = BethesdaGame.Fallout4 };
        var art = new ArtSource(true);
        if (initialCombined) { cache.SetCombinedArt(art); }
        var old = cache.GetPlacementList(cell);
        Assert.Equal(initialCombined, Assert.Single(old).IsCombinedArt);
        var staleIndex = ReferencePlacementSpatialIndex.Build(old);

        cache.SetCombinedArt(initialCombined ? null : art);
        // Exact generation sequence: a fresh cache starts at0; each distinct SetCombinedArt increments once.
        var currentGeneration = initialCombined ? 2L : 1L;
        if (rebakeFirst) { Assert.Equal(!initialCombined, Assert.Single(cache.GetPlacementList(cell)).IsCombinedArt); }
        var before = cache.GetStats();

        // RT-02 could pair this old cached array with the NEW generation. Generation equality alone is insufficient.
        Assert.Null(cache.TryPublishCombinedArtSpatialIndex(cell, currentGeneration, old, staleIndex));
        var rejected = cache.GetStats();
        Assert.Equal(before.EntryCount, rejected.EntryCount);
        Assert.Equal(before.EstimatedBytes, rejected.EstimatedBytes);
        var candidates = new List<RenderableReference>();
        Assert.Equal(1, cache.QueryPlacementCandidates(cell, 100, 200, 1000, null, 0, candidates));
        Assert.Equal(!initialCombined, Assert.Single(candidates).IsCombinedArt);
        if (initialCombined) { Assert.Equal(0x101u, candidates[0].FormId); }
        else { Assert.Equal(@"PreCombined\00000010_8000ABCD_OC.NIF", candidates[0].ModelPath); }
        var installed = cache.GetStats();
        candidates.Clear();
        cache.QueryPlacementCandidates(cell, 100, 200, 1000, null, 0, candidates);
        Assert.Equal(!initialCombined, Assert.Single(candidates).IsCombinedArt);
        Assert.Equal(installed.EntryCount, cache.GetStats().EntryCount);
        Assert.Equal(installed.EstimatedBytes, cache.GetStats().EstimatedBytes);
        var centers = new List<Vector3>();
        cache.CollectFramingCenters(cell, centers);
        Assert.Equal(new Vector3(100, 200, 30), Assert.Single(centers));
        Assert.Equal(0x101u, Assert.Single(cell.PlacedObjects).FormId);
    }

    /// <summary>A bake paused in the old source cannot replace the list/index installed after a source change.</summary>
    /// <param name="oldCombined">Whether the old source resolves the cell's combined model.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BakeBlockedInOldSourceCannotReplaceTheNewSourceResult(bool oldCombined)
    {
        var token = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var oldSource = new BlockingArtSource(oldCombined, entered, release, token);
        var cache = new WorldRenderCache { Game = BethesdaGame.Fallout4 };
        var cell = Cell();
        cache.SetCombinedArt(oldSource);
        var pending = Task.Run(() => cache.GetPlacementList(cell), token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            var newSource = new ArtSource(!oldCombined);
            cache.SetCombinedArt(newSource);
            var current = cache.GetPlacementList(cell);
            Assert.Equal(!oldCombined, Assert.Single(current).IsCombinedArt);
            var candidates = new List<RenderableReference>();
            cache.QueryPlacementCandidates(cell, 100, 200, 1000, null, 0, candidates);
            Assert.Equal(!oldCombined, Assert.Single(candidates).IsCombinedArt);
            var installed = cache.GetStats();

            release.Set();
            Assert.Same(current, await pending.WaitAsync(TimeSpan.FromSeconds(10), token));
            Assert.Same(newSource, cache.CombinedArt);
            Assert.Same(current, cache.GetPlacementList(cell));
            candidates.Clear();
            cache.QueryPlacementCandidates(cell, 100, 200, 1000, null, 0, candidates);
            Assert.Equal(!oldCombined, Assert.Single(candidates).IsCombinedArt);
            Assert.Equal(installed.EntryCount, cache.GetStats().EntryCount);
            Assert.Equal(installed.EstimatedBytes, cache.GetStats().EstimatedBytes);
            Assert.Equal(0x101u, Assert.Single(cell.PlacedObjects).FormId);
        }
        finally
        {
            release.Set();
            await pending.WaitAsync(TimeSpan.FromSeconds(10), token);
        }
    }

    private static CellRecord Cell() => new()
    {
        FormId = 0x10, GridX = 0, GridY = 0, CombinedMeshKeys = [0x8000ABCD],
        CombinedReferenceFormIds = [0x101], CombinedReferenceMeshKeys = [0x8000ABCD],
        CombinedObjectDefiningPlugin = "Fallout4.esm",
        PlacedObjects = [new PlacedReference
        {
            FormId = 0x101, BaseFormId = 0x1000, ModelPath = @"architecture\wall.nif", X = 100, Y = 200, Z = 30,
            Bounds = new ObjectBounds { X1 = -60, Y1 = -80, Z1 = 0, X2 = 60, Y2 = 80, Z2 = 0 }
        }]
    };

    private sealed class ArtSource(bool present) : ICombinedArtSource
    {
        public bool HasGeometryFiles => true;
        public bool HasModel(string modelPath) => present;

        // A model that is not mounted is in an unmounted source (guard 2), so the cell keeps its references.
        public bool IsInUnmountedSource(string modelPath) => !present;
    }

    private sealed class BlockingArtSource(bool present, TaskCompletionSource entered, ManualResetEventSlim release,
        CancellationToken token) : ICombinedArtSource
    {
        public bool HasGeometryFiles => true;
        public bool HasModel(string modelPath)
        {
            entered.TrySetResult();
            release.Wait(token);
            return present;
        }

        // No wait here: HasModel already blocked this bake once.
        public bool IsInUnmountedSource(string modelPath) => !present;
    }
}
