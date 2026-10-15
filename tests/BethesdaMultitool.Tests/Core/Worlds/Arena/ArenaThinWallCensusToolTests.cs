using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     A generator, never a gate (textured 2D maps design, section 15.4; DR7): the thin walls and passage outlines
///     (<see cref="ArenaThinWalls" />) of every generated city and every listed wilderness window, generated as the world
///     source generates them, with the maximum and where it occurs. Its controls reproduce the file census (34,335 segments
///     and 14,113 shapes over the .MIF levels without BLANK.MIF; 7,577 and 1,955 over the chunks;
///     <c>TestOutput/xngine-textured-2d-maps-20261013/scratch/v2-census/trails.out.txt</c>). It writes the shape lists of
///     40852494.MIF and of the generated entry with the most shapes in the probe's plain-text format
///     (<see cref="ArenaThinWalls.WriteShapeList" />) under <c>TestOutput/xngine-textured-2d-maps-20261013/shapes/</c>,
///     for gate G3. A window takes seconds to generate (4,576 ms cold, finding 8), so it first times one warm window and
///     prints the projected total. Explicit, and needs <c>RUN_BUCKET_B=1</c>.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Tool)]
public sealed class ArenaThinWallCensusToolTests
{
    private const int MifSegments = 34335;
    private const int MifShapes = 14113;
    private const int ChunkSegments = 7577;
    private const int ChunkShapes = 1955;
    private const int ListedWindows = 1886;
    private const string ShapeFolder = "xngine-textured-2d-maps-20261013";

    private readonly ITestOutputHelper _output;

    /// <summary>Creates the tool.</summary>
    /// <param name="output">Where the census is written.</param>
    public ArenaThinWallCensusToolTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>Runs the census (see the type remarks).</summary>
    [Fact(Explicit = true)]
    public async Task ThinWalls_OfEveryLevelChunkCityAndWindow()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        var token = TestContext.Current.CancellationToken;
        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogResultAsync(token);
        var shapes = Path.Combine(SourceContract.RepoRoot, "TestOutput", ShapeFolder, "shapes");
        Directory.CreateDirectory(shapes);

        var maps = catalog.Documents.Values.Where(static document => document.Kind == ArenaWorldDocumentKind.MifLevel &&
                                                                     !string.Equals(document.FileName, "BLANK.MIF",
                                                                         StringComparison.OrdinalIgnoreCase));
        var mif = await CensusAsync(source, maps, "MIF levels (no BLANK.MIF)", token);
        var chunks = await CensusAsync(source,
            catalog.Documents.Values.Where(static document => document.Kind == ArenaWorldDocumentKind.RmdChunk),
            "RMD chunks", token);
        var worst = await LevelAsync(source, ArenaWorldIds.MifLevel("40852494.MIF", 0), token);
        await WriteShapesAsync(Path.Combine(shapes, "40852494.MIF.txt"), worst, token);

        Assert.Equal(MifSegments, mif.Segments);
        Assert.Equal(MifShapes, mif.Shapes);
        Assert.Equal(ChunkSegments, chunks.Segments);
        Assert.Equal(ChunkShapes, chunks.Shapes);

        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        var windows = catalog.Catalog.Entries
            .Where(static entry => entry.Id.Contains("/wilderness/window/", StringComparison.Ordinal))
            .Select(entry => catalog.Targets[entry.Id].Document)
            .OfType<ArenaWorldDocument>()
            .ToList();
        Assert.Equal(ListedWindows, catalog.Catalog.Entries.Count(static entry =>
            entry.Id.Contains("/wilderness/window/", StringComparison.Ordinal)));
        var distinctWindows = windows.DistinctBy(static document => document.Id).ToList();
        if (distinctWindows.Count > 0)
        {
            var probe = distinctWindows[0];
            var clock = Stopwatch.StartNew();
            await source.LoadLevelAsync(probe.Id, token);
            var cold = clock.Elapsed;
            clock.Restart();
            await source.LoadLevelAsync(distinctWindows[^1].Id, token);
            var warm = clock.Elapsed;
            _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"one window: {cold.TotalMilliseconds:F0} ms first, {warm.TotalMilliseconds:F0} ms warm; " +
                $"{distinctWindows.Count:N0} distinct listed windows (of {windows.Count:N0} entries) project to " +
                $"{warm.TotalSeconds * distinctWindows.Count / 60:F1} min"));
        }

        var cities = catalog.Documents.Values.Where(static document => document.Kind == ArenaWorldDocumentKind.City)
            .ToList();
        var cityCensus = await CensusAsync(source, cities, "generated cities", token);
        var windowCensus = await CensusAsync(source, distinctWindows, "listed wilderness windows", token);
        var generatedWorst = cityCensus.WorstShapes >= windowCensus.WorstShapes ? cityCensus : windowCensus;
        if (generatedWorst.WorstId is { } worstId)
        {
            var level = await LevelAsync(source, worstId, token);
            await WriteShapesAsync(Path.Combine(shapes, SafeName(worstId) + ".txt"), level, token);
        }

        Assert.True(cityCensus.Levels > 0);
    }

    /// <summary>Thin walls of a set of documents: totals, the worst level by shapes and where it is, written out.</summary>
    private async Task<Census> CensusAsync(ArenaWorldSource source, IEnumerable<ArenaWorldDocument> documents,
        string label, CancellationToken cancellationToken)
    {
        var census = new Census();
        foreach (var document in documents)
        {
            var level = await source.LoadLevelAsync(document.Id, cancellationToken);
            if (level is null)
            {
                census.Unavailable++;
                continue;
            }

            var walls = Build(level);
            var shapeCount = walls.ThinWalls.Count + walls.Outlines.Count;
            census.Levels++;
            census.Segments += walls.Segments.Count;
            census.Shapes += shapeCount;
            census.OutlineSegments += walls.OutlineSegments;
            if (shapeCount > census.WorstShapes)
            {
                census.WorstShapes = shapeCount;
                census.WorstSegments = walls.Segments.Count;
                census.WorstId = document.Id;
            }
        }

        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{label}: {census.Levels:N0} level(s), {census.Unavailable:N0} unavailable; {census.Segments:N0} segments, " +
            $"{census.Shapes:N0} shapes, {census.OutlineSegments:N0} outline segments; most shapes {census.WorstShapes:N0} " +
            $"(from {census.WorstSegments:N0} segments) in {census.WorstId ?? "none"}"));
        return census;
    }

    /// <summary>A level's thin walls, with its .INF's fog-interior flag (a level without an .INF is not one).</summary>
    private static ArenaThinWallSet Build(ArenaWorldLevel level)
    {
        return ArenaThinWalls.Build(level.Planes, level.Kind, level.Textures?.Ceiling.FogInterior == true);
    }

    private static async Task<ArenaWorldLevel> LevelAsync(ArenaWorldSource source, string documentId,
        CancellationToken cancellationToken)
    {
        var level = await source.LoadLevelAsync(documentId, cancellationToken);
        Assert.NotNull(level);
        return level;
    }

    /// <summary>Writes a level's thin-wall shapes, then its outlines, in the probe's list format.</summary>
    private async Task WriteShapesAsync(string path, ArenaWorldLevel level, CancellationToken cancellationToken)
    {
        var walls = Build(level);
        await using var writer = new StreamWriter(path);
        ArenaThinWalls.WriteShapeList(writer, ArenaWorldFrame.Bounds(level.Planes.Width, level.Planes.Depth),
            walls.ThinWalls.Concat(walls.Outlines));
        await writer.FlushAsync(cancellationToken);
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"wrote {path}: {walls.ThinWalls.Count + walls.Outlines.Count:N0} shapes"));
    }

    private static string SafeName(string documentId)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(documentId.Select(character => Array.IndexOf(invalid, character) >= 0 ? '_' : character)
            .ToArray());
    }

    /// <summary>One population's totals.</summary>
    private sealed class Census
    {
        public int Levels { get; set; }

        public int Unavailable { get; set; }

        public int Segments { get; set; }

        public int Shapes { get; set; }

        public int OutlineSegments { get; set; }

        public int WorstShapes { get; set; } = -1;

        public int WorstSegments { get; set; }

        public string? WorstId { get; set; }
    }
}
