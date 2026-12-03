using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     Opt-in measurement (<c>RUN_BUCKET_B=1</c>) of the Assets pane's file-to-map mapping over every classic install the
///     corpus holds (assets preview rework, design 11.2): each install, found from <c>Sample/Catalog/catalog.json</c> by
///     <see cref="CorpusInstallEnumerator" />, is opened as Explore opens it, its Assets tree walked, every leaf mapped with
///     its layer source, and the catalog loaded twice.
/// </summary>
/// <remarks>
///     <para>
///         Precision: every entry an exact adapter names for a leaf is listed (a miss names the leaf). Recall: every
///         top-level entry of a file-backed form is named by some leaf (<see cref="ClassicWorldAssetRecall" />). On an image
///         or JAR install whose tree shows the archive its map files hide in as one leaf (Arena's GLOBAL.BSA on the CD,
///         Oblivion PSP's GR.ARC on a UMD, Dawnstar's datfiles.lmp), a miss is expected entry by entry, only when the
///         entry's own file is no leaf of the tree (<see cref="ClassicWorldAssetRecall.MissesHiddenFrom" />), so a loose
///         file the tree shows still fails. The second catalog load must return the same entries (the sources cache their
///         catalogs); both loads are timed.
///     </para>
///     <para>
///         The first run writes every input's counts (leaves, mapped leaves, distinct entries named, top-level and child
///         entries, recalled, expected misses, excluded child forms, catalog milliseconds) and every refused candidate to
///         <c>TestOutput/classic-world-asset-entries-&lt;yyyymmdd&gt;/report.json</c>; the follow-up package pins those
///         counts as constants. An adapter whose precision fails on a directory build is made non-exact by that measurement.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicWorldAssetEntryRetailTests(ITestOutputHelper output)
{
    /// <summary>The report's JSON layout.</summary>
    private static readonly JsonSerializerOptions ReportJson = new() { WriteIndented = true };

    /// <summary>
    ///     The classic games whose install has no world adapter: Van Buren opens as an install since VB-OPEN, and its
    ///     levels open from data\Maps.grp as an archive, not through Explore's world source. Such an install is
    ///     reported, not failed; one that gains an adapter fails until it leaves this set.
    /// </summary>
    private static readonly HashSet<BethesdaGame> GamesWithoutWorldAdapter = [BethesdaGame.VanBuren];

    /// <summary>The archives each game's map files hide in on an image or JAR install, shown there as one leaf.</summary>
    private static readonly Dictionary<BethesdaGame, string> NestedPackNames = new()
    {
        [BethesdaGame.Arena] = "GLOBAL.BSA",
        [BethesdaGame.OblivionPsp] = "GR.ARC",
        [BethesdaGame.Dawnstar] = "datfiles.lmp"
    };

    /// <summary>
    ///     Every corpus install's leaves name only listed entries (exact adapters), every top-level file-backed entry is
    ///     named by a leaf or expected missing, and the second catalog load returns the cached entries; the report is
    ///     written either way.
    /// </summary>
    [Fact]
    public async Task EveryCorpusInstall_MapsItsLeavesToListedEntries_AndRecallsItsFileBackedEntries()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var scan = CorpusInstallEnumerator.Enumerate();
        Assert.SkipWhen(scan.Installs.Count == 0,
            "No classic install found in Sample/Catalog/catalog.json's builds and media, or in Steam.");

        var failures = new List<string>();
        var rows = new JsonArray();
        var generation = 0L;
        foreach (var install in scan.Installs)
        {
            token.ThrowIfCancellationRequested();
            rows.Add(await MeasureAsync(install, ++generation, failures, token));
        }

        var report = new JsonObject
        {
            ["generated"] = DateTime.Now.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            ["inputs"] = rows,
            ["refused"] = new JsonArray(scan.Refusals
                .Select(static refusal => (JsonNode)new JsonObject
                {
                    ["build"] = refusal.Build, ["path"] = refusal.Path, ["reason"] = refusal.Reason
                })
                .ToArray())
        };
        var path = WriteReport(report);
        output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{scan.Installs.Count} inputs, {scan.Refusals.Count} refused candidates; report: {path}"));

        Assert.True(failures.Count == 0,
            "Asset-to-entry mapping failures:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    /// <summary>Opens one install as Explore does, maps its leaves, loads its catalog twice and measures it.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The world source's generation.</param>
    /// <param name="failures">Collects every failure, naming the input.</param>
    /// <param name="token">Cancels the measurement.</param>
    /// <returns>The input's report row.</returns>
    private static async Task<JsonObject> MeasureAsync(CorpusInstallEnumerator.Install install, long generation,
        List<string> failures, CancellationToken token)
    {
        var row = new JsonObject
        {
            ["build"] = install.Build,
            ["path"] = install.Path,
            ["kind"] = install.Kind.ToString(),
            ["game"] = install.Game.ToString()
        };
        var plan = ExploreSourcePlanner.Create(install.Path, token);
        await using var source = BethesdaBrowseSource.Open(plan);
        var session = source.Session;
        await using var world = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, generation);
        var withoutAdapter = session.Profile is { } profile && GamesWithoutWorldAdapter.Contains(profile.Game);
        if (world is null)
        {
            if (withoutAdapter)
            {
                row["worldAdapter"] = "none, as stated for this game";
                return row;
            }

            failures.Add(install.Path + ": Explore opened no world adapter (profile " +
                         (session.Profile?.Game.ToString() ?? "none") + ")");
            row["error"] = "no world adapter";
            return row;
        }

        if (withoutAdapter)
        {
            failures.Add(install.Path + ": " + session.Profile!.Game +
                         " now has a world adapter; drop it from GamesWithoutWorldAdapter");
        }

        var leaves = AssetTreeWalk.Leaves(session.Root).ToArray();
        var produced = new Dictionary<string, string>(StringComparer.Ordinal);
        var mapped = 0;
        foreach (var leaf in leaves)
        {
            if (world.EntryForAsset(leaf.VirtualPath, leaf.Source) is not { } entryId)
            {
                continue;
            }

            mapped++;
            produced.TryAdd(entryId, leaf.VirtualPath);
        }

        WorldCatalog first;
        WorldCatalog second;
        var timer = Stopwatch.StartNew();
        try
        {
            first = await world.LoadCatalogAsync(token);
            var firstMilliseconds = timer.Elapsed.TotalMilliseconds;
            timer.Restart();
            second = await world.LoadCatalogAsync(token);
            row["catalogMilliseconds"] = Math.Round(firstMilliseconds, 1);
            row["cachedCatalogMilliseconds"] = Math.Round(timer.Elapsed.TotalMilliseconds, 1);
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException or
                                            NotSupportedException or ArgumentException)
        {
            failures.Add(install.Path + ": the catalog did not load: " + failure.Message);
            row["error"] = failure.Message;
            return row;
        }

        if (!first.Entries.Select(static entry => entry.Id).SequenceEqual(second.Entries.Select(static entry => entry.Id)))
        {
            failures.Add(install.Path + ": the second catalog load returned other entries");
        }

        var unlisted = ClassicWorldAssetRecall.UnlistedIds(first, produced.Keys);
        if (world.AssetEntriesAreExact)
        {
            failures.AddRange(unlisted.Select(id =>
                install.Path + ": leaf " + produced[id] + " maps to " + id + ", which the catalog does not list"));
        }

        // A miss is expected only on an image or JAR install that shows its game's pack as one leaf, and then entry by
        // entry: only for an entry whose own file is no leaf of the tree; and for a 1995 Daggerfall demo's region,
        // which opens no view and whose loose tables open nothing (IsLooseTablesRegion).
        var nestedPack = NestedPackNames.TryGetValue(install.Game, out var packName) &&
                         install.Kind is CorpusInstallEnumerator.InstallKind.DiscImage
                             or CorpusInstallEnumerator.InstallKind.Jar &&
                         leaves.Any(leaf => leaf.Name.Equals(packName, StringComparison.OrdinalIgnoreCase));
        var insidePack = ClassicWorldAssetRecall.MissesHiddenFrom(leaves.Select(static leaf => leaf.Name));
        var recall = ClassicWorldAssetRecall.Check(first, produced.Keys,
            entry => (nestedPack && insidePack(entry)) || IsLooseTablesRegion(install.Game, entry));
        failures.AddRange(recall.Failures.Select(id => install.Path + ": no leaf names the entry " + id));

        row["leaves"] = leaves.Length;
        row["mappedLeaves"] = mapped;
        row["entriesNamed"] = produced.Count;
        row["unlistedNamed"] = unlisted.Count;
        row["exact"] = world.AssetEntriesAreExact;
        row["entries"] = first.Entries.Count;
        row["topLevelEntries"] = recall.TopLevelEntries;
        row["childEntries"] = recall.ChildEntries;
        row["recalled"] = recall.Recalled;
        row["expectedMisses"] = recall.ExpectedMisses.Count;
        row["failures"] = recall.Failures.Count;
        row["otherEntries"] = recall.OtherEntries;
        var excluded = new JsonObject();
        foreach (var (form, count) in recall.ExcludedChildForms)
        {
            excluded[form] = count;
        }

        row["excludedChildForms"] = excluded;
        return row;
    }

    /// <summary>
    ///     Whether a missed entry is a 1995 Daggerfall demo's region (DF95-REGION-TABLES): a Daggerfall region that
    ///     offers no view, which only the demos' loose region tables make (every MAPS.BSA region opens the world map).
    ///     Their loose MAP*.058 files open nothing (DF-MAPTABLE-LOOSE), so no leaf names it; whether they should is an
    ///     open question for the review page.
    /// </summary>
    private static bool IsLooseTablesRegion(BethesdaGame game, WorldEntry entry)
    {
        return game == BethesdaGame.Daggerfall && entry.Capabilities == WorldCapabilities.None &&
               entry.Id.StartsWith(DaggerfallWorldIds.RegionPrefix, StringComparison.Ordinal);
    }

    /// <summary>Writes the report under the repository's TestOutput, dated.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The file written.</returns>
    private static string WriteReport(JsonObject report)
    {
        var directory = Path.Combine(SourceContract.RepoRoot, "TestOutput", "classic-world-asset-entries-" +
            DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "report.json");
        File.WriteAllText(path, report.ToJsonString(ReportJson));
        return path;
    }
}
