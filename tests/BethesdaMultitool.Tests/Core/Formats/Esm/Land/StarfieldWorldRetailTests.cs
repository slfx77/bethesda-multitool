using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Land;

/// <summary>
///     The worlds of the installed <c>Starfield.esm</c> as the app loads them: every worldspace with its cells, its
///     placed objects and the ground of its terrain file. The figures come from a separate reader of the plugin and of
///     the terrain archives, which shares no code with the app.
/// </summary>
/// <remarks>
///     The ground is checked three ways that do not depend on one another: against that reader's sums, against the
///     lowest and highest height each terrain file states for each of its cells, and by the objects that stand on it.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldWorldRetailTests
{
    private const int Samples = 128;

    /// <summary>One load serves all of it: the master takes several gigabytes.</summary>
    [Fact]
    public async Task EveryWorld_HasItsCellsObjectsAndGround()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Starfield();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Starfield.esm"));
        Assert.SkipUnless(new FileInfo(esm).Length == 1_457_098_709, "Requires the measured Steam master.");
        var load = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var worlds = load.Records.Worldspaces.OrderBy(static world => world.FormId).ToList();

        Assert.Equal(433, worlds.Count);
        AssertObjects(load.Records, worlds);

        var ground = new StringBuilder();
        var tally = new Tally();
        using (var files = new TerrainFiles(Path.GetDirectoryName(esm)!))
        {
            foreach (var world in worlds)
            {
                var (cells, sum) = Ground(world, files.Read(world.EditorId!), tally);
                Line(ground, $"{world.FormId:X8} {world.EditorId} {world.Cells.Count} {cells} {sum}");
            }
        }

        Assert.Equal(8_014, tally.Cells);
        Assert.Equal("8f35e904c54b471fd84e30650165276d28cfb89600ff8b9fb9513bb35eaa3ebf", Hash(ground));

        // The file's own table. Taken from the cell to the east it fits only where the ground hardly changes: about
        // 173 cells, and one lies at the limit of the rounding.
        Assert.Equal(0, tally.OutsideItsRange);
        Assert.InRange(tally.InsideTheNextRange, 150, 200);

        // What stands on the ground stands there only with the terrain in its place: 16 samples are 12.5 meters.
        Assert.Equal(235_249, tally.OnTheGround);
        Assert.Equal(88_857, tally.OnTheShiftedGround);
    }

    private static void AssertObjects(RecordCollection records, List<WorldspaceRecord> worlds)
    {
        var lines = new StringBuilder();
        foreach (var world in worlds)
        {
            var placed = world.Cells.SelectMany(static cell => cell.PlacedObjects)
                .ToLookup(static row => row.RecordType);
            var (objects, actors) = (placed["REFR"].Count(), placed["ACHR"].Count());
            Line(lines, $"{world.FormId:X8} {world.EditorId} {objects} {actors}");
        }

        var rooms = records.Cells.Where(static cell => cell.WorldspaceFormId is null or 0).ToList();
        var inside = rooms.SelectMany(static cell => cell.PlacedObjects).CountBy(static row => row.RecordType)
            .ToDictionary();

        Assert.Equal(18_732, worlds.Sum(static world => world.Cells.Count));
        Assert.Equal(11_985, rooms.Count);
        Assert.Equal("64229ba56392f164966301ca2fcb0bc6143509b30b63c7ca018f0850a6df9407", Hash(lines));
        Assert.Equal((1_965_705, 5_446), (inside["REFR"], inside["ACHR"]));
    }

    /// <summary>Compares a world's ground with its terrain file and with the objects that stand on it.</summary>
    /// <returns>How many of its cells have ground, and the sum of their stored heights.</returns>
    private static (int Cells, ulong Sum) Ground(WorldspaceRecord world, StoredRanges stored, Tally tally)
    {
        var cells = 0;
        var sum = 0UL;
        var heights = new Dictionary<(int X, int Y), float[,]>();
        foreach (var cell in world.Cells)
        {
            if (cell.Heightmap is not { } map)
            {
                continue;
            }

            var grid = map.CalculateHeights();
            var (x, y) = (cell.GridX!.Value, cell.GridY!.Value);
            Assert.Equal(100f, cell.CellWorldSize);
            heights[(x, y)] = grid;
            var (low, high) = (float.PositiveInfinity, float.NegativeInfinity);
            for (var row = 0; row < Samples; row++)
            {
                for (var column = 0; column < Samples; column++)
                {
                    var height = grid[row, column];
                    low = Math.Min(low, height);
                    high = Math.Max(high, height);
                    sum += stored.Raw(height);
                }
            }

            cells++;
            tally.Cells++;
            tally.OutsideItsRange += stored.Fits(x, y, low, high) ? 0 : 1;
            tally.InsideTheNextRange += stored.Fits(x + 1, y, low, high) ? 1 : 0;
        }

        foreach (var placed in world.Cells.SelectMany(static cell => cell.PlacedObjects)
                     .Where(static row => row.RecordType == "REFR"))
        {
            tally.OnTheGround += Stands(heights, placed, 0) ? 1 : 0;
            tally.OnTheShiftedGround += Stands(heights, placed, 16) ? 1 : 0;
        }

        return (cells, sum);
    }

    /// <summary>Whether an object lies within a quarter of a meter of the ground under it.</summary>
    private static bool Stands(Dictionary<(int X, int Y), float[,]> heights, PlacedReference placed, int shift)
    {
        var x = (int)Math.Floor((double)placed.X / 100 * Samples) + shift;
        var y = (int)Math.Floor((double)placed.Y / 100 * Samples);
        return heights.TryGetValue((x >> 7, y >> 7), out var grid) &&
               Math.Abs(placed.Z - grid[y & 127, x & 127]) < 0.25f;
    }

    private static void Line(StringBuilder text, FormattableString line)
    {
        _ = text.Append(text.Length == 0 ? string.Empty : "\n").Append(line.ToString(CultureInfo.InvariantCulture));
    }

    private static string Hash(StringBuilder text)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private sealed class Tally
    {
        public int Cells { get; set; }

        public int OutsideItsRange { get; set; }

        public int InsideTheNextRange { get; set; }

        public int OnTheGround { get; set; }

        public int OnTheShiftedGround { get; set; }
    }

    /// <summary>The terrain files in the game's archives; the patch archive goes before the others.</summary>
    private sealed class TerrainFiles : IDisposable
    {
        private readonly List<IGameFileSystem> _archives;

        public TerrainFiles(string data)
        {
            _archives = [.. Directory.GetFiles(data, "Starfield - Terrain*.ba2")
                .OrderByDescending(static path => path, StringComparer.Ordinal)
                .Select(static path => GameFileSystem.OpenArchive(path))];
        }

        public void Dispose() => _archives.ForEach(static archive => archive.Dispose());

        public StoredRanges Read(string world)
        {
            return new StoredRanges(_archives.Select(archive => archive.TryReadAllBytes($@"terrain\{world}.btd"))
                .First(static bytes => bytes is not null)!);
        }
    }

    /// <summary>
    ///     What a terrain file states about itself ahead of its blocks, read from its bytes: the height range its
    ///     samples are scaled to, its size, and the lowest and highest height of each cell.
    /// </summary>
    private sealed class StoredRanges
    {
        private readonly byte[] _bytes;
        private readonly int _columns;
        private readonly float _high;
        private readonly float _low;
        private readonly int _rows;
        private readonly int _table;

        public StoredRanges(byte[] bytes)
        {
            _bytes = bytes;
            _low = Float(8);
            _high = Float(12);
            _columns = Int(16) / Samples;
            _rows = Int(20) / Samples;
            _table = 44 + (4 * Int(40));
        }

        /// <summary>The 16-bit sample a height was made from.</summary>
        public ulong Raw(float height)
        {
            return (ulong)Math.Round(((double)height - _low) / ((double)_high - _low) * 65_535);
        }

        /// <summary>Whether heights run from the lowest to the highest the file states for that cell.</summary>
        public bool Fits(int x, int y, float low, float high)
        {
            var column = x + (_columns / 2);
            var row = y + (_rows / 2);
            if (column < 0 || column >= _columns || row < 0 || row >= _rows)
            {
                return false;
            }

            var at = _table + (8 * ((row * _columns) + column));
            var step = (_high - _low) / 65_535;
            return Math.Abs(low - Float(at)) <= step && Math.Abs(high - Float(at + 4)) <= step;
        }

        private float Float(int at) => BinaryPrimitives.ReadSingleLittleEndian(_bytes.AsSpan(at));

        private int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(at));
    }
}
