// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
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
            "--meshes-archive", Path.Combine(root, "meshes.bsa")]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }
}
