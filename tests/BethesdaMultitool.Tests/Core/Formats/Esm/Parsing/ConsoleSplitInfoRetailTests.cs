using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     SPLIT-INFO-SCHEMA, retail (RUN_BUCKET_B=1): the schema parser reads each Xbox 360 split INFO of the Skyrim and
///     Oblivion masters as one record, and leaves their Steam twins as they were. Every expected value was read from
///     the masters outside BMT by read-only scripts (TestOutput/matrix-plan-20261116/SPLIT-INFO-SCHEMA: measure/ for
///     the census, the speakers and lines, the splice and the examples; tools/split_examples.py for the example
///     records' stored subrecords, offsets, QSTI and the deleted-record census): the loader has to reproduce them. Each
///     fact runs only on the file whose SHA-256 was measured; another file is skipped, not failed. They were not
///     computed by a run of this class: its first run confirms them.
///     <para>
///         A speaker is the extractors' (the first nonzero ANAM, or a GetIsID that asserts the subject); a line is a
///         NAM1. The Skyrim console's response text resolves through its own Interface BSA tables, which these
///         scripts did not read; SK-X360-LINES oracle/lines.py did (December 17, 2026), and its text is pinned by
///         <see cref="Skyrim_xbox360_response_text_comes_from_its_own_string_tables" />.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ConsoleSplitInfoRetailTests
{
    private const string SkyrimXbox360Sha256 = "726e4e760dcddf9a7e2abe8d6a5c0460da6648e9f449cf6e471c7f4bd20777b5";
    private const string SkyrimSteamSha256 = "bc84992ac392672ae38dfa400307baef1e5c84d7c19aea3a7caf552916a5b6ed";
    private const string OblivionXbox360Sha256 = "ecaa3ad3dce778936a4d1ecfd21c5707c9ad189d1dce4e5eca6ab65ff8d46221";
    private const string OblivionSteamSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";

    private const uint SkyrimLines = 0x0001362F;
    private const uint OblivionLines = 0x0008587C;

    private static readonly int[] OneTwoThree = [1, 2, 3];
    private static readonly (uint, int)[] SkyrimEmotions = [(1, 75), (1, 50), (4, 50)];
    private static readonly (uint, int)[] OblivionEmotions = [(6, 90), (5, 50), (1, 90)];

    // 0x0001362F's three lines in the Xbox 360 tables (SK-X360-LINES oracle/lines.py).
    private static readonly string[] SkyrimTexts =
    [
        "I can't believe you did that. You people are monsters!",
        "You demand payment for protection and you can't even protect yourselves.",
        "Here, take your coin and tell Brynjolf to leave us alone."
    ];

    // 0x0001362F's two stored records spliced: the Steam record's order less NAM2 and NAM3
    // (tools/skyrim-example-fields.txt).
    private static readonly string[] SkyrimLinesOrder =
    [
        "VMAD", "ENAM", "CNAM", "TRDT", "NAM1", "TRDT", "NAM1", "TRDT", "NAM1", "CTDA", "CTDA", "CTDA", "CTDA", "CIS2",
        "CTDA", "CIS2", "CTDA", "CIS2", "CTDA", "CIS2"
    ];

    // 0x0008587C's two stored records spliced: the Steam record's order (tools/oblivion-example-fields.txt).
    private static readonly string[] OblivionLinesOrder =
    [
        "DATA", "QSTI", "TRDT", "NAM1", "NAM2", "TRDT", "NAM1", "NAM2", "TRDT", "NAM1", "NAM2", "CTDA", "CTDA", "SCHR",
        "SCDA", "SCTX", "SCRO"
    ];

    private static readonly string[] OblivionTexts =
    [
        "What have we here? A visitor?",
        "I'm afraid you've missed the party. The guest of honor has already left.",
        "You won't be leaving, though. I'll see to that now."
    ];

    /// <summary>
    ///     Skyrim Xbox 360 (2011-9-27): 59,507 stored INFO over 31,465 FormIDs, 28,042 pairs; 13,854 INFO with a
    ///     speaker and a line, 18,912 lines (measure/skyrim-x360-speakers.txt), none before the merge. 0x0001362F
    ///     (topic 0x0001360E, GetIsID 0x0001334D, base half at 0x13AE813, response half at 0x2713B2F) has three
    ///     responses in the PC order with its VMAD still read. Near miss: one typed INFO a stored record (59,507, no
    ///     speaker on any record with a line).
    /// </summary>
    [Fact]
    public async Task Skyrim_xbox360_master_reads_each_split_info_as_one_record()
    {
        var loaded = await LoadAsync(RealAssetPaths.Consoles.SkyrimX360Master(), SkyrimXbox360Sha256,
            "The Skyrim Xbox 360 master");
        var records = loaded.Records;
        Assert.Equal(BethesdaGame.Skyrim, records.Game);

        Assert.Equal(new InfoCensus(59507, 31465, 31465, 28042, 13770, 18828), Census(loaded));

        var info = Assert.Single(records.Dialogues, d => d.FormId == SkyrimLines);
        Assert.Equal(0x0001360Eu, info.TopicFormId);
        Assert.Equal(0x0001334Du, info.SpeakerFormId);
        Assert.Equal(OneTwoThree, info.Responses.Select(response => (int)response.ResponseNumber));
        Assert.Equal(SkyrimEmotions, info.Responses.Select(response => (response.EmotionType, response.EmotionValue)));
        Assert.All(info.Responses, response => Assert.Null(response.SoundFormId));

        var generic = Assert.Single(records.GenericRecords, r => r.RecordType == "INFO" && r.FormId == SkyrimLines);
        Assert.Equal(0x13AE813L, generic.Offset);
        Assert.Equal(0x2713B2FL, generic.SplitResponseDescriptor?.Offset);
        Assert.Equal(SkyrimLinesOrder, generic.ReadSubrecords()!.Select(subrecord => subrecord.Signature));
        Assert.NotNull(RecordScriptData.Read(generic, BethesdaGame.Skyrim));
    }

    /// <summary>
    ///     The text of every response of the Skyrim Xbox 360 master, resolved through its own
    ///     <c>Skyrim - Interface.bsa</c> tables (big-endian ids in the master, little-endian tables), equals an
    ///     independent Python read of the master and the archive (SK-X360-LINES oracle/lines.py, December 17, 2026):
    ///     34,427 responses of the 28,042 split FormIDs, every id in <c>strings\skyrim_english.ilstrings</c>, lines
    ///     FormID|number|text in ordinal order. Near miss: read little-endian, no NAM1 id is in the table.
    /// </summary>
    /// <returns>A task that completes when every response was compared.</returns>
    [Fact]
    public async Task Skyrim_xbox360_response_text_comes_from_its_own_string_tables()
    {
        var loaded = await LoadAsync(RealAssetPaths.Consoles.SkyrimX360Master(), SkyrimXbox360Sha256,
            "The Skyrim Xbox 360 master");
        var dialogues = loaded.Records.Dialogues;

        var lines = dialogues.SelectMany(static info => info.Responses.Select(response => string.Create(
            CultureInfo.InvariantCulture, $"{info.FormId:x8}|{response.ResponseNumber}|{response.Text}"))).ToList();
        lines.Sort(StringComparer.Ordinal);

        Assert.Equal(34_427, lines.Count);
        Assert.Equal("e6b4c7503efcbbd60f9b8028a4e1c8eef8578e48cebb962c4e821fc70ab72f2e", Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(lines.Select(static line => line + "\n"))))));
        var info = Assert.Single(dialogues, d => d.FormId == SkyrimLines);
        Assert.Equal(SkyrimTexts, info.Responses.Select(response => response.Text));
    }

    /// <summary>
    ///     The window's route on the Skyrim Xbox 360 master: the load-order selection view the Records and Dialogue
    ///     tabs read keeps all 31,465 INFO (no INFO record is deleted, no FormID is held by another type), each merged
    ///     pair one version. 0x0001362F's clone names its two stored records in Identity. Near miss: without leaving
    ///     the response halves out of the index, the 28,042 split FormIDs are ambiguous winners and only the 3,423
    ///     single INFO stay.
    /// </summary>
    [Fact]
    public async Task Skyrim_xbox360_window_route_keeps_every_merged_info()
    {
        var path = RealAssetPaths.Consoles.SkyrimX360Master();
        // Loaded alone: this fact clones every record of the master as the window does, so the Steam master is not
        // kept resident beside it (the cache's 600 MiB budget holds both parses; about 8 to 10 GB at the peak).
        var loaded = await LoadAsync(path, SkyrimXbox360Sha256, "The Skyrim Xbox 360 master", alone: true);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var order = PrimaryPluginOrder.Create(path!, [], PluginLoadOrder.ReadMasters);

        var view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], loaded.Records, scan)]);

        Assert.Equal(31465, view.Records.Dialogues.Count);
        Assert.Equal(31465, view.Records.GenericRecords.Count(record => record.RecordType == "INFO"));
        var lines = Assert.Single(view.Records.Dialogues, d => d.FormId == SkyrimLines);
        Assert.Equal(0x0001334Du, lines.SpeakerFormId);
        Assert.Equal(3, lines.Responses.Count);
        var clone = Assert.Single(view.Records.GenericRecords, r => r.RecordType == "INFO" && r.FormId == SkyrimLines);
        var row = Assert.Single(DecodedTreePropertyAdapter.Convert(clone, clone.DecodedTree!, null),
            entry => entry.Name == DecodedTreePropertyAdapter.StoredAsLabel);
        Assert.Equal("Two records, at file offsets 0x013AE813 and 0x02713B2F (the second holds the responses)",
            row.Value);
    }

    /// <summary>
    ///     Skyrim Steam, the control: one INFO a FormID, nothing to pair, the same 31,465 / 13,770 / 18,828 the console
    ///     master gives once merged. Near miss: a condition on the target or a quest alias taken for one on the speaker
    ///     (13,854 / 18,912).
    /// </summary>
    [Fact]
    public async Task Skyrim_steam_master_is_read_as_before()
    {
        var loaded = await LoadAsync(RealAssetPaths.Masters.Skyrim(), SkyrimSteamSha256, "Skyrim.esm");

        Assert.Equal(new InfoCensus(31465, 31465, 31465, 0, 13770, 18828), Census(loaded));
    }

    /// <summary>
    ///     Oblivion Xbox 360 (2006-2-13, little-endian): 28,811 stored INFO over 14,414 FormIDs, 14,397 pairs; 10,426
    ///     INFO with a speaker and a line, 13,823 lines (measure/oblivion-x360-speakers.txt). 0x0008587C (topic
    ///     0x000000C8, QSTI 0x00003961, GetIsID 0x000038B5, base half at 0xB9F0C5, response half at 0x1086EB3) has its
    ///     three lines and the PC order. Near miss: one typed INFO a stored record (28,811; the quest, speaker and text
    ///     in different records).
    /// </summary>
    [Fact]
    public async Task Oblivion_xbox360_master_reads_each_split_info_as_one_record()
    {
        // Loaded alone: the Steam master may be resident.
        var loaded = await LoadAsync(RealAssetPaths.Consoles.OblivionX360Master(), OblivionXbox360Sha256,
            "Oblivion.esm (Xbox 360)", alone: true);
        var records = loaded.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);

        Assert.Equal(new InfoCensus(28811, 14414, 14414, 14397, 10426, 13823), Census(loaded));

        var info = Assert.Single(records.Dialogues, d => d.FormId == OblivionLines);
        Assert.Equal(0x000000C8u, info.TopicFormId);
        Assert.Equal(0x00003961u, info.QuestFormId);
        Assert.Equal(0x000038B5u, info.SpeakerFormId);
        Assert.Equal(OneTwoThree, info.Responses.Select(response => (int)response.ResponseNumber));
        Assert.Equal(OblivionEmotions,
            info.Responses.Select(response => (response.EmotionType, response.EmotionValue)));
        Assert.Equal(OblivionTexts, info.Responses.Select(response => response.Text));

        var generic = Assert.Single(records.GenericRecords, r => r.RecordType == "INFO" && r.FormId == OblivionLines);
        Assert.Equal(0xB9F0C5L, generic.Offset);
        Assert.Equal(0x1086EB3L, generic.SplitResponseDescriptor?.Offset);
        Assert.Equal(OblivionLinesOrder, generic.ReadSubrecords()!.Select(subrecord => subrecord.Signature));
    }

    /// <summary>
    ///     Oblivion Steam, the control: one INFO a FormID, nothing to pair, 19,278 / 14,554 / 19,024
    ///     (measure/oblivion-pc-speakers.txt), and 0x0008587C's quest and lines as the console's merged record has
    ///     them.
    /// </summary>
    [Fact]
    public async Task Oblivion_steam_master_is_read_as_before()
    {
        var loaded = await LoadAsync(RealAssetPaths.Masters.Oblivion(), OblivionSteamSha256, "Oblivion.esm");

        Assert.Equal(new InfoCensus(19278, 19278, 19278, 0, 14554, 19024), Census(loaded));
        var info = Assert.Single(loaded.Records.Dialogues, d => d.FormId == OblivionLines);
        Assert.Equal(0x00003961u, info.QuestFormId);
        Assert.Equal(0x000038B5u, info.SpeakerFormId);
        Assert.Equal(OblivionTexts, info.Responses.Select(response => response.Text));
    }

    private static InfoCensus Census(UnifiedAnalysisResult loaded)
    {
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var records = loaded.Records;
        var attributed = records.Dialogues
            .Where(info => info.SpeakerFormId is not null && info.Responses.Count > 0)
            .ToList();
        return new InfoCensus(
            scan.MainRecords.Count(record => record.RecordType == "INFO"),
            records.Dialogues.Count,
            records.GenericRecords.Count(record => record.RecordType == "INFO"),
            records.GenericRecords.Count(record => record.SplitResponseDescriptor is not null),
            attributed.Count,
            attributed.Sum(info => info.Responses.Count));
    }

    /// <summary>
    ///     The master's parse after its SHA-256 matched the measured file. Never disposed: RealAssetEsmCache owns it,
    ///     and its records re-read their stored bytes through its open file.
    /// </summary>
    private static async Task<UnifiedAnalysisResult> LoadAsync(string? path, string sha256, string what,
        bool alone = false)
    {
        var ct = TestContext.Current.CancellationToken;
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage(what));
        Assert.SkipUnless(await Sha256OfAsync(path, ct) == sha256,
            $"{path} is not the measured {what} (SHA-256 {sha256}).");
        return alone
            ? await RealAssetEsmCache.LoadAloneAsync(path, ct)
            : await RealAssetEsmCache.LoadAsync(path, ct);
    }

    private static async Task<string> Sha256OfAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 1 << 20
        });
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }

    /// <summary>
    ///     Stored INFO headers, typed INFO, INFO generic records, merged pairs, typed INFO with a speaker and a line,
    ///     and their lines.
    /// </summary>
    private sealed record InfoCensus(int Stored, int Dialogues, int InfoRecords, int Merged, int Attributed, int Lines);
}
