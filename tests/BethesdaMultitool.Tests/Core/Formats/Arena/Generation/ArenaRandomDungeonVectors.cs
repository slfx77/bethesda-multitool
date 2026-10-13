using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The checked-in random dungeon vectors (<c>Samples/arena-random-dungeons-v107.json</c>), taken from the RE pair of
///     2026-10-12: the verifier's 16 (TestOutput/arena-random-dungeon-re-verify-20261012/receipts/vectors_verifier.json, each
///     re-checked against ACD.EXE v1.07 run in emulation), the investigator's 132
///     (TestOutput/arena-random-dungeon-re-20261012/receipts/vectors_v107.json: 112 named, 3 quest, 17 wilderness, each
///     byte-identical to the emulated game) and the verifier's wilderness door census (claim5_door_census.json) for the 256
///     cities BMT builds a wilderness for. Only hashes and small integers are checked in; read from the repository, not
///     copied to the test output.
/// </summary>
internal static class ArenaRandomDungeonVectors
{
    /// <summary>The sample's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Formats/Arena/Samples/arena-random-dungeons-v107.json";

    private static readonly Lazy<JsonDocument> Document = new(() =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(SourceContract.RepoRoot, RelativePath))));

    /// <summary>SHA-256 of an input the vectors were measured on (RANDOM1.MIF, the archived copy, GLOBAL.BSA, CITYDATA.00).</summary>
    public static string InputSha256(string key)
    {
        RequireSample();
        return Document.Value.RootElement.GetProperty("inputs").GetProperty(key).GetString()!;
    }

    /// <summary>How many of the 112 named dungeons the archived RANDOM1.MIF reproduces (the verifier's control: 8).</summary>
    public static int ArchivedRandom1Matches()
    {
        RequireSample();
        return Document.Value.RootElement.GetProperty("archivedRandom1Matches").GetInt32();
    }

    /// <summary>The verifier's 16 vectors (6 named, the same 6 as quest targets, 4 real wilderness doors).</summary>
    public static IReadOnlyList<ArenaRandomDungeonVector> Verifier()
    {
        RequireSample();
        return [.. Document.Value.RootElement.GetProperty("verifier").EnumerateArray().Select(Read)];
    }

    /// <summary>The investigator's 132 vectors (112 named, 3 quest, 17 wilderness).</summary>
    public static IReadOnlyList<ArenaRandomDungeonVector> Investigator()
    {
        RequireSample();
        return [.. Document.Value.RootElement.GetProperty("investigator").EnumerateArray().Select(Read)];
    }

    /// <summary>The door census: its totals, its door count per WILD block and its 256 cities.</summary>
    public static (int Doors, int EdgeDoors, IReadOnlyDictionary<int, int> ByBlock, IReadOnlyList<ArenaRandomDungeonCensusCity> Cities)
        Census()
    {
        RequireSample();
        var census = Document.Value.RootElement.GetProperty("census");
        var byBlock = census.GetProperty("byBlock").EnumerateObject()
            .ToDictionary(static block => int.Parse(block.Name, CultureInfo.InvariantCulture),
                static block => block.Value.GetInt32());
        var cities = census.GetProperty("cities").EnumerateArray().Select(static city => new ArenaRandomDungeonCensusCity(
            city.GetProperty("province").GetInt32(),
            city.GetProperty("local").GetInt32(),
            city.GetProperty("name").GetString()!,
            city.GetProperty("cityWord").GetString()!,
            city.GetProperty("doors").GetInt32(),
            city.GetProperty("edgeDoors").GetInt32(),
            [.. city.GetProperty("nearest").EnumerateArray().Select(Ints)])).ToList();
        return (census.GetProperty("doors").GetInt32(), census.GetProperty("edgeDoors").GetInt32(), byBlock, cities);
    }

    private static void RequireSample()
    {
        Assert.SkipWhen(!File.Exists(Path.Combine(SourceContract.RepoRoot, RelativePath)), $"{RelativePath} is not in this checkout.");
    }

    private static ArenaRandomDungeonVector Read(JsonElement row)
    {
        (int X, int Y)? position = row.TryGetProperty("x", out var x) ? (x.GetInt32(), row.GetProperty("y").GetInt32()) : null;
        return new ArenaRandomDungeonVector(
            row.GetProperty("kind").GetString()!,
            row.GetProperty("province").GetInt32(),
            row.GetProperty("local").GetInt32(),
            position,
            row.GetProperty("seed").GetString()!,
            row.GetProperty("levels").GetInt32(),
            row.GetProperty("width").GetInt32(),
            row.GetProperty("depth").GetInt32(),
            row.GetProperty("base").GetString()!,
            Ints(row.GetProperty("stairs")),
            Ints(row.GetProperty("start")),
            OptionalString(row, "cityWord"),
            OptionalInts(row, "window"),
            OptionalInts(row, "doorChunk"),
            OptionalInts(row, "doorLocal"),
            [.. row.GetProperty("perLevel").EnumerateArray().Select(ReadLevel)]);
    }

    private static ArenaRandomDungeonLevelVector ReadLevel(JsonElement level)
    {
        return new ArenaRandomDungeonLevelVector(
            level.GetProperty("tilesetRow").GetInt32(),
            Ints(level.GetProperty("chunks")),
            level.GetProperty("map1").GetString()!,
            level.GetProperty("flor").GetString()!,
            [.. level.GetProperty("targ").EnumerateArray().Select(static word => word.GetString()!)],
            [.. level.GetProperty("trig").EnumerateArray().Select(Ints)],
            OptionalInts(level, "up"),
            OptionalInts(level, "down"));
    }

    private static int[] Ints(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(static e => e.GetInt32())];
    }

    private static int[]? OptionalInts(JsonElement row, string name)
    {
        return row.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? Ints(value) : null;
    }

    private static string? OptionalString(JsonElement row, string name)
    {
        return row.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;
    }
}
