// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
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

    /// <summary>Separated oblique meshes retain every transformed extremum without framing nonexistent union-box corners.</summary>
    [Fact]
    public void ProjectedMeshBoundsKeepTenPercentMarginWithoutUnionBoxWaste()
    {
        Vector3[] vertices = [new(-100, -300, -20), new(100, -300, -20), new(-100, 300, -20), new(100, 300, -20),
            new(-100, -300, 20), new(100, -300, 20), new(-100, 300, 20), new(100, 300, 20)];
        var rotationScale = Matrix4x4.CreateScale(2, 0.5f, 3) * Matrix4x4.CreateRotationZ(MathF.PI / 4) *
            Matrix4x4.CreateRotationX(0.4f);
        Matrix4x4[] transforms = [rotationScale * Matrix4x4.CreateTranslation(3000, -3000, 3600),
            rotationScale * Matrix4x4.CreateTranslation(-3000, 3000, -3600)];
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        var framing = new WorldCaptureBounds();
        foreach (var transform in transforms)
        {
            WorldCaptureBounds.IncludeTransformed(new(-100, -300, -20), new(100, 300, 20), transform,
                ref minimum, ref maximum, framing);
        }
        var fitted = WorldTerrainCaptureCamera.Create(minimum, maximum, framing);
        var unionBox = WorldTerrainCaptureCamera.Create(minimum, maximum);
        var projectedMinimum = new Vector3(float.MaxValue);
        var projectedMaximum = new Vector3(float.MinValue);
        var unionExtent = 0f;
        foreach (var transform in transforms)
        {
            foreach (var vertex in vertices)
            {
                var point = Vector3.Transform(vertex, transform);
                var projected = Vector3.Transform(point, fitted.ViewProjection);
                Assert.InRange(projected.X, -1f / 1.1f - 0.0001f, 1f / 1.1f + 0.0001f);
                Assert.InRange(projected.Y, -1f / 1.1f - 0.0001f, 1f / 1.1f + 0.0001f);
                Assert.InRange(projected.Z, 0f, 1f);
                projectedMinimum = Vector3.Min(projectedMinimum, projected);
                projectedMaximum = Vector3.Max(projectedMaximum, projected);
                var loose = Vector3.Transform(point, unionBox.ViewProjection);
                unionExtent = MathF.Max(unionExtent, MathF.Max(MathF.Abs(loose.X), MathF.Abs(loose.Y)));
            }
        }
        var extent = MathF.Max(projectedMaximum.X, projectedMaximum.Y);
        Assert.InRange(extent, 0.9089f, 0.9093f);
        Assert.InRange(projectedMaximum.X + projectedMinimum.X, -0.0001f, 0.0001f);
        Assert.InRange(projectedMaximum.Y + projectedMinimum.Y, -0.0001f, 0.0001f);
        Assert.True(unionExtent < extent * 0.5f, "The old union box must demonstrably waste most of this view.");
        Assert.Equal(unionBox.Size, fitted.Size);
        Assert.Equal(unionBox.Eye, fitted.Eye);
    }

    /// <summary>Streaming geometry can change projected extrema while its world-axis union remains unchanged.</summary>
    [Fact]
    public void NewProjectionExtremumInsideWorldBoundsIsRetained()
    {
        var framing = new WorldCaptureBounds();
        framing.Include(new(-1));
        framing.Include(new(1));
        var previousMinimum = framing.ProjectedMinimum;
        var previousMaximum = framing.ProjectedMaximum;
        var minimum = new Vector3(-1);
        var maximum = new Vector3(1);
        WorldCaptureBounds.IncludeTransformed(new(1, -1, -1), new(1, -1, -1), Matrix4x4.Identity,
            ref minimum, ref maximum, framing);
        Assert.Equal(new(-1), minimum);
        Assert.Equal(new(1), maximum);
        Assert.True(framing.ProjectedMinimum.Y < previousMinimum.Y || framing.ProjectedMaximum.Y > previousMaximum.Y);
    }

    /// <summary>Conservative dynamic reach contains every sampled facing through a nonuniform oblique placement.</summary>
    [Fact]
    public void ProjectedDynamicSphereContainsEverySampledFacingUnderAffinePlacement()
    {
        var center = new Vector3(700, -300, 120);
        const float radius = 250;
        var placement = Matrix4x4.CreateScale(2, 0.75f, 1.5f) * Matrix4x4.CreateRotationX(0.6f) *
            Matrix4x4.CreateRotationZ(-0.9f) * Matrix4x4.CreateTranslation(-65536, -262144, 9000);
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        var framing = new WorldCaptureBounds();
        framing.IncludeSphere(center, radius, placement, ref minimum, ref maximum);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum, framing);
        var projectedExtent = 0f;
        for (var elevation = -90; elevation <= 90; elevation += 10)
        {
            for (var azimuth = 0; azimuth < 360; azimuth += 10)
            {
                var longitude = azimuth * MathF.PI / 180;
                var latitude = elevation * MathF.PI / 180;
                var radial = radius * new Vector3(MathF.Cos(latitude) * MathF.Cos(longitude),
                    MathF.Cos(latitude) * MathF.Sin(longitude), MathF.Sin(latitude));
                var point = Vector3.Transform(center + radial, placement);
                var projected = Vector3.Transform(point, camera.ViewProjection);
                Assert.InRange(projected.X, -1f / 1.1f - 0.0002f, 1f / 1.1f + 0.0002f);
                Assert.InRange(projected.Y, -1f / 1.1f - 0.0002f, 1f / 1.1f + 0.0002f);
                Assert.InRange(projected.Z, 0f, 1f);
                projectedExtent = MathF.Max(projectedExtent, MathF.Max(MathF.Abs(projected.X), MathF.Abs(projected.Y)));
            }
        }
        Assert.InRange(projectedExtent, 0.9f, 0.9094f);
    }

    /// <summary>Separate baked cards can leave their placeholder plane when re-faced; all corners retain the fit margin.</summary>
    [Fact]
    public void BakedParticleCardBoundsContainRefacedCornersAtEveryStoredCenter()
    {
        BakedParticle[] particles =
        [
            new(new(-8, -3, 2), 30, Vector4.One, Rotation: 0.35f, AspectRatio: 1.6f),
            new(new(9, 5, -1), 40, Vector4.One, Rotation: -0.6f, AspectRatio: 0.7f)
        ];
        var cards = NifParticleSystemExtractor.BuildSubmesh(particles, Matrix4x4.Identity,
            new ParticleSystemDefinition())!;
        var bound = NifLocalBoundsResolver.Resolve(cards);
        var placement = Matrix4x4.CreateScale(2.5f) * Matrix4x4.CreateRotationX(0.2f) *
            Matrix4x4.CreateRotationZ(-0.9f) * Matrix4x4.CreateTranslation(-65536, -262144, 9000);
        Vector3[] centers = [particles[0].Position, particles[1].Position];
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        var framing = new WorldCaptureBounds();
        framing.IncludeBakedParticleCards(centers, bound.Radius, placement, ref minimum, ref maximum);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum, framing);
        var restMin = new Vector3(float.MaxValue);
        var restMax = new Vector3(float.MinValue);
        for (var vertex = 0; vertex < cards.Positions.Length; vertex += 3)
        {
            var rest = Vector3.Transform(new Vector3(cards.Positions[vertex], cards.Positions[vertex + 1],
                cards.Positions[vertex + 2]), placement);
            restMin = Vector3.Min(restMin, rest);
            restMax = Vector3.Max(restMax, rest);
        }
        var escapesPlaceholderBounds = false;
        (Vector3 Right, Vector3 Up)[] bases =
        [
            (Vector3.UnitX, Vector3.UnitZ), (Vector3.UnitY, Vector3.UnitZ),
            (Vector3.Normalize(new Vector3(1, 1, 0)), Vector3.UnitZ),
            (Vector3.UnitX, Vector3.UnitY)
        ];
        foreach (var (right, up) in bases)
        {
            for (var vertex = 0; vertex < cards.Positions.Length; vertex += 3)
            {
                // Independently replay the direct leaf shader's actual center/corner payload,
                // not the radius calculation used by the bounds helper.
                var center = Vector3.Transform(new Vector3(cards.Tangents![vertex], cards.Tangents[vertex + 1],
                    cards.Tangents[vertex + 2]), placement);
                var point = center + right * (cards.Bitangents![vertex] * 2.5f) +
                    up * (cards.Bitangents[vertex + 1] * 2.5f);
                escapesPlaceholderBounds |= point.X < restMin.X || point.X > restMax.X ||
                    point.Y < restMin.Y || point.Y > restMax.Y || point.Z < restMin.Z || point.Z > restMax.Z;
                var projected = Vector3.Transform(point, camera.ViewProjection);
                Assert.InRange(projected.X, -1f / 1.1f - 0.0002f, 1f / 1.1f + 0.0002f);
                Assert.InRange(projected.Y, -1f / 1.1f - 0.0002f, 1f / 1.1f + 0.0002f);
                Assert.InRange(projected.Z, 0f, 1f);
            }
        }
        Assert.True(escapesPlaceholderBounds, "The fixture must exercise geometry outside the original flat-card bounds.");
        Assert.False(framing.RequiresWorldBox);
    }

    /// <summary>Unknown composed deformation uses the established world-box fit instead of tightening rest bounds.</summary>
    [Fact]
    public void UnqualifiedDynamicReachRetainsWorldBoxFraming()
    {
        var minimum = new Vector3(-1000, -1000, -2000);
        var maximum = new Vector3(1000, 1000, 2000);
        var framing = new WorldCaptureBounds { RequiresWorldBox = true };
        framing.Include(new(-10));
        framing.Include(new(10));
        var previous = WorldTerrainCaptureCamera.Create(minimum, maximum);
        var retained = WorldTerrainCaptureCamera.Create(minimum, maximum, framing);
        Assert.Equal(previous, retained);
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
        var framing = new WorldCaptureBounds();
        context.IncludeBounds(ref minimum, ref maximum, framing);
        Assert.Equal(new Vector3(8192, 0, 0), minimum);
        Assert.Equal(new Vector3(12288, 4096, 0), maximum);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum, framing);
        Vector3[] waterCorners = [new(8192, 0, 0), new(12288, 0, 0), new(8192, 4096, 0), new(12288, 4096, 0)];
        foreach (var corner in waterCorners)
        {
            var projected = Vector3.Transform(corner, camera.ViewProjection);
            Assert.InRange(projected.X, -1f / 1.1f - 0.0001f, 1f / 1.1f + 0.0001f);
            Assert.InRange(projected.Y, -1f / 1.1f - 0.0001f, 1f / 1.1f + 0.0001f);
            Assert.InRange(projected.Z, 0f, 1f);
        }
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
