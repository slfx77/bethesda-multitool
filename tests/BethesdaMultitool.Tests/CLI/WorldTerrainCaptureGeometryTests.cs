// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Native capture admission and bounds are exercised without a graphics device or game payload.</summary>
public sealed class WorldTerrainCaptureGeometryTests
{
    /// <summary>Off-subsample extrema survive admission, fitted bounds and the actual renderer's vertex builder.</summary>
    [Fact]
    public void Fallout76BoundsKeepEveryNativeHeightAndMatchRendererVertices()
    {
        var heights = new float[129, 129];
        heights[1, 1] = 500;
        heights[2, 3] = -250;
        var cell = Cell(heights);
        WorldTerrainCaptureGeometry.ValidateCellGrid(cell, BethesdaGame.Fallout76);
        var decoded = DecodedTerrainCell.Decode(cell);
        Assert.All(decoded.Heights, height => Assert.Equal(0f, height));
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        var size = WorldTerrainCaptureGeometry.GridSizeForGame(BethesdaGame.Fallout76);
        WorldTerrainCaptureGeometry.IncludeBounds(cell, decoded, size, ref minimum, ref maximum,
            TestContext.Current.CancellationToken);
        Assert.Equal(new Vector3(8192, -12288, -250), minimum);
        Assert.Equal(new Vector3(12288, -8192, 500), maximum);
        var vertices = new TerrainVertex[size * size];
        Assert.True(TerrainMeshBuilder.TryBuildVertices(cell, vertices, out var grid));
        Assert.Equal(129, grid.GridSize);
        Assert.Equal(32f, grid.Spacing);
        Assert.Equal(500f, vertices[130].Height);
        Assert.Equal(-250f, vertices[261].Height);
        Assert.Equal(new Vector3(8224, -12256, 500), grid.PositionOf(130, vertices[130].Height));
        Assert.Same(heights, cell.Heightmap!.ExactHeights);
    }

    /// <summary>The renderer's sloped vertices fit the unchanged margin instead of an impossible flat peak at every XY corner.</summary>
    [Theory]
    [InlineData(33)]
    [InlineData(129)]
    public void ProjectedTerrainFitIncludesEveryRendererVertexWithoutUnionBoxWaste(int gridSize)
    {
        var heights = new float[gridSize, gridSize];
        var step = 4096f / (gridSize - 1);
        for (var row = 0; row < gridSize; row++)
        {
            for (var column = 0; column < gridSize; column++) { heights[row, column] = (column - row) * step * 3f; }
        }
        var cell = Cell(heights) with { GridX = -16, GridY = -64 };
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        var framing = new WorldCaptureBounds();
        WorldTerrainCaptureGeometry.IncludeBounds(cell, DecodedTerrainCell.Decode(cell), gridSize,
            ref minimum, ref maximum, TestContext.Current.CancellationToken, framing);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum, framing);
        var unionBox = WorldTerrainCaptureCamera.Create(minimum, maximum);
        var vertices = new TerrainVertex[gridSize * gridSize];
        Assert.True(TerrainMeshBuilder.TryBuildVertices(cell, vertices, out var grid));
        var projectedMinimum = new Vector3(float.MaxValue);
        var projectedMaximum = new Vector3(float.MinValue);
        var unionExtent = 0f;
        for (var index = 0; index < vertices.Length; index++)
        {
            // Use the native renderer's producer and shader-position contract as the independent geometry oracle.
            var point = grid.PositionOf(index, vertices[index].Height);
            var projected = Vector3.Transform(point, camera.ViewProjection);
            Assert.InRange(projected.X, -1f / 1.1f - 0.0001f, 1f / 1.1f + 0.0001f);
            Assert.InRange(projected.Y, -1f / 1.1f - 0.0001f, 1f / 1.1f + 0.0001f);
            Assert.InRange(projected.Z, 0f, 1f);
            projectedMinimum = Vector3.Min(projectedMinimum, projected);
            projectedMaximum = Vector3.Max(projectedMaximum, projected);
            var loose = Vector3.Transform(point, unionBox.ViewProjection);
            unionExtent = MathF.Max(unionExtent, MathF.Max(MathF.Abs(loose.X), MathF.Abs(loose.Y)));
        }
        var extent = MathF.Max(projectedMaximum.X, projectedMaximum.Y);
        Assert.InRange(extent, 0.9089f, 0.9093f);
        Assert.InRange(projectedMaximum.X + projectedMinimum.X, -0.0001f, 0.0001f);
        Assert.InRange(projectedMaximum.Y + projectedMinimum.Y, -0.0001f, 0.0001f);
        Assert.True(extent > unionExtent * 1.2f, "The slope must demonstrate empty union-box corner waste.");
        Assert.Equal(unionBox.Size, camera.Size);
        Assert.Same(heights, cell.Heightmap!.ExactHeights);
    }

    /// <summary>Classic 33-grid captures retain their original spacing, bounds and decoded height source.</summary>
    [Fact]
    public void Existing33GridKeepsItsBounds()
    {
        var heights = new float[33, 33];
        heights[3, 7] = 91;
        heights[31, 12] = -42;
        var cell = Cell(heights);
        WorldTerrainCaptureGeometry.ValidateCellGrid(cell, BethesdaGame.Fallout4);
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        WorldTerrainCaptureGeometry.IncludeBounds(cell, DecodedTerrainCell.Decode(cell), 33,
            ref minimum, ref maximum, TestContext.Current.CancellationToken);
        Assert.Equal(new Vector3(8192, -12288, -42), minimum);
        Assert.Equal(new Vector3(12288, -8192, 91), maximum);
    }

    /// <summary>The full native grid rejects corruption hidden from the 33-grid decimation.</summary>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void NonFiniteOffSubsampleVertexIsRejected(float height)
    {
        var heights = new float[129, 129];
        heights[1, 1] = height;
        var cell = Cell(heights);
        var decoded = DecodedTerrainCell.Decode(cell);
        Assert.All(decoded.Heights, value => Assert.Equal(0f, value));
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        Assert.Throws<InvalidDataException>(() => WorldTerrainCaptureGeometry.IncludeBounds(cell, decoded, 129,
            ref minimum, ref maximum, TestContext.Current.CancellationToken));
    }

    /// <summary>Hidden vertices do not affect bounds; a shared midline remains visible from its unhidden quadrant.</summary>
    [Fact]
    public void HiddenQuadrantAndSharedBoundaryUseNativeGrid()
    {
        var heights = new float[129, 129];
        heights[1, 1] = float.NaN;
        heights[2, 64] = 70;
        var cell = Cell(heights) with { HiddenLandQuadrants = 1 };
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        WorldTerrainCaptureGeometry.IncludeBounds(cell, DecodedTerrainCell.Decode(cell), 129,
            ref minimum, ref maximum, TestContext.Current.CancellationToken);
        Assert.Equal(0f, minimum.Z);
        Assert.Equal(70f, maximum.Z);
    }

    /// <summary>Neither absent BTD nor classic flat terrain may be advertised as native Fallout 76 terrain.</summary>
    [Fact]
    public void MissingBtdGridIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => WorldTerrainCaptureGeometry.ValidateCellGrid(
            new CellRecord { GridX = 0, GridY = 0 }, BethesdaGame.Fallout76));
        Assert.Throws<InvalidDataException>(() => WorldTerrainCaptureGeometry.ValidateCellGrid(
            new CellRecord { GridX = 0, GridY = 0, Heightmap = new LandHeightmap { HeightDeltas = new sbyte[1089] } },
            BethesdaGame.Fallout76));
    }

    /// <summary>A GUI fallback remains displayable, but neither CLI admission nor bounds may report it as terrain.</summary>
    [Fact]
    public void FailedLazySourceIsRejectedAfterDisplayFallbackWasRead()
    {
        var fallback = new float[129, 129];
        var failure = new InvalidDataException("The BTD tile is truncated.");
        var cell = Cell(fallback) with
        {
            Heightmap = new LandHeightmap
            {
                HeightDeltas = [],
                ExactHeightsProvider = () => fallback,
                RequiredExactHeightsProvider = () => throw failure
            }
        };
        var decoded = DecodedTerrainCell.Decode(cell);
        Assert.All(decoded.Heights, height => Assert.Equal(0f, height));
        Assert.Same(failure, Assert.Throws<InvalidDataException>(() =>
            WorldTerrainCaptureGeometry.ValidateCellGrid(cell, BethesdaGame.Fallout76)));
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        Assert.Same(failure, Assert.Throws<InvalidDataException>(() =>
            WorldTerrainCaptureGeometry.IncludeBounds(cell, decoded, 129, ref minimum, ref maximum,
                TestContext.Current.CancellationToken)));
        Assert.Equal(new Vector3(float.MaxValue), minimum);
        Assert.Equal(new Vector3(float.MinValue), maximum);
    }

    /// <summary>Both native dimensions are admitted before the existing cache can index the source.</summary>
    [Theory]
    [InlineData(33, 33)]
    [InlineData(129, 33)]
    [InlineData(33, 129)]
    [InlineData(128, 129)]
    public void NonNativeOrNonsquareBtdGridIsRejected(int rows, int columns)
    {
        Assert.Throws<NotSupportedException>(() => WorldTerrainCaptureGeometry.ValidateCellGrid(
            Cell(new float[rows, columns]), BethesdaGame.Fallout76));
    }

    /// <summary>The newly admitted path cannot silently use another game's physical cell scale.</summary>
    [Fact]
    public void Fallout76Requires4096UnitCells()
    {
        var cell = Cell(new float[129, 129]);
        WorldTerrainCaptureGeometry.ValidateCellGrid(cell with { CellWorldSize = 4096 }, BethesdaGame.Fallout76);
        Assert.Throws<NotSupportedException>(() => WorldTerrainCaptureGeometry.ValidateCellGrid(
            cell with { CellWorldSize = 8192 }, BethesdaGame.Fallout76));
    }

    /// <summary>A coordinate admitted for 128-unit vertices can collapse Fallout 76's 32-unit steps.</summary>
    [Theory]
    [InlineData(131072, 0)]
    [InlineData(0, 131072)]
    public void PrecisionGuardUsesNative32UnitStep(int x, int y)
    {
        WorldTerrainCaptureGeometry.ValidateVertexSpacing(x, y, 33);
        Assert.Throws<NotSupportedException>(() => WorldTerrainCaptureGeometry.ValidateVertexSpacing(x, y, 129));
        WorldTerrainCaptureGeometry.ValidateVertexSpacing(2, -3, 129);
    }

    /// <summary>The FO76 addition does not imply a Starfield or Morrowind world capture profile.</summary>
    [Theory]
    [InlineData(BethesdaGame.Starfield)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Unknown)]
    public void UnqualifiedProfilesRemainUnsupported(BethesdaGame game) =>
        Assert.Throws<NotSupportedException>(() => WorldTerrainCaptureGeometry.GridSizeForGame(game));

    /// <summary>Cancellation leaves caller bounds unchanged and precedes the lazy BTD provider.</summary>
    [Fact]
    public void CancellationPrecedesNativeGridRead()
    {
        var cell = Cell(new float[129, 129]);
        var decoded = DecodedTerrainCell.Decode(cell);
        var calls = 0;
        cell = cell with { Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeightsProvider = () =>
        {
            calls++;
            return new float[129, 129];
        } } };
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        Assert.Throws<OperationCanceledException>(() => WorldTerrainCaptureGeometry.IncludeBounds(cell, decoded, 129,
            ref minimum, ref maximum, cancelled.Token));
        Assert.Equal(0, calls);
        Assert.Equal(new Vector3(float.MaxValue), minimum);
        Assert.Equal(new Vector3(float.MinValue), maximum);
    }

    /// <summary>Constructs one bounded exact-height cell without external files or a graphics runtime.</summary>
    private static CellRecord Cell(float[,] heights) => new()
    {
        GridX = 2, GridY = -3,
        Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = heights }
    };
}
