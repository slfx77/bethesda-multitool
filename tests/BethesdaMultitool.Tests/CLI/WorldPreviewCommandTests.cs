// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;
using ImageMagick;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Windowless terrain admission, visible plane coverage and safe PNG publication.</summary>
public sealed class WorldPreviewCommandTests
{
    /// <summary>Every preview requires an explicit world, cell origin and destination.</summary>
    [Theory]
    [InlineData("--worldspace", "TestWorld")]
    [InlineData("--output", "preview.png")]
    [InlineData("--x", "0")]
    [InlineData("--y", "0")]
    public void WorldRegionAndDestinationMustBeExplicit(string omitted, string value)
    {
        var arguments = new List<string> { "source.esm", "--worldspace", "TestWorld", "--output", "preview.png", "--x", "0", "--y", "0" };
        var index = arguments.IndexOf(omitted);
        Assert.Equal(value, arguments[index + 1]);
        arguments.RemoveRange(index, 2);
        Assert.NotEmpty(WorldPreviewCommand.Create().Parse(arguments.ToArray()).Errors);
    }

    /// <summary>Registration preserves authored export and bounds the default region.</summary>
    [Fact]
    public void CommandRetainsAuthoredHeightmapAndUsesABoundedDefault()
    {
        var command = WorldCommand.Create();
        Assert.Contains(command.Subcommands, item => item.Name == "heightmap");
        var preview = Assert.Single(command.Subcommands, item => item.Name == "preview");
        var parsed = preview.Parse("source.esm --worldspace TestWorld --output preview.png --x -1 --y 2");
        Assert.Empty(parsed.Errors);
        var size = Assert.IsType<Option<int>>(preview.Options.Single(option => option.Name == "--size"));
        Assert.Equal(8, parsed.GetValue(size));
        Assert.Contains("2D", preview.Description, StringComparison.Ordinal);
    }

    /// <summary>Invalid bounds fail before the lazy terrain provider can allocate or read anything.</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 0, 33)]
    [InlineData(int.MaxValue, 0, 2)]
    [InlineData(0, int.MaxValue, 2)]
    [InlineData(0, 0, int.MaxValue)]
    public void OversizedOrOverflowingRegionIsRejectedBeforeDecoding(int x, int y, int size)
    {
        var cell = Cell(1, x, y, 0) with { Heightmap = new LandHeightmap
        {
            HeightDeltas = [], ExactHeightsProvider = () => throw new InvalidOperationException("must not decode")
        } };
        var world = World([cell]);
        Assert.Throws<ArgumentOutOfRangeException>(() => WorldPreviewCommand.Render(Records(world), world, x, y, size,
            HeightmapColorScheme.Green, true, TestContext.Current.CancellationToken));
        WorldPreviewCommand.ValidateRegion(int.MinValue, int.MinValue, 32);
    }

    /// <summary>Exact selection rejects substring matches and duplicate names or numeric identities.</summary>
    [Fact]
    public void WorldSelectionRequiresAnExactUniqueIdentity()
    {
        var first = World([]);
        var second = first with { FormId = 0x101, EditorId = "TestWorldExtra" };
        var records = new RecordCollection { Worldspaces = [first, second] };
        Assert.Same(first, WorldPreviewCommand.SelectWorld(records, "testworld"));
        Assert.Same(second, WorldPreviewCommand.SelectWorld(records, "0x00000101"));
        Assert.Throws<ArgumentException>(() => WorldPreviewCommand.SelectWorld(records, "Test"));
        records.Worldspaces.Add(first with { FormId = 0x102 });
        Assert.Throws<ArgumentException>(() => WorldPreviewCommand.SelectWorld(records, "TestWorld"));
        records.Worldspaces.Add(first);
        Assert.Throws<ArgumentException>(() => WorldPreviewCommand.SelectWorld(records, "00000100"));
    }

    /// <summary>Default planes retain visible alpha while gaps and southern hidden quadrants do not.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CroppedTerrainPreservesPlanesPaletteAndNorthUpTransparentCoverage(bool amber)
    {
        var plane = Cell(1, -1, 2, 0, LandHeightmapOrigin.EngineDefaultNoHeights);
        plane.HiddenLandQuadrants = 1; // South-west only: bottom of the image, not top.
        var authored = Cell(2, 1, 3, 10);
        var hidden = Cell(3, 2, 3, 200);
        hidden.HiddenLandQuadrants = 15;
        var outside = Cell(4, 1000000, 1000000, 0) with { Heightmap = new LandHeightmap
        {
            HeightDeltas = [], ExactHeightsProvider = () => throw new InvalidOperationException("outside region")
        } };
        var world = World([plane, authored, hidden, outside]);
        var palette = amber ? HeightmapColorScheme.Amber : HeightmapColorScheme.Green;
        var preview = WorldPreviewCommand.Render(Records(world), world, -1, 2, 4, palette, false, TestContext.Current.CancellationToken);
        Assert.Equal((99, 66, -1, 3, 2, 1),
            (preview.Width, preview.Height, preview.MinX, preview.MaxY, preview.CellCount, preview.DefaultPlaneCount));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(preview, 0, 33)); // A visible zero-height plane is not a gap.
        Assert.Equal(new byte[] { palette.R, palette.G, palette.B, 255 }, Pixel(preview, 66, 0));
        Assert.Equal(0, Pixel(preview, 0, 65)[3]); // Hidden south-west quadrant.
        Assert.Equal(255, Pixel(preview, 16, 65)[3]); // Shared middle column remains visible.
        Assert.Equal(0, Pixel(preview, 33, 0)[3]); // Absent middle cell.
    }

    /// <summary>The selected water route colors terrain without creating coverage in missing cells.</summary>
    [Fact]
    public void WaterUsesSelectedWorldRouteAndDoesNotFillAbsentCells()
    {
        var world = World([Cell(1, 0, 0, -1), Cell(2, 2, 0, -1)]) with { DefaultWaterHeight = 10 };
        var records = Records(world);
        var wet = WorldPreviewCommand.Render(records, world, 0, 0, 3, HeightmapColorScheme.Green, true, TestContext.Current.CancellationToken);
        var dry = WorldPreviewCommand.Render(records, world, 0, 0, 3, HeightmapColorScheme.Green, false, TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 21, 38, 84, 255 }, Pixel(wet, 10, 10));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(dry, 10, 10));
        Assert.Equal(0, Pixel(wet, 33, 10)[3]); // Even the blurred shoreline cannot give the gap alpha.
    }

    /// <summary>Empty and ambiguous cell selections fail rather than emitting a plausible image.</summary>
    [Fact]
    public void EmptyAndDuplicateCellSelectionsCannotProduceAPreview()
    {
        var world = World([]);
        Assert.Throws<InvalidOperationException>(() => WorldPreviewCommand.Render(Records(world), world, 0, 0, 1,
            HeightmapColorScheme.Green, true, TestContext.Current.CancellationToken));
        world.Cells.Add(Cell(1, 0, 0, 0));
        world.Cells.Add(Cell(2, 0, 0, 1));
        Assert.Throws<InvalidDataException>(() => WorldPreviewCommand.Render(Records(world), world, 0, 0, 1,
            HeightmapColorScheme.Green, true, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A selection whose every cell the engine hides whole refuses rather than writing a transparent image, as the
    ///     windowless terrain capture does: a characterization guard for the culled Oblivion city-world cells, which
    ///     this behavior already covered, not a test of the cull.
    /// </summary>
    [Fact]
    public void AllHiddenSelectionRefusesAsNoVisibleTerrain()
    {
        var hidden = Cell(1, 0, 0, 0);
        hidden.HiddenLandQuadrants = 15;
        var world = World([hidden]);
        var refusal = Assert.Throws<InvalidOperationException>(() => WorldPreviewCommand.Render(Records(world), world,
            0, 0, 1, HeightmapColorScheme.Green, true, TestContext.Current.CancellationToken));
        Assert.Equal("The selected region has no visible terrain.", refusal.Message);
        // Control (near miss: an all-hidden cell admitted to GetTerrainCells, which renders a transparent square).
        hidden.HiddenLandQuadrants = 0;
        var drawn = WorldPreviewCommand.Render(Records(world), world, 0, 0, 1, HeightmapColorScheme.Green, true,
            TestContext.Current.CancellationToken);
        Assert.Equal(1, drawn.CellCount);
    }

    /// <summary>
    ///     Water over hidden land (TestOutput/water-hidden-land-20261027): an Oblivion cell hidden whole whose land
    ///     dips below the water at 0.0 keeps its water and shows only it; one whose land lies above shows nothing; a
    ///     drawn cell stays opaque.
    /// </summary>
    [Fact]
    public void HiddenCellsShowOnlyTheWaterTheEngineKeepsOverThem()
    {
        var kept = Cell(1, 0, 0, -1);
        kept.HiddenLandQuadrants = 15;
        var dropped = Cell(2, 1, 0, 1);
        dropped.HiddenLandQuadrants = 15;
        var world = World([kept, dropped, Cell(3, 2, 0, 1)]);
        var records = new RecordCollection { Game = BethesdaGame.Oblivion, Worldspaces = [world] };

        var preview = WorldPreviewCommand.Render(records, world, 0, 0, 3, HeightmapColorScheme.Green, true,
            TestContext.Current.CancellationToken);

        // Near misses: refusing the square or a transparent kept cell (width 33 with the hidden cells left out).
        Assert.Equal((99, 33, 0), (preview.Width, preview.Height, preview.MinX));
        Assert.Equal(new byte[] { 30, 55, 120, 180 }, Pixel(preview, 16, 16));
        Assert.Equal(0, Pixel(preview, 49, 16)[3]);
        Assert.Equal(255, Pixel(preview, 82, 16)[3]);
    }

    /// <summary>With the water off, a square of only hidden cells refuses, even where their water is kept.</summary>
    [Fact]
    public void AHiddenSquareWithItsWaterOffRefuses()
    {
        var kept = Cell(1, 0, 0, -1);
        kept.HiddenLandQuadrants = 15;
        var world = World([kept]);
        var records = new RecordCollection { Game = BethesdaGame.Oblivion, Worldspaces = [world] };

        var refusal = Assert.Throws<InvalidOperationException>(() => WorldPreviewCommand.Render(records, world, 0, 0, 1,
            HeightmapColorScheme.Green, false, TestContext.Current.CancellationToken));
        Assert.Equal("The selected region has no visible terrain.", refusal.Message);
        // Control (near miss: the water-off square admitting the water-only cell and writing a transparent image).
        var wet = WorldPreviewCommand.Render(records, world, 0, 0, 1, HeightmapColorScheme.Green, true,
            TestContext.Current.CancellationToken);
        Assert.Equal((byte)180, Pixel(wet, 16, 16)[3]);
    }

    /// <summary>Cancellation before access or in either decoding pass prevents the next cell from being read.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void CancellationBeforeOrDuringHeightDecodeStopsTheNextCell(int cancellationPass)
    {
        using var cancellation = new CancellationTokenSource();
        if (cancellationPass == 0) { cancellation.Cancel(); }
        var firstReads = 0;
        var secondReads = 0;
        var cell = Cell(1, 0, 0, 0) with { Heightmap = new LandHeightmap
        {
            HeightDeltas = new sbyte[1089], ExactHeightsProvider = () =>
            {
                if (++firstReads == cancellationPass) { cancellation.Cancel(); }
                return new float[33, 33];
            }
        } };
        var nextCell = Cell(2, 1, 0, 0) with { Heightmap = new LandHeightmap
        {
            HeightDeltas = new sbyte[1089], ExactHeightsProvider = () =>
            {
                secondReads++;
                return new float[33, 33];
            }
        } };
        var world = World([cell, nextCell]);
        Assert.Throws<OperationCanceledException>(() => WorldPreviewCommand.Render(Records(world), world, 0, 0, 2,
            HeightmapColorScheme.Green, true, cancellation.Token));
        Assert.Equal(cancellationPass, firstReads);
        Assert.Equal(Math.Max(0, cancellationPass - 1), secondReads);
    }

    /// <summary>Actual PNG output retains pixels; overwrite and cancellation leave no partial output.</summary>
    [Fact]
    public async Task PngPublicationRoundTripsPixelsRefusesOverwriteAndCleansTemporaryOutput()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-world-preview-").FullName;
        try
        {
            var world = World([Cell(1, 0, 0, 0)]);
            var preview = WorldPreviewCommand.Render(Records(world), world, 0, 0, 1,
                HeightmapColorScheme.Colorful, true, TestContext.Current.CancellationToken);
            var output = Path.Combine(directory, "preview.png");
            await WorldPreviewCommand.SaveAsync(preview, output, TestContext.Current.CancellationToken);
            var original = await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken);
            using (var image = new MagickImage(original))
            using (var pixels = image.GetPixels())
            {
                Assert.Equal(preview.Pixels, pixels.ToByteArray(PixelMapping.RGBA));
                Assert.Equal(33u, image.Width);
            }
            await Assert.ThrowsAsync<IOException>(() => WorldPreviewCommand.SaveAsync(preview, output, TestContext.Current.CancellationToken));
            Assert.Equal(original, await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken));
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() => WorldPreviewCommand.SaveAsync(preview,
                Path.Combine(directory, "cancelled.png"), cancellation.Token));
            Assert.Equal([output], Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static byte[] Pixel(WorldPreviewCommand.Preview preview, int x, int y) =>
        preview.Pixels.AsSpan((y * preview.Width + x) * 4, 4).ToArray();

    private static RecordCollection Records(WorldspaceRecord world) => new() { Game = BethesdaGame.Fallout3, Worldspaces = [world] };

    private static WorldspaceRecord World(List<CellRecord> cells) => new() { FormId = 0x100, EditorId = "TestWorld", Cells = cells };

    private static CellRecord Cell(uint id, int x, int y, float height, LandHeightmapOrigin origin = LandHeightmapOrigin.Record) => new()
    {
        FormId = id, GridX = x, GridY = y, WorldspaceFormId = 0x100,
        Heightmap = new LandHeightmap { HeightOffset = height, HeightDeltas = new sbyte[1089], Origin = origin }
    };
}
