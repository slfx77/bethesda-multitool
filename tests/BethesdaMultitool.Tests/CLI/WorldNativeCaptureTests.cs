// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Capture framing and portable command admission, without a GPU or retail assets.</summary>
[Collection(ProcessEnvironmentGroup.Name)]
public sealed class WorldNativeCaptureTests
{
    [Fact]
    public void PersistentActorRoutesByPositionWithoutChangingPhysicalOwnerOrTerrainMetadata()
    {
        var actor = new PlacedReference { FormId = 1, RecordType = "ACHR", X = -1, Y = 4096 };
        var outside = actor with { FormId = 2, X = 0 };
        var persistent = new CellRecord { FormId = 3, IsPersistentCell = true, PlacedObjects = [actor, outside] };
        var tile = new CellRecord { FormId = 4, GridX = -1, GridY = 1, WaterHeight = 123 };
        var world = new WorldspaceRecord { FormId = 5, Cells = [persistent, tile] };
        var result = WorldReferenceCaptureCells.Select(world, -1, 1, 1, TestContext.Current.CancellationToken);
        var captured = Assert.Single(result).Value;
        Assert.Equal(tile.FormId, captured.FormId);
        Assert.Equal(tile.WaterHeight, captured.WaterHeight);
        Assert.Same(actor, Assert.Single(captured.PlacedObjects));
        Assert.Empty(tile.PlacedObjects);
        Assert.Equal(2, persistent.PlacedObjects.Count);
        Assert.Null(persistent.GridX);
    }

    [Fact]
    public void PlacementWithoutTerrainGetsOnlyARenderBucketAndDoesNotBorrowParentLand()
    {
        var actor = new PlacedReference { FormId = 1, X = 4096, Y = 0 };
        var parent = new CellRecord { FormId = 2, GridX = 0, GridY = 0, WaterHeight = 123, PlacedObjects = [actor] };
        var world = new WorldspaceRecord { FormId = 3, Cells = [parent] };
        var captured = Assert.Single(WorldReferenceCaptureCells.Select(world, 1, 0, 1,
            TestContext.Current.CancellationToken)).Value;
        Assert.True(captured.IsVirtual);
        Assert.False(captured.IsPersistentCell);
        Assert.Null(captured.WaterHeight);
        Assert.Same(actor, Assert.Single(captured.PlacedObjects));
        Assert.Equal(0, parent.GridX);
    }

    [Fact]
    public void ConflictingPhysicalPlacementCannotSilentlyChooseTheFirstAppearance()
    {
        var first = new PlacedReference { FormId = 1, X = 1, Y = 1, BaseFormId = 10 };
        var world = new WorldspaceRecord { Cells = [new CellRecord
            { IsPersistentCell = true, PlacedObjects = [first, first with { BaseFormId = 11 }] }] };
        Assert.Throws<InvalidDataException>(() => WorldReferenceCaptureCells.Select(world, 0, 0, 1,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TransformedMeshBoundsIncludeRotationScaleAndTranslation()
    {
        var minimum = Vector3.Zero;
        var maximum = Vector3.One;
        var transform = Matrix4x4.CreateScale(2) * Matrix4x4.CreateRotationZ(MathF.PI / 2) *
            Matrix4x4.CreateTranslation(10, -10, 20);
        WorldCaptureBounds.IncludeTransformed(new(-1, -2, -3), new(1, 2, 3), transform,
            ref minimum, ref maximum);
        Assert.True(Vector3.Distance(new(0, -12, 0), minimum) < 0.0001f);
        Assert.True(Vector3.Distance(new(14, 1, 26), maximum) < 0.0001f);
    }

    [Fact]
    public void EmptyMeshDoesNotAddTheUnknownBoundsFallbackSphere()
    {
        var minimum = new Vector3(1, 2, 3);
        var maximum = new Vector3(4, 5, 6);
        WorldCaptureBounds.IncludeTransformed(new(float.MaxValue), new(float.MinValue),
            Matrix4x4.Identity, ref minimum, ref maximum);
        Assert.Equal(new(1, 2, 3), minimum);
        Assert.Equal(new(4, 5, 6), maximum);
    }

    [Fact]
    public void NonFiniteGeometryCannotProduceAFalseFittedCapture()
    {
        var minimum = Vector3.Zero;
        var maximum = Vector3.One;
        Assert.Throws<InvalidDataException>(() => WorldCaptureBounds.IncludeTransformed(
            new(float.NaN, 0, 0), Vector3.One, Matrix4x4.Identity, ref minimum, ref maximum));
    }

    [Fact]
    public async Task WorldCommandKeepsTerrainRouteAndRefusesPortableCaptureBeforeFileAccess()
    {
        var render = RenderCommand.Create();
        Assert.Single(render.Subcommands, command => command.Name == "world-terrain");
        var world = Assert.Single(render.Subcommands, command => command.Name == "world");
        var root = Path.Combine(Path.GetTempPath(), "bmt-world-" + Guid.NewGuid().ToString("N"));
        var parsed = world.Parse([Path.Combine(root, "source.esm"), "--worldspace", "TestWorld",
            "--x", "0", "--y", "0", "--output", Path.Combine(root, "output.png"),
            "--meshes-archive", Path.Combine(root, "meshes.bsa"), "--water"]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Water hidden with its LAND still frames a capture; dry and halo cells cannot enlarge it.</summary>
    [Fact]
    public void WaterContextKeepsHiddenLandWaterAndExcludesDryAndHaloCells()
    {
        var wet = WaterCell(1, 2, -10, hidden: true);
        var dry = WaterCell(2, 3, 50);
        var halo = WaterCell(3, 1, -1000) with { WaterHeight = 9000, StoredWaterHeight = 9000 };
        var world = new WorldspaceRecord { FormId = 0x100, DefaultWaterHeight = 0 };
        var context = new WorldWaterCaptureContext(BethesdaGame.FalloutNewVegas, world, [world],
            new Dictionary<uint, WaterRecord>(), new Dictionary<(int, int), CellRecord>
            { [(2, 0)] = wet, [(3, 0)] = dry, [(1, 0)] = halo }, 2, 0, 2, TestContext.Current.CancellationToken);
        Assert.Same(wet, Assert.Single(context.Index.WaterCells).Cell);
        Assert.Equal(2, context.Cells.Count);
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        context.IncludeBounds(ref minimum, ref maximum);
        Assert.Equal(new Vector3(8192, 0, 0), minimum);
        Assert.Equal(new Vector3(12288, 4096, 0), maximum);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum);
        var cylinder = context.CreateCylinder(camera.Eye);
        Assert.Equal(camera.Eye, cylinder.Position);
        Assert.True(cylinder.ContainsCell(2, 0));
        Assert.Equal(15, wet.HiddenLandQuadrants);
    }

    /// <summary>Material selection uses the retained CELL override, then the world WATR outside the selected cells.</summary>
    [Fact]
    public void WaterContextSelectsCameraCellAppearanceWithoutMutatingSource()
    {
        var cell = WaterCell(1, 2, -10) with { WaterFormId = 0x201 };
        var world = new WorldspaceRecord { FormId = 0x100, DefaultWaterHeight = 0, WaterFormId = 0x200 };
        var worldWater = new WaterRecord { FormId = 0x200 };
        var cellWater = new WaterRecord { FormId = 0x201 };
        var context = new WorldWaterCaptureContext(BethesdaGame.FalloutNewVegas, world, [world],
            new Dictionary<uint, WaterRecord> { [0x200] = worldWater, [0x201] = cellWater },
            new Dictionary<(int, int), CellRecord> { [(2, 0)] = cell }, 2, 0, 1, TestContext.Current.CancellationToken);
        Assert.Same(cellWater, context.Select(new(9000, 100, 1000)).Water);
        Assert.Same(worldWater, context.Select(new(0, 0, 1000)).Water);
        Assert.Same(cell, context.Cells[(2, 0)]);
        Assert.Empty(world.Cells);
    }

    /// <summary>Cancellation before admission cannot invoke a lazy terrain decoder.</summary>
    [Fact]
    public void WaterContextHonorsCancellationBeforeTerrainDecode()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cell = new CellRecord { FormId = 1, GridX = 0, GridY = 0,
            Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeightsProvider = () =>
                throw new InvalidOperationException("Canceled water admission decoded terrain.") } };
        var world = new WorldspaceRecord { FormId = 0x100 };
        Assert.Throws<OperationCanceledException>(() => new WorldWaterCaptureContext(BethesdaGame.FalloutNewVegas,
            world, [world], new Dictionary<uint, WaterRecord>(),
            new Dictionary<(int, int), CellRecord> { [(0, 0)] = cell }, 0, 0, 1, cancellation.Token));
    }

    private static CellRecord WaterCell(uint id, int x, float height, bool hidden = false)
    {
        var heights = new float[33, 33];
        for (var row = 0; row < 33; row++)
        {
            for (var column = 0; column < 33; column++) { heights[row, column] = height; }
        }
        return new()
        {
            FormId = id, WorldspaceFormId = 0x100, GridX = x, GridY = 0, HiddenLandQuadrants = hidden ? (byte)15 : (byte)0,
            WaterHeight = 0, StoredWaterHeight = 0,
            Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = heights }
        };
    }
}
