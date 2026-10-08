using System.Text.Json;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>One location's vectors (hashes and small integers; see the sample's description).</summary>
internal sealed record ArenaLocationVector(
    int Province,
    int Local,
    int? GlobalX,
    int? GlobalY,
    int Climate,
    int CityInfIndex,
    string Seed,
    int TemplateKind,
    bool? Coastal,
    int? TemplateIndex,
    bool Imperial,
    int? StartColumn,
    int? StartRow,
    int[]? Plan,
    string BlockNamesSha256,
    int RandomCalls,
    string RecordSha256,
    string FloorSha256,
    string Map1Sha256,
    string Map2Sha256,
    (int Taverns, int Equipment, int Temples) BuildingCounts,
    string? WildernessSeedSha256,
    string[]? QuarterSha256,
    string? WildernessGridSha256,
    int[][]? Taverns,
    int[][]? Temples,
    int[][]? Equipment,
    string? BuildingNamesSha256,
    int? MagesGuildCell,
    int? PalaceCell);

/// <summary>One sampled door: plane column and row, MENU index, interior prefix index and number.</summary>
internal readonly record struct ArenaDoorVector(int Column, int Row, int Menu, int PrefixIndex, int Number);

/// <summary>One wilderness window: its corner, chunk numbers and plane hashes (memory convention).</summary>
internal sealed record ArenaWindowVector(
    int Province,
    int Local,
    int X,
    int Y,
    int[] Chunks,
    string FloorSha256,
    string Map1Sha256,
    string Map2Sha256);

/// <summary>
///     The checked-in generation vectors (<c>Samples/arena-generation-v107.json</c>), derived from
///     TestOutput/arena-city-re-20261007 where every stage of every row was verified against the
///     emulated ACD.EXE v1.07. Only hashes and small integers are checked in; names and planes are
///     recomputed from the install and compared by digest. Read from the repository (located like
///     the source-contract tests do), not copied to the test output.
/// </summary>
internal static class ArenaGenerationVectors
{
    /// <summary>The sample's repository-relative path.</summary>
    public const string RelativePath = "tests/BethesdaMultitool.Tests/Core/Formats/Arena/Samples/arena-generation-v107.json";

    private static readonly Lazy<JsonDocument> Document = new(() =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(SourceContract.RepoRoot, RelativePath))));

    /// <summary>SHA-256 of the inputs the vectors were measured on.</summary>
    public static string InputSha256(string key)
    {
        return Document.Value.RootElement.GetProperty("inputs").GetProperty(key).GetString()!;
    }

    /// <summary>Every location row (257: 256 cities and the Imperial City).</summary>
    public static IReadOnlyList<ArenaLocationVector> Locations()
    {
        Assert.SkipWhen(!File.Exists(Path.Combine(SourceContract.RepoRoot, RelativePath)), $"{RelativePath} is not in this checkout.");
        return [.. Document.Value.RootElement.GetProperty("locations").EnumerateArray().Select(ReadLocation)];
    }

    /// <summary>The sampled doors of each sampled location.</summary>
    public static IReadOnlyList<(int Province, int Local, IReadOnlyList<ArenaDoorVector> Doors)> Doors()
    {
        var rows = new List<(int Province, int Local, IReadOnlyList<ArenaDoorVector> Doors)>();
        foreach (var row in Document.Value.RootElement.GetProperty("doors").EnumerateArray())
        {
            var doors = new List<ArenaDoorVector>();
            foreach (var door in row.GetProperty("doors").EnumerateArray())
            {
                var v = Ints(door);
                doors.Add(new ArenaDoorVector(v[0], v[1], v[2], v[3], v[4]));
            }

            rows.Add((row.GetProperty("province").GetInt32(), row.GetProperty("local").GetInt32(), doors));
        }

        return rows;
    }

    /// <summary>The sampled wilderness windows.</summary>
    public static IReadOnlyList<ArenaWindowVector> Windows()
    {
        return
        [
            .. Document.Value.RootElement.GetProperty("windows").EnumerateArray().Select(w =>
            {
                var planes = w.GetProperty("planeSha256");
                return new ArenaWindowVector(
                    w.GetProperty("province").GetInt32(),
                    w.GetProperty("local").GetInt32(),
                    w.GetProperty("x").GetInt32(),
                    w.GetProperty("y").GetInt32(),
                    Ints(w.GetProperty("chunks")),
                    planes.GetProperty("floor").GetString()!,
                    planes.GetProperty("map1").GetString()!,
                    planes.GetProperty("map2").GetString()!);
            })
        ];
    }

    private static ArenaLocationVector ReadLocation(JsonElement row)
    {
        var planes = row.GetProperty("planeSha256");
        var counts = row.GetProperty("buildingCounts");
        return new ArenaLocationVector(
            row.GetProperty("province").GetInt32(),
            row.GetProperty("local").GetInt32(),
            OptionalInt(row, "globalX"),
            OptionalInt(row, "globalY"),
            row.GetProperty("climate").GetInt32(),
            row.GetProperty("cityInfIndex").GetInt32(),
            row.GetProperty("seed").GetString()!,
            row.GetProperty("templateKind").GetInt32(),
            row.GetProperty("coastal").ValueKind == JsonValueKind.Null ? null : row.GetProperty("coastal").GetBoolean(),
            OptionalInt(row, "templateIndex"),
            row.GetProperty("imperial").GetBoolean(),
            OptionalInt(row, "startColumn"),
            OptionalInt(row, "startRow"),
            row.GetProperty("plan").ValueKind == JsonValueKind.Null ? null : Ints(row.GetProperty("plan")),
            row.GetProperty("blockNamesSha256").GetString()!,
            row.GetProperty("rngCalls").GetInt32(),
            row.GetProperty("recordSha256").GetString()!,
            planes.GetProperty("floor").GetString()!,
            planes.GetProperty("map1").GetString()!,
            planes.GetProperty("map2").GetString()!,
            (counts.GetProperty("tavern").GetInt32(), counts.GetProperty("equipment").GetInt32(),
                counts.GetProperty("temple").GetInt32()),
            OptionalString(row, "wildSeedSha256"),
            row.TryGetProperty("wildRmdSha256", out var rmd) ? [.. rmd.EnumerateArray().Select(e => e.GetString()!)] : null,
            OptionalString(row, "wildGridSha256"),
            Records(row, "taverns"),
            Records(row, "temples"),
            Records(row, "equipment"),
            OptionalString(row, "buildingNamesSha256"),
            OptionalInt(row, "magesGuildCell"),
            OptionalInt(row, "palaceCell"));
    }

    private static int[][]? Records(JsonElement row, string name)
    {
        return row.TryGetProperty(name, out var list) ? [.. list.EnumerateArray().Select(Ints)] : null;
    }

    private static int[] Ints(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(e => e.GetInt32())];
    }

    private static int? OptionalInt(JsonElement row, string name)
    {
        return row.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetInt32() : null;
    }

    private static string? OptionalString(JsonElement row, string name)
    {
        return row.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;
    }
}
