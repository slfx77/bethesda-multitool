// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Capture selection preserves selected XCRI owners without importing outside combined art.</summary>
public sealed class WorldReferenceCombinedCaptureCellsTests
{
    private const string CombinedPath = @"PreCombined\DLCCoast.esm\00000010_8000ABCD_OC.NIF";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectedPhysicalOwnerBakesCrossCellReferenceOnceAndKeepsItsOrigin(bool reverseCells)
    {
        var (world, owner, target, listed) = Fixture();
        var unlisted = listed with { FormId = 0x102, X = 4200 };
        owner.PlacedObjects.Add(unlisted);
        if (reverseCells) { world.Cells.Reverse(); }

        var selected = WorldReferenceCaptureCells.Select(world, 0, 0, 2, TestContext.Current.CancellationToken);

        Assert.NotSame(owner, selected[(0, 0)]);
        Assert.NotSame(target, selected[(1, 0)]);
        Assert.Same(listed, Assert.Single(selected[(0, 0)].PlacedObjects));
        Assert.Same(unlisted, Assert.Single(selected[(1, 0)].PlacedObjects));
        Assert.Same(owner.CombinedMeshKeys, selected[(0, 0)].CombinedMeshKeys);
        Assert.Same(owner.CombinedReferenceFormIds, selected[(0, 0)].CombinedReferenceFormIds);
        Assert.Same(owner.CombinedReferenceMeshKeys, selected[(0, 0)].CombinedReferenceMeshKeys);
        Assert.Equal(owner.CombinedObjectDefiningPlugin, selected[(0, 0)].CombinedObjectDefiningPlugin);
        Assert.Equal(target.WaterHeight, selected[(1, 0)].WaterHeight);

        var art = new ArtSource();
        var cache = new WorldRenderCache { Game = BethesdaGame.Fallout4 };
        cache.SetCombinedArt(art);
        var merged = Assert.Single(cache.GetPlacementList(selected[(0, 0)]));
        Assert.True(merged.IsCombinedArt);
        Assert.Equal(CombinedPath, merged.ModelPath);
        Assert.Equal(new Vector3(listed.X, listed.Y, listed.Z), merged.WorldMatrix.Translation);
        var individual = Assert.Single(cache.GetPlacementList(selected[(1, 0)]));
        Assert.False(individual.IsCombinedArt);
        Assert.Equal(unlisted.FormId, individual.FormId);
        Assert.Equal(CombinedPath, Assert.Single(art.Probes));

        // The per-reference fallback also retains exactly one copy when combined art is unavailable.
        var fallback = new WorldRenderCache { Game = BethesdaGame.Fallout4 };
        var fallbackList = selected.Values.SelectMany(fallback.GetPlacementList).ToArray();
        Assert.Equal(2, fallbackList.Length);
        Assert.Single(fallbackList, entry => entry.FormId == listed.FormId);
        Assert.DoesNotContain(fallbackList, entry => entry.IsCombinedArt);
        Assert.Equal(new[] { listed, unlisted }, owner.PlacedObjects);
        Assert.Empty(target.PlacedObjects);
        Assert.Null(listed.OriginCellFormId);
        Assert.Equal(0, owner.GridX);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutsideOwnerLeavesAnIndividualReferenceWithoutImportingItsArt(bool physicalTarget)
    {
        var (world, owner, target, listed) = Fixture();
        if (!physicalTarget) { world.Cells.Remove(target); }

        var selected = WorldReferenceCaptureCells.Select(world, 1, 0, 1, TestContext.Current.CancellationToken);
        var captured = Assert.Single(selected).Value;

        Assert.Same(listed, Assert.Single(captured.PlacedObjects));
        Assert.Equal(!physicalTarget, captured.IsVirtual);
        Assert.Null(captured.CombinedMeshKeys);
        Assert.Null(captured.CombinedReferenceFormIds);
        Assert.Null(captured.CombinedReferenceMeshKeys);
        Assert.Null(captured.CombinedObjectDefiningPlugin);
        var art = new ArtSource();
        var cache = new WorldRenderCache { Game = BethesdaGame.Fallout4 };
        cache.SetCombinedArt(art);
        var individual = Assert.Single(cache.GetPlacementList(captured));
        Assert.False(individual.IsCombinedArt);
        Assert.Equal(listed.FormId, individual.FormId);
        Assert.Equal(listed.ModelPath, individual.ModelPath);
        Assert.Empty(art.Probes);
        Assert.Same(listed, Assert.Single(owner.PlacedObjects));
        Assert.Empty(target.PlacedObjects);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void PersistentReferenceOrContainerKeepsPositionRouting(bool persistentCell, bool persistentReference)
    {
        var (world, owner, target, listed) = Fixture();
        var persistent = listed with { IsPersistent = persistentReference, OriginCellFormId = 0x30 };
        owner = owner with { IsPersistentCell = persistentCell, PlacedObjects = [persistent] };
        world = world with { Cells = [owner, target] };

        var selected = WorldReferenceCaptureCells.Select(world, 0, 0, 2, TestContext.Current.CancellationToken);

        Assert.Same(persistent, Assert.Single(selected[(1, 0)].PlacedObjects));
        if (persistentCell) { Assert.False(selected.ContainsKey((0, 0))); }
        else { Assert.Empty(selected[(0, 0)].PlacedObjects); }
        Assert.Same(persistent, Assert.Single(owner.PlacedObjects));
        Assert.Equal(0x30u, persistent.OriginCellFormId);
        Assert.Empty(target.PlacedObjects);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout76)]
    public void CellsWithoutXcriKeepOtherGamesPositionRouting(BethesdaGame game)
    {
        var (world, owner, target, listed) = Fixture();
        owner = owner with
        {
            CombinedMeshKeys = null, CombinedReferenceFormIds = null,
            CombinedReferenceMeshKeys = null, CombinedObjectDefiningPlugin = null
        };
        world = world with { Cells = [owner, target] };

        var selected = WorldReferenceCaptureCells.Select(world, 0, 0, 2, TestContext.Current.CancellationToken);

        Assert.Empty(selected[(0, 0)].PlacedObjects);
        Assert.Same(listed, Assert.Single(selected[(1, 0)].PlacedObjects));
        var cache = new WorldRenderCache { Game = game };
        Assert.Equal(listed.FormId, Assert.Single(cache.GetPlacementList(selected[(1, 0)])).FormId);
        Assert.Same(listed, Assert.Single(owner.PlacedObjects));
        Assert.Empty(target.PlacedObjects);
    }

    [Fact]
    public void SelectedOwnerDoesNotBypassFinitePositionOrRegionGate()
    {
        var (world, owner, _, listed) = Fixture();
        var outside = listed with { FormId = 0x102, X = 8192 };
        var nonfinite = listed with { FormId = 0x103, X = float.NaN };
        owner = owner with
        {
            PlacedObjects = [listed, outside, nonfinite],
            CombinedReferenceFormIds = [listed.FormId, outside.FormId, nonfinite.FormId],
            CombinedReferenceMeshKeys = [0x8000ABCD, 0x8000ABCD, 0x8000ABCD]
        };
        world = world with { Cells = [owner] };

        var selected = WorldReferenceCaptureCells.Select(world, 0, 0, 1, TestContext.Current.CancellationToken);

        Assert.Empty(Assert.Single(selected).Value.PlacedObjects);
        Assert.Equal(new[] { listed, outside, nonfinite }, owner.PlacedObjects);
    }

    [Fact]
    public void VirtualSourceCannotClaimPhysicalCombinedOwnership()
    {
        var (world, owner, target, listed) = Fixture();
        owner = owner with { IsVirtual = true };
        world = world with { Cells = [owner, target] };

        var selected = WorldReferenceCaptureCells.Select(world, 0, 0, 2, TestContext.Current.CancellationToken);

        Assert.Empty(selected[(0, 0)].PlacedObjects);
        Assert.Same(listed, Assert.Single(selected[(1, 0)].PlacedObjects));
        Assert.Same(listed, Assert.Single(owner.PlacedObjects));
    }

    private static (WorldspaceRecord World, CellRecord Owner, CellRecord Target, PlacedReference Listed) Fixture()
    {
        var listed = new PlacedReference
        {
            FormId = 0x101, BaseFormId = 0x1000, RecordType = "REFR", X = 4128, Y = 96, Z = 7,
            ModelPath = @"architecture\Building01.nif",
            Bounds = new ObjectBounds { X1 = -60, Y1 = -80, Z1 = 0, X2 = 60, Y2 = 80, Z2 = 0 }
        };
        var owner = new CellRecord
        {
            FormId = 0x05000010, WorldspaceFormId = 0x3C, GridX = 0, GridY = 0, PlacedObjects = [listed],
            CombinedMeshKeys = [0x8000ABCD], CombinedReferenceFormIds = [listed.FormId],
            CombinedReferenceMeshKeys = [0x8000ABCD], CombinedObjectDefiningPlugin = "DLCCoast.esm"
        };
        var target = new CellRecord { FormId = 0x20, WorldspaceFormId = 0x3C, GridX = 1, GridY = 0, WaterHeight = 87 };
        return (new WorldspaceRecord { FormId = 0x3C, Cells = [owner, target] }, owner, target, listed);
    }

    private sealed class ArtSource : ICombinedArtSource
    {
        internal List<string> Probes { get; } = [];
        public bool HasGeometryFiles => true;

        public bool HasModel(string modelPath)
        {
            Probes.Add(modelPath);
            return string.Equals(modelPath, CombinedPath, StringComparison.Ordinal);
        }

        // The only owner cell resolves its key, so the policy never asks this.
        public bool IsInUnmountedSource(string modelPath) => false;
    }
}
