using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): what the cells of the Morrowind masters place, by the type of the base record,
///     against counts read outside the app (TES3-PLACED-BASES oracle/totals.py). Before, 428 of Morrowind.esm's
///     placed creatures, 245 of its people and 20 of its weapons had a dialogue topic of the same id as their base.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3PlacedBaseRetailTests
{
    private static readonly HashSet<string> PlacedTypes = new(StringComparer.Ordinal)
    {
        "ACTI", "ALCH", "APPA", "ARMO", "BOOK", "CLOT", "CONT", "CREA", "DOOR", "INGR", "LEVC", "LIGH", "LOCK",
        "MISC", "NPC_", "PROB", "REPA", "STAT", "WEAP"
    };

    /// <summary>
    ///     Every base a file holds itself is a record that can be placed, and the creatures and people are counted as
    ///     actors. An expansion alone leaves the bases of Morrowind.esm open. The world view's placement lists hold
    ///     every creature, at its record's own scale where it has one, and no person (oracle/scaled.py).
    /// </summary>
    [Theory]
    [InlineData("steam", "Morrowind.esm", 863, 3_043, 316_116, 0, 0)]
    [InlineData("steam", "Tribunal.esm", 184, 166, 8_627, 6_476, 31)]
    [InlineData("steam", "Bloodmoon.esm", 250, 224, 22_492, 3_981, 85)]
    [InlineData("xbox-2002", "Morrowind.esm", 863, 3_043, 316_116, 0, 0)]
    [InlineData("xbox-goty", "Morrowind.esm", 1_350, 3_441, 354_363, 0, 116)]
    public async Task EveryPlacedObjectHasTheRecordItPlaces(string build, string file, int creatures, int people,
        int resolved, int open, int scaled)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = build switch
        {
            "xbox-2002" => DataFiles(RealAssetPaths.Consoles.MorrowindXboxBuild()),
            "xbox-goty" => DataFiles(RealAssetPaths.Consoles.MorrowindXboxGotyBuild()),
            _ => Path.GetDirectoryName(RealAssetPaths.Masters.Morrowind())
        };
        var path = folder is null ? null : Path.Combine(folder, file);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(file + " (" + build + ")"));

        var records = (await RealAssetEsmCache.LoadAsync(path!, TestContext.Current.CancellationToken)).Records;

        var types = records.GenericRecords.ToDictionary(static record => record.FormId,
            static record => record.RecordType);
        var bases = records.Cells.SelectMany(static cell => cell.PlacedObjects)
            .CountBy(placed => placed.BaseFormId == 0 ? "-" : types[placed.BaseFormId])
            .ToDictionary(StringComparer.Ordinal);
        Assert.Equal(open, bases.GetValueOrDefault("-"));
        Assert.Equal((creatures, people, resolved), (bases["CREA"], bases["NPC_"], bases.Values.Sum() - open));
        Assert.DoesNotContain(bases.Keys, static type => type != "-" && !PlacedTypes.Contains(type));
        var actors = records.Cells.SelectMany(static cell => cell.PlacedObjects)
            .CountBy(static placed => placed.RecordType).ToDictionary(StringComparer.Ordinal);
        Assert.Equal((creatures, people), (actors["ACRE"], actors["ACHR"]));

        var world = Assert.Single(records.Worldspaces);
        var cache = WorldMapOverlayBuilder.BuildCaptureCache(records, world, null);
        var drawn = records.Cells.SelectMany(cell => cache.GetPlacementList(cell).Select(static item => item.FormId))
            .ToHashSet();
        var placedActors = records.Cells.SelectMany(static cell => cell.PlacedObjects)
            .Where(static placed => placed.RecordType is "ACRE" or "ACHR").ToList();
        Assert.Equal(creatures, placedActors.Count(placed => drawn.Contains(placed.FormId)));
        Assert.DoesNotContain(placedActors, placed => placed.RecordType == "ACHR" && drawn.Contains(placed.FormId));
        Assert.Equal(scaled, placedActors.Count(static placed => placed.BaseScale is { } own && own != 1f));
    }

    /// <summary>
    ///     The three Steam masters merged place the 1,357 creatures and 3,441 people their files name
    ///     (oracle/cross.py): 60 creatures and 8 people are placed by an expansion but defined by Morrowind.esm, so
    ///     each is an actor only after the merge. Bethesda's own merge, the Game of the Year disc, places 3,441 people.
    /// </summary>
    [Fact]
    public async Task TheMergedMastersPlaceTheActorsOfAllThree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = Path.GetDirectoryName(RealAssetPaths.Masters.Morrowind());
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var sources = new List<SemanticSource>();
        foreach (var name in new[] { "Morrowind.esm", "Tribunal.esm", "Bloodmoon.esm" })
        {
            var path = Path.Combine(folder, name);
            Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(name));
            var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
            sources.Add(new SemanticSource
            {
                FilePath = path,
                FileType = AnalysisFileType.EsmFile,
                Records = loaded.Records,
                Resolver = loaded.Resolver
            });
        }

        var merged = new SemanticSourceSet(sources).BuildMergedRecords();
        Assert.NotNull(merged);
        Assert.Equal((1_297, 3_433), Actors(merged));
        // The pass writes into each cell's list, which the cached masters still hold.
        var own = merged with
        {
            Cells = [.. merged.Cells.Select(static cell => cell with { PlacedObjects = [.. cell.PlacedObjects] })]
        };
        Assert.Equal((1_357, 3_441), Actors(own.ResolvePlacedModels()));
    }

    private static (int Creatures, int People) Actors(RecordCollection records)
    {
        var types = records.Cells.SelectMany(static cell => cell.PlacedObjects)
            .CountBy(static placed => placed.RecordType).ToDictionary(StringComparer.Ordinal);
        return (types["ACRE"], types["ACHR"]);
    }

    private static string? DataFiles(string? build)
    {
        return build is null ? null : Path.Combine(build, "Data Files");
    }
}
