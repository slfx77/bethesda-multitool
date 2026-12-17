using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     QUEST-LOG-NESTED, retail (RUN_BUCKET_B=1): every quest's Stages list on the original Skyrim.esm, its Xbox 360
///     master, Special Edition's master, Fallout4.esm and Fallout 76's NW.esm, each loaded alone. One line per Stages
///     row, "{FormID:X8}|{label}|{value}", quests by FormID ascending, and the SHA-256 of those lines is pinned with
///     the row counts. The figures were predicted by an emulation of the decoder's new walk and of QuestProfile over
///     the generated schemas and the plugins' own string tables (QUEST-LOG-NESTED tools/profile_rows.py,
///     measure/rows-*.txt and rows-*.tsv, which hold every line), not from a run of BMT. The three Skyrim masters give
///     the same lines (Special Edition's re-measured December 17, 2026: SE-QUEST-LOG/oracle), though Special
///     Edition's string tables are other files.
///     <para>
///         Every log entry row is text read from the plugin's string tables, so each pin names the plugin and its
///         three tables by size and SHA-256 (the tables through <see cref="StringTableIdentity" />, the digests
///         LocalizedNestedStringRetailTests pins) and skips on another file (a depot update of the plugin, of a
///         localization archive or of the loose Data\Strings): only the pinned files can fail the counts.
///     </para>
///     <para>
///         The pinned HEAD digest is a consistency check, not a control: HEAD's rows are derived from the lines the
///         digest already pins (the log entry rows dropped, a flags list cut to its last value) and must hash to the
///         digest the same emulation measured on the old walk (771, 921 and 230 log entry rows; 9 and 54 stages whose
///         log entries' flags differ), so it cannot fail once the digest holds; it records that the retail rows differ
///         from HEAD's. The near miss that discriminates is the default suite's
///         QuestLogEntriesTests.The_signed_children_walk_showed_no_log_text_and_the_last_flags, computed by production
///         code.
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class QuestLogEntriesRetailTests
{
    private const string SkyrimDigest = "66c6021715582c86010cc7bc844406fda57bc00cf049aeb08fa361f36ee48fbd";
    private const string SkyrimHeadDigest = "a92ea39ef790ecc184d57ebf1ddadca396b560aeafb539e689d89ad92e7ccb34";

    private static readonly string[] CwObjStages =
    [
        "[1]|Flags 0x00",
        "[1] Log Entry 1|I will help General Tullius quell the Stormcloak rebellion and reunite Skyrim by restoring " +
        "Imperial control.",
        "[1] Log Entry 2|I will help Ulfric Stormcloak liberate Skyrim from Imperial control.",
        "[255]|Flags 0x01",
        "[255] Log Entry 1|We have successfully quelled the rebellion by killing Ulfric Stormcloak and have reunited " +
        "Skyrim under Imperial control.",
        "[255] Log Entry 2|We have won the war by taking Solitude and killing General Tullius, and have liberated " +
        "Skyrim from Imperial control."
    ];

    // DBDestroy's stage 200: two log entries, flags 0x01 (with the text) and 0x00; HEAD showed "Flags 0x00".
    private static readonly string[] DbDestroyStage200 =
    [
        "[200]|Flags 0x01, 0x00",
        "[200] Log Entry 1|After killing Astrid, the leader of the Dark Brotherhood, I was commissioned by " +
        "Commander Maro to wipe out the assassins' Sanctuary. I did so, and was rewarded for my efforts. Of course, " +
        "it will now be impossible for me to join the shadowy organization..."
    ];

    private static readonly string[] Mq103Stages =
    [
        "[10]|Flags 0x00",
        "[10] Log Entry|Diamond City is the largest settlement in the Commonwealth. It's the best place to begin the " +
        "search for Shaun.",
        "[20]|Flags 0x00",
        "[25]|Flags 0x00",
        "[30]|Flags 0x00",
        "[30] Log Entry|I've discovered that Diamond City is the home of a detective, Nick Valentine. He might be " +
        "able to help me find Shaun.",
        "[100]|Flags 0x01",
        "[100] Log Entry|I need to find Nick Valentine, the detective who could help me locate Shaun. Nick was last " +
        "seen heading to Park Street Station on a case.",
        "[1000]|Flags 0x00"
    ];

    private static readonly Pin Skyrim = new("Skyrim.esm", RealAssetPaths.Masters.Skyrim, 249_371_467,
        "bc84992ac392672ae38dfa400307baef1e5c84d7c19aea3a7caf552916a5b6ed", StringTableIdentity.Skyrim, 1811, 5991,
        771, 9, SkyrimDigest, SkyrimHeadDigest);

    // The console's tables, in Skyrim - Interface.bsa, are byte-identical to the PC's loose ones.
    private static readonly Pin SkyrimXbox360 = new("Skyrim.esm (Xbox 360)", RealAssetPaths.Consoles.SkyrimX360Master,
        356_830_925, "726e4e760dcddf9a7e2abe8d6a5c0460da6648e9f449cf6e471c7f4bd20777b5", StringTableIdentity.Skyrim,
        1811, 5991, 771, 9, SkyrimDigest, SkyrimHeadDigest);

    // Special Edition's tables, in its Skyrim - Interface.bsa, are other files than the original's; the rows are not.
    private static readonly Pin SkyrimSpecialEdition = new("Skyrim.esm (Special Edition)",
        () => RealAssetPaths.SteamGameFile("Skyrim Special Edition", Path.Combine("Data", "Skyrim.esm")), 249_752_131,
        "e198c3b85e5e48e0c92a6580d8f66e644256b68d812ee32b61735cf9b753df73", StringTableIdentity.SkyrimSpecialEdition,
        1811, 5991, 771, 9, SkyrimDigest, SkyrimHeadDigest);

    private static readonly Pin Fallout4 = new("Fallout4.esm", RealAssetPaths.Masters.Fallout4, 330_776_576,
        "a3fa1e66d75f80f33f864bf471d25b27f48c1cdbb97acb55c4df83b64ccee1d9", StringTableIdentity.Fallout4, 1336, 9601,
        921, 54,
        "4af35ac3e4b739de9d9f9708c9d6afa78c2222bc2584d7d91ae95b16cf9c4239",
        "bd3df141648ede6c720942c65ec0c4eb4abe6e69b4c353bf2da459371d8d1c80");

    // The NW.esm of the December 11, 2026 update gives the same rows as the one first measured (NW-PINS-2/oracle).
    private static readonly Pin Nw = new("NW.esm", () => RealAssetPaths.SteamGameFile("Fallout76", @"Data\NW.esm"),
        28_614_294, "c2cc8098cc011abf8589b78898b7ed9ea9a33ad85b1b8320f8bf54ed571fd5cd", StringTableIdentity.Fallout76Nw,
        49, 1105, 230, 0,
        "2bfe3adabf3b4ba987cdd75ce4118161a50b204eda9452a45bb6ba0cce25949b",
        "50d8920eb1730d516f413ce095712ea93b0312dbf422963792a93f52fc01185d");

    [Fact]
    public async Task SkyrimEsm_StagesShowTheirLogEntries()
    {
        var rows = await RowsAsync(Skyrim);

        Assert.Equal(CwObjStages, Quest(rows, 0x00029940));
        Assert.Equal(DbDestroyStage200, Quest(rows, 0x000934FB).Where(row => row.StartsWith("[200]",
            StringComparison.Ordinal)));
        // DA15Return (no log text): its rows are HEAD's, as SkyrimRecordViewsRetailTests pins them through the window.
        Assert.Equal(["[0]|Flags 0x00", "[10]|Flags 0x00", "[200]|Flags 0x00"], Quest(rows, 0x0010FF8F));
    }

    [Fact]
    public async Task SkyrimXbox360Esm_StagesShowTheSameLogEntries()
    {
        var rows = await RowsAsync(SkyrimXbox360);

        Assert.Equal(CwObjStages, Quest(rows, 0x00029940));
    }

    [Fact]
    public async Task SkyrimSpecialEditionEsm_StagesShowTheSameLogEntries()
    {
        var rows = await RowsAsync(SkyrimSpecialEdition);

        Assert.Equal(CwObjStages, Quest(rows, 0x00029940));
        Assert.Equal(DbDestroyStage200, Quest(rows, 0x000934FB).Where(row => row.StartsWith("[200]",
            StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Fallout4Esm_StagesShowTheirLogEntries()
    {
        var rows = await RowsAsync(Fallout4);

        Assert.Equal(Mq103Stages, Quest(rows, 0x000229E5));
    }

    [Fact]
    public Task Fallout76Nw_StagesShowTheirLogEntries()
    {
        return RowsAsync(Nw);
    }

    /// <summary>
    ///     Loads the pinned plugin alone (skipped unless it and its string tables are the pinned files), builds
    ///     QuestProfile for each quest, and checks the counts, the digest and the pinned HEAD digest; returns the lines
    ///     for the named-quest checks.
    /// </summary>
    private static async Task<List<string>> RowsAsync(Pin pin)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = pin.Resolve();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(pin.Plugin));
        var (size, sha256) = PluginIdentity(path);
        Assert.SkipWhen(size != pin.Size || !string.Equals(sha256, pin.Sha256, StringComparison.Ordinal),
            $"{path} is not the pinned file ({pin.Size:N0} B, {pin.Sha256}); the pin needs re-measuring.");
        var tables = StringTableIdentity.Of(path);
        Assert.SkipWhen(tables != pin.Tables,
            $"{pin.Plugin}'s string tables are not the pinned ones ({tables}); the pin needs re-measuring.");

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);
        var lines = new List<string>();
        var quests = 0;
        foreach (var record in records.GenericRecords.Where(r => r.RecordType == "QUST").OrderBy(r => r.FormId))
        {
            quests++;
            // DecodedTree decodes on each read when a tree source is attached: read it once.
            if (record.DecodedTree is not { Count: > 0 } tree)
            {
                continue;
            }

            var model = new QuestProfile().Build(record.FormId, record.EditorId, record.FullName, tree, records.Game,
                resolver, records);
            lines.AddRange(StageItems(model).Select(item => $"{record.FormId:X8}|{item.Label}|{item.Value}"));
        }

        var logRows = lines.Count(line => line.Split('|')[1].Contains(" Log Entry", StringComparison.Ordinal));
        var flagLists = lines.Count(line => line.Split('|', 3)[2].StartsWith("Flags ", StringComparison.Ordinal) &&
                                            line.Contains(", ", StringComparison.Ordinal));
        var digest = Digest(lines);
        Assert.True(quests == pin.Quests && lines.Count == pin.Lines && logRows == pin.LogRows &&
                    flagLists == pin.FlagLists && digest == pin.Digest,
            $"{pin.Plugin}: {quests} quests, {lines.Count} lines, {logRows} log entry rows, {flagLists} flag lists, " +
            $"sha256 {digest}; pinned {pin.Quests}, {pin.Lines}, {pin.LogRows}, {pin.FlagLists}, {pin.Digest}. " +
            "First lines:\n" + string.Join("\n", lines.Take(5)));

        // Consistency check of the pinned HEAD digest (not a control: a function of the lines pinned above): the same
        // rows as HEAD showed them hash to the digest the emulation measured on the old walk.
        var head = lines.Where(line => !line.Split('|')[1].Contains(" Log Entry", StringComparison.Ordinal))
            .Select(HeadRow).ToList();
        Assert.Equal(pin.HeadDigest, Digest(head));
        return lines;
    }

    // A stage row as HEAD showed it: a nested stage's flags list was its last log entry's flags alone.
    private static string HeadRow(string line)
    {
        var parts = line.Split('|', 3);
        var value = parts[2];
        if (!value.StartsWith("Flags ", StringComparison.Ordinal) || !value.Contains(", ", StringComparison.Ordinal))
        {
            return line;
        }

        return $"{parts[0]}|{parts[1]}|Flags {value[(value.LastIndexOf(", ", StringComparison.Ordinal) + 2)..]}";
    }

    private static List<string> Quest(List<string> lines, uint formId)
    {
        var prefix = $"{formId:X8}|";
        return lines.Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
            .Select(line => line[prefix.Length..]).ToList();
    }

    private static IEnumerable<RecordDetailListItem> StageItems(RecordDetailModel model)
    {
        return model.Sections.Where(section => section.Title == "Stages")
            .SelectMany(section => section.Entries)
            .SelectMany(entry => entry.Items ?? []);
    }

    private static string Digest(List<string> lines)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(
            lines.Select(line => line + "\n")))));
    }

    private static (long Size, string Sha256) PluginIdentity(string path)
    {
        using var stream = File.OpenRead(path);
        return (stream.Length, Convert.ToHexStringLower(SHA256.HashData(stream)));
    }

    private sealed record Pin(
        string Plugin,
        Func<string?> Resolve,
        long Size,
        string Sha256,
        StringTableIdentity.Tables Tables,
        int Quests,
        int Lines,
        int LogRows,
        int FlagLists,
        string Digest,
        string HeadDigest);
}
