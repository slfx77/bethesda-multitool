using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the script and message-file records of the four Fallout builds of Sample/Builds
///     (F12-SCRIPT-RECORDS), loaded as the app loads an install (ClassicGameAnalyzer), pinned as integers measured with
///     the package's read-only census (tools/m1_census.py over the same builds, layered as each profile declares): the
///     script records (shipped, unlisted, not shipped), the bytes they keep, the message files and their entries, every
///     prototype's script word naming a record, no FormID stepped past a taken hash; then every shipped script's
///     listing, parsed from the bytes its record keeps and written with the context read back from the records, equals
///     the one <c>export scripts</c> writes from the install's file and context, and KILLIAN's record. These counts
///     were measured in Python, never through this C#: a mismatch on the first run is a pin to re-measure (and say
///     so), never a test to loosen. Two benchmarks (not gates) print the load's cost and the record view's.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutInstallRecordsRetailTests(ITestOutputHelper output)
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout1Steam = @"Builds\Fallout (2023-6-13, Steam - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";
    private const string Fallout2Steam = @"Builds\Fallout 2 (2022-7-1, Steam - Final)";

    private static void CheckTargetUseItems(RecordCollection records)
    {
        // Independent DAT1 and DAT2 reads found byte-identical PRO members on all four builds.
        // In Fallout 1's 1997 CD MASTER.DAT these start at 0xC94A466, 0xC94A2D4 and 0xC94A88F.
        CheckItem("ITEMS_00082", "Key", "Use on target", "0x00001000");
        CheckItem("ITEMS_00075", "Tool", "Use on target, other bits 0x0000A000", "0x0000B000");
        CheckItem("ITEMS_00101", "Lighter", null, "0x00000000");

        void CheckItem(string id, string name, string? meaning, string code)
        {
            var record = Assert.Single(records.GenericRecords, item => item.RecordType == "FPRO" && item.EditorId == id);
            Assert.Equal(name, record.FullName);
            Assert.Equal("0xA0000008", record.Fields["Flags"]);
            ClassicRecordFieldLabelsTests.CheckField(records.Game, record, "Extended flags", meaning, code);
        }
    }

    [Theory]
    [InlineData("fallout1-cd", 952, 68, 62, 3_492_074L, 648, 36_190, 31)]
    [InlineData("fallout1-steam", 952, 68, 62, 3_493_766L, 649, 36_407, 31)]
    [InlineData("fallout2-cd", 1_443, 195, 40, 15_453_054L, 833, 69_119, 86)]
    [InlineData("fallout2-steam", 1_443, 195, 40, 15_447_038L, 834, 69_214, 87)]
    public async Task TheRecordsHoldTheCensus(
        string build, int shipped, int unlisted, int notShipped, long codeBytes, int messageFiles, int entries,
        int scriptedPrototypes)
    {
        // Near misses the counts fail on: one record per SCRIPTS.LST line (14 and 15 names stand on two lines), no
        // record for an unshipped name (62 and 40 fewer), one message record per DIALOG file only (27 to 32 fewer), the
        // entries of the lookup (repeated numbers lost: 39 and 734 on the CDs), a prototype word read 1-based.
        var records = await LoadAsync(build);
        var scripts = Of(records, FalloutScriptRecordSource.RecordType);
        var files = Of(records, FalloutMessageRecordSource.RecordType);
        var context = FalloutRecordListingContext.Of(records);

        Assert.Equal(shipped, scripts.Count(IsShipped));
        Assert.Equal(unlisted, scripts.Count(record => (record.FormId & FalloutScriptRecordIds.UnlistedBit) != 0));
        Assert.Equal(notShipped, scripts.Count(record => !IsShipped(record)));
        Assert.DoesNotContain(scripts, record => record.Fields.ContainsKey(FalloutScriptRecordSource.CodeOmittedField));
        Assert.Equal(codeBytes, scripts.Sum(record => (long)(FalloutScriptRecordSource.CodeOf(record)?.Length ?? 0)));
        Assert.Equal(messageFiles, files.Count);
        Assert.Equal(entries, files.Sum(record => (int)record.Fields[FalloutMessageRecordSource.EntriesField]!));
        Assert.Equal(entries, files.Sum(record => FalloutMessageRecordSource.EntriesOf(record).Count));
        Assert.Equal(records.GenericRecords.Count, records.GenericRecords.Select(record => record.FormId).Distinct()
            .Count());
        Assert.DoesNotContain(scripts,
            record => record.Fields.ContainsKey(FalloutScriptRecordSource.IdCollidesWithField));
        Assert.DoesNotContain(files,
            record => record.Fields.ContainsKey(FalloutMessageRecordSource.IdCollidesWithField));
        var words = records.GenericRecords
            .Where(record => record.RecordType == FalloutRecordSource.PrototypeRecordType &&
                             record.Fields.GetValueOrDefault("Script") is uint)
            .Select(record => (int)((uint)record.Fields["Script"]! & 0xFFFFFF))
            .ToList();
        Assert.Equal(scriptedPrototypes, words.Count);
        Assert.All(words, line => Assert.NotNull(context.ScriptRecordForLine(line)));
        CheckTargetUseItems(records);
    }

    [Theory]
    [InlineData("fallout1-cd")]
    [InlineData("fallout1-steam")]
    [InlineData("fallout2-cd")]
    [InlineData("fallout2-steam")]
    public async Task EveryScriptsListingFromItsRecordIsTheInstallsListing(string build)
    {
        // The record side parses the bytes the record keeps (its Code field), named as the record view names them,
        // and reads SCRIPTS.LST and the message files back from the records; export scripts reads the file and both
        // from the install. Every listing must be the same text. (An install with no SCRIPTS.LST would differ in the
        // listing's header line: the records' list is then empty, the install's absent; the four builds ship one.)
        var records = await LoadAsync(build);
        var (game, root) = Locate(build);
        var context = FalloutRecordListingContext.Of(records);
        var byStem = Of(records, FalloutScriptRecordSource.RecordType)
            .Where(record => FalloutScriptRecordSource.CodeOf(record) is not null)
            .ToDictionary(record => FalloutScriptRecordSource.StemOf(record)!, StringComparer.OrdinalIgnoreCase);
        using var install = FalloutScriptInstall.Open(game, root);
        var differing = new List<string>();
        var compared = 0;
        foreach (var source in install.ListScripts(TestContext.Current.CancellationToken))
        {
            if (!install.TryReadScript(source, out var file, out _))
            {
                continue;
            }

            compared++;
            if (!byStem.TryGetValue(source.Stem, out var record))
            {
                differing.Add(source.Stem + " (no record keeps its bytes)");
                continue;
            }

            var path = (string)record.Fields[FalloutScriptRecordSource.FileField]!;
            if (!FalloutScriptFile.TryParse(FalloutScriptRecordSource.CodeOf(record)!, EnginePath.FileName(path),
                    game, out var fromRecord, out var error))
            {
                differing.Add(source.Stem + " (" + error + ")");
                continue;
            }

            if (FalloutScriptListing.Write(file, install.ListingContext) !=
                FalloutScriptListing.Write(fromRecord, context.ListingContext))
            {
                differing.Add(source.Stem);
            }
        }

        Assert.True(compared > 900, compared.ToString(CultureInfo.InvariantCulture));
        Assert.Empty(differing);
    }

    [Theory]
    [InlineData("fallout1-cd")]
    [InlineData("fallout1-steam")]
    public async Task KilliansRecordNamesHisListCarrierAndConversation(string build)
    {
        // Killian is SCRIPTS.LST line 46, list 47 (fallout-classic.md, the list rule); his prototype (00000079.PRO,
        // word 0x0400002E) carries him. Steps and lines are DESIGN-F12 drawing 1's (the design's model: 61 steps; 93
        // procedures with a line, 58 reached), never run through this C# before: a mismatch is a pin to re-measure.
        var records = await LoadAsync(build);
        var killian = Assert.Single(Of(records, FalloutScriptRecordSource.RecordType),
            record => record.EditorId == "Killian");

        Assert.True(FalloutRecordDetailBuilder.TryBuild(killian, records, records.CreateResolver(),
            FalloutRecordFixtures.Strings, out var model));
        var sections = model!.Sections.ToDictionary(section => section.Title);

        Assert.Equal(0x5600002Fu, killian.FormId);
        Assert.Equal("Killian, law enforcement in Junktown", killian.FullName);
        Assert.Contains(sections["Carried by"].Entries.Single(entry => entry.Label == "Prototypes").Items!,
            item => item.Label == "Killian Darkwater");
        Assert.Contains(sections["Conversation"].Entries, entry => entry.OpensInDialogue);
        Assert.StartsWith("61:", sections["Conversation"].Entries.Single(entry => entry.Label == "Steps").Value,
            StringComparison.Ordinal);
        Assert.Equal("93, 58 of them reached",
            sections["Conversation"].Entries.Single(entry => entry.Label == "Procedures with a line").Value);
    }

    /// <summary>
    ///     A measurement, not a gate (the slice's named risk: every script and message file is read and inflated at
    ///     every open, though none is decoded): the time of the install's load with the script and message-file
    ///     records, against the prototypes alone, on the Fallout 2 CD, once each after one warm-up. Nothing about time
    ///     is asserted.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Benchmark)]
    public void TheLoadCostOfTheScriptAndMessageRecords()
    {
        var (game, root) = Locate("fallout2-cd");
        var token = TestContext.Current.CancellationToken;
        FalloutInstallRecords.Populate(root, game, new RecordCollection { Game = game }, token);

        var prototypesOnly = Stopwatch.StartNew();
        FalloutRecordSource.Populate(root, new RecordCollection { Game = game }, game, token);
        prototypesOnly.Stop();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var all = Stopwatch.StartNew();
        var records = new RecordCollection { Game = game };
        FalloutInstallRecords.Populate(root, game, records, token);
        all.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Fallout 2 CD: prototypes alone {prototypesOnly.ElapsedMilliseconds} ms"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"with scripts and message files {all.ElapsedMilliseconds} ms, {allocated / (1024 * 1024)} MiB allocated"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{records.GenericRecords.Count} records"));
        Assert.NotEmpty(records.GenericRecords);
    }

    /// <summary>
    ///     A measurement, not a gate (the Records panel builds a script's view on the UI thread when the record is
    ///     selected): the time FalloutRecordDetailBuilder.TryBuild takes for every script record of the Fallout 2 CD,
    ///     after one warm-up build, printed for BHRNDDST (the largest script, 485,492 bytes) and the five slowest, with
    ///     the total. Nothing about time is asserted; the figures decide whether the build moves off the UI thread
    ///     (F12-SCRIPT-RECORDS NOTES, "Fix pass").
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Benchmark)]
    public void TheViewCostOfTheScripts()
    {
        var (game, root) = Locate("fallout2-cd");
        var records = new RecordCollection { Game = game };
        FalloutInstallRecords.Populate(root, game, records, TestContext.Current.CancellationToken);
        var resolver = records.CreateResolver();
        var scripts = Of(records, FalloutScriptRecordSource.RecordType);
        Assert.True(FalloutRecordDetailBuilder.TryBuild(scripts[0], records, resolver, out _));

        var times = new List<(string Name, double Milliseconds)>();
        var total = Stopwatch.StartNew();
        foreach (var script in scripts)
        {
            var one = Stopwatch.StartNew();
            Assert.True(FalloutRecordDetailBuilder.TryBuild(script, records, resolver, out _));
            one.Stop();
            times.Add((FalloutScriptRecordSource.StemOf(script) ?? script.EditorId ?? "?",
                one.Elapsed.TotalMilliseconds));
        }

        total.Stop();
        var largest = Assert.Single(times,
            time => string.Equals(time.Name, "BHRNDDST", StringComparison.OrdinalIgnoreCase));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Fallout 2 CD: {times.Count} script views in {total.ElapsedMilliseconds} ms"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"BHRNDDST (485,492 bytes): {largest.Milliseconds:F1} ms"));
        foreach (var (name, milliseconds) in times.OrderByDescending(time => time.Milliseconds).Take(5))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {name}: {milliseconds:F1} ms"));
        }
    }

    private static async Task<RecordCollection> LoadAsync(string build)
    {
        var (_, root) = Locate(build);
        var result = await ClassicGameAnalyzer.LoadAsync(root, TestContext.Current.CancellationToken);
        return result.Records;
    }

    private static (BethesdaGame Game, string Root) Locate(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(build switch
        {
            "fallout1-cd" => Fallout1Cd,
            "fallout1-steam" => Fallout1Steam,
            "fallout2-cd" => Fallout2Cd,
            _ => Fallout2Steam
        });
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        return (game, root);
    }

    private static List<GenericEsmRecord> Of(RecordCollection records, string type)
    {
        return records.GenericRecords.Where(record => record.RecordType == type).ToList();
    }

    private static bool IsShipped(GenericEsmRecord record)
    {
        return !record.Fields.ContainsKey(FalloutScriptRecordSource.ShippedField);
    }
}
