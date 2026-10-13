using System.Text.Json;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>One location's equipment stores: how many, how many carry a token, and the digest of their names.</summary>
internal sealed record ArenaStoreNamesVector(int Province, int Local, int Stores, int WithToken, string NamesSha256);

/// <summary>One named wilderness door: plane cell, kind ("tavern" or "temple"), the grid cell that names it, its draws.</summary>
internal sealed record ArenaWildernessDoorVector(int Column, int Row, string Kind, int CellX, int CellY, int First, int Second);

/// <summary>One wilderness window of a city: its corner, its four chunk blocks and every tavern and temple door in it.</summary>
internal sealed record ArenaWildernessWindowVector(
    int Province,
    int Local,
    int X,
    int Y,
    int[] Chunks,
    IReadOnlyList<ArenaWildernessDoorVector> Doors);

/// <summary>
///     The checked-in building-name vectors (<c>Samples/arena-building-names-v107.json</c>), derived from
///     TestOutput/arena-building-names-re-verify-20261012 (every store of the 257 locations, the game's own composer and
///     expander run in emulation) and TestOutput/arena-building-names-re-20261012 (the wilderness table and the 24 windows
///     of 6 cities, the game's own handlers). Only hashes and small integers are checked in; the names are recomputed from
///     the install and compared by digest. Read from the repository, like <see cref="ArenaGenerationVectors" />.
/// </summary>
internal static class ArenaBuildingNameVectors
{
    /// <summary>The sample's repository-relative path.</summary>
    public const string RelativePath = "tests/BethesdaMultitool.Tests/Core/Formats/Arena/Samples/arena-building-names-v107.json";

    private static readonly Lazy<JsonDocument> Document = new(() =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(SourceContract.RepoRoot, RelativePath))));

    private static JsonElement Root
    {
        get
        {
            Assert.SkipWhen(!File.Exists(Path.Combine(SourceContract.RepoRoot, RelativePath)), $"{RelativePath} is not in this checkout.");
            return Document.Value.RootElement;
        }
    }

    /// <summary>SHA-256 of an input the vectors were measured on.</summary>
    public static string InputSha256(string key)
    {
        return Root.GetProperty("inputs").GetProperty(key).GetString()!;
    }

    /// <summary>The store total and the stores with a token over all locations (2,929 and 991).</summary>
    public static (int Stores, int WithToken) StoreTotals()
    {
        var totals = Root.GetProperty("storeTotals");
        return (totals.GetProperty("stores").GetInt32(), totals.GetProperty("withToken").GetInt32());
    }

    /// <summary>Every location's stores (257 rows, province then local order).</summary>
    public static IReadOnlyList<ArenaStoreNamesVector> Stores()
    {
        return
        [
            .. Root.GetProperty("stores").EnumerateArray().Select(row => new ArenaStoreNamesVector(
                row.GetProperty("province").GetInt32(),
                row.GetProperty("local").GetInt32(),
                row.GetProperty("stores").GetInt32(),
                row.GetProperty("withToken").GetInt32(),
                row.GetProperty("namesSha256").GetString()!))
        ];
    }

    /// <summary>The digests of the 4,096 tavern and temple names (grid order) and the distinct-name counts.</summary>
    public static (string Taverns, string Temples, int DistinctTaverns, int DistinctTemples) Wilderness()
    {
        var wild = Root.GetProperty("wilderness");
        return (wild.GetProperty("tavernNamesSha256").GetString()!, wild.GetProperty("templeNamesSha256").GetString()!,
            wild.GetProperty("distinctTaverns").GetInt32(), wild.GetProperty("distinctTemples").GetInt32());
    }

    /// <summary>The digest of the 58 window door names, in window order then plane order.</summary>
    public static string DoorNamesSha256()
    {
        return Root.GetProperty("doorNamesSha256").GetString()!;
    }

    /// <summary>The 24 windows.</summary>
    public static IReadOnlyList<ArenaWildernessWindowVector> Windows()
    {
        return
        [
            .. Root.GetProperty("windows").EnumerateArray().Select(row =>
            {
                var window = Ints(row.GetProperty("window"));
                var doors = row.GetProperty("doors").EnumerateArray().Select(door =>
                {
                    var cell = Ints(door.GetProperty("door"));
                    var named = Ints(door.GetProperty("cell"));
                    var draws = Ints(door.GetProperty("draws"));
                    return new ArenaWildernessDoorVector(cell[0], cell[1], door.GetProperty("kind").GetString()!, named[0],
                        named[1], draws[0], draws[1]);
                }).ToList();
                return new ArenaWildernessWindowVector(row.GetProperty("province").GetInt32(), row.GetProperty("local").GetInt32(),
                    window[0], window[1], Ints(row.GetProperty("chunks")), doors);
            })
        ];
    }

    private static int[] Ints(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(e => e.GetInt32())];
    }
}
