using System.Security.Cryptography;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     CONSOLE-DIAL-SELECTION, retail (RUN_BUCKET_B=1): the Dialogue tab's route on the Fallout 3 Xbox 360 and the New
///     Vegas Xbox 360 and PS3 masters. The tab reads the load-order selection view of the opened master
///     (LoadOrder.GetSelectedViewAsync, LoadOrderSelectionView.FromParsedSources over the parse and its scan); on build
///     69 that view held no INFO at all (look 110, November 30, 2026: "Topic INFO coverage: 0/6381 topics have INFOs"
///     and "0/18215"), because every console INFO is two stored records with one FormID and both headers were
///     indexed. The view now keeps, of each INFO, the header at the merged INFO's own Offset (the record holding its
///     lines), the pairing FalloutDialogueSpeakers requires. Every expected value was read from the masters outside
///     BMT by a read-only script (TestOutput/matrix-plan-20261116/CONSOLE-DIAL-SELECTION/tools/console_info_halves.py,
///     outputs in measure/): the stored INFO headers, the FormIDs, the two records of the pinned INFO with their
///     offsets and NAM1 lines. The pinned INFO are the ones look 110 searched for. Each fact runs only on the file
///     whose SHA-256 was measured; another file is skipped, not failed. They were not computed by a run of this class:
///     its first run confirms them.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutConsoleSplitInfoRetailTests
{
    private const string Fallout3Xbox360Sha256 = "716baefbc152fb48be20641d432ebec20fb3e43d3dde922a5f959015adf74b4c";
    private const string NewVegasXbox360Sha256 = "291213dc39dcb73710e5d04bbc31b606988a9e9b707e3fb6aefc76fc3c12a97d";
    private const string NewVegasPs3Sha256 = "9c6cc4686c2e3afb3e75152d3d385a9529487f0c1ace25fda16c9a66a09043be";
    private const string Fallout3SteamSha256 = "d9fb0a33af495ddb43992b96ea74f2741b123fefdb1fcdcea28096f7649b0d06";
    private const string NewVegasSteamSha256 = "50991d36804b7d1e70df1afd7471b72f0e29d1b456ee2516a9717c002564e7c1";

    private const uint Greeting = 0x000000C8;

    // INFO 0x00046BAA (MQ03, Harkness): its response half's two NAM1 (measure/fo3-x360.txt).
    private static readonly string[] HarknessLines = ["Hold it right there.", "State your business in Rivet City."];

    // INFO 0x0015A207 (VES34Vault, Morgan Blake): its response half's NAM1 (measure/nv-x360.txt, measure/nv-ps3.txt).
    private static readonly string[] MorganBlakeLines =
        ["Oh, you here to work? I think I have an extra shovel around here somewhere."];

    /// <summary>
    ///     Fallout 3 Xbox 360 (2008-8-22): 44,654 stored INFO over 22,327 FormIDs, every one two records (the base half
    ///     in its topic's group, the response half at the top level on 9,984 and in TOFT data on 12,343). Harkness's
    ///     greeting 0x00046BAA (quest MQ03 0x00014E89, topic GREETING; base half at 0xB06E1D, response half at
    ///     0x1412A98, top level, the version the view keeps) is found by "State your business in Rivet City". Near
    ///     misses: build 69's view, no INFO; the lowest header kept, which fails on every INFO with a line.
    /// </summary>
    [Fact]
    public Task Fallout3_xbox360_dialogue_view_keeps_every_info_with_its_lines() =>
        AssertDialogueViewAsync(new ConsoleMaster(RealAssetPaths.Consoles.Fallout3X360Master(),
            Fallout3Xbox360Sha256, "The Fallout 3 Xbox 360 master", BethesdaGame.Fallout3, 44654, 22327,
            new PinnedLine(0x00014E89, 0x00046BAA, 0xB06E1D, 0x1412A98, 0x000156AA, HarknessLines,
                "State your business in Rivet City")));

    /// <summary>
    ///     New Vegas Xbox 360 (2010-8-22; the August prototype's master is the same file): 46,494 stored INFO over
    ///     23,247 FormIDs, every one two records (14,278 response halves at the top level, 8,969 in TOFT data). Morgan
    ///     Blake's greeting 0x0015A207 (quest VES34Vault 0x00159FA0, topic GREETING; base half at 0x102C194, response
    ///     half at 0x1C1EA55) is found by "I think I have an extra shovel". Near miss: build 69's view, no INFO.
    /// </summary>
    [Fact]
    public Task NewVegas_xbox360_dialogue_view_keeps_every_info_with_its_lines() =>
        AssertDialogueViewAsync(new ConsoleMaster(RealAssetPaths.NewVegasBuilds.X360Final2010(),
            NewVegasXbox360Sha256, "The New Vegas Xbox 360 master", BethesdaGame.FalloutNewVegas, 46494, 23247,
            new PinnedLine(0x00159FA0, 0x0015A207, 0x102C194, 0x1C1EA55, 0x0015A245, MorganBlakeLines,
                "I think I have an extra shovel")));

    /// <summary>
    ///     New Vegas PS3 (2010-9-5), the Xbox 360 layout: the same 46,494 / 23,247, the same pairs, 0x0015A207's halves
    ///     at 0x102DC32 and 0x1C21A4A. Near miss: build 69's view, no INFO.
    /// </summary>
    [Fact]
    public Task NewVegas_ps3_dialogue_view_keeps_every_info_with_its_lines() =>
        AssertDialogueViewAsync(new ConsoleMaster(RealAssetPaths.NewVegasBuilds.Ps3Final2010(),
            NewVegasPs3Sha256, "The New Vegas PS3 master", BethesdaGame.FalloutNewVegas, 46494, 23247,
            new PinnedLine(0x00159FA0, 0x0015A207, 0x102DC32, 0x1C21A4A, 0x0015A245, MorganBlakeLines,
                "I think I have an extra shovel")));

    /// <summary>
    ///     The PC control: the Steam masters store each INFO once (22,327 and 23,247 stored records, one a FormID), so
    ///     the parse names no merged record and the view leaves no header out. Near miss: a rule that left out a header
    ///     by anything but the parse's report.
    /// </summary>
    [Theory]
    [InlineData("Fallout3")]
    [InlineData("FalloutNV")]
    public async Task Pc_masters_report_no_merged_info(string master)
    {
        var (path, sha256, infos) = master == "Fallout3"
            ? (RealAssetPaths.Masters.Fallout3(), Fallout3SteamSha256, 22327)
            : (RealAssetPaths.Masters.FalloutNv(), NewVegasSteamSha256, 23247);
        var loaded = await LoadAsync(path, sha256, $"{master}.esm", alone: false);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);

        Assert.Equal(infos, scan.MainRecords.Count(record => record.RecordType == "INFO"));
        Assert.Equal(infos, loaded.Records.Dialogues.Count);
        Assert.All(loaded.Records.Dialogues, info => Assert.Empty(info.MergedRecordOffsets));
        Assert.Empty(ConsoleSplitInfo.MergedRecordOffsets(loaded.Records));
    }

    private static async Task AssertDialogueViewAsync(ConsoleMaster master)
    {
        // Loaded alone: the view clones every record of the master, as the window does.
        var loaded = await LoadAsync(master.Path, master.Sha256, master.What, alone: true);
        var records = loaded.Records;
        Assert.Equal(master.Game, records.Game);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var pin = master.Pin;

        // The parse: every INFO two stored records, merged into one that names the other. The pinned INFO keeps its
        // response half's Offset (the record with the lines), its base half's as RawRecordOffset, and names the base.
        Assert.Equal(master.StoredInfo, scan.MainRecords.Count(record => record.RecordType == "INFO"));
        Assert.Equal(master.Infos, records.Dialogues.Count);
        Assert.Equal(master.Infos, records.Dialogues.Count(info => info.MergedRecordOffsets.Length == 1));
        var parsed = Assert.Single(records.Dialogues, info => info.FormId == pin.Info);
        Assert.Equal(pin.ResponseOffset, parsed.Offset);
        Assert.Equal(pin.BaseOffset, parsed.RawRecordOffset);
        Assert.Equal(pin.BaseOffset, Assert.Single(parsed.MergedRecordOffsets));

        var order = PrimaryPluginOrder.Create(master.Path!, [], PluginLoadOrder.ReadMasters);
        var view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, scan)]);

        // Every INFO one version and in the view (build 69: none), the version being the header at the INFO's Offset
        // (FalloutDialogueSpeakers compares the two; the lowest header would fail it on every INFO with a line).
        var infoIdentities = view.Index.Records.Values.Where(identity => identity.Winner.Signature == "INFO").ToList();
        Assert.Equal(master.Infos, infoIdentities.Count);
        Assert.All(infoIdentities, identity => Assert.Single(identity.Versions));
        Assert.Equal(master.Infos, view.Records.Dialogues.Count);
        Assert.All(view.Records.Dialogues,
            info => Assert.Equal(info.Offset, view.Index.Records[info.FormId].Winner.Offset));

        // The coverage line of look 110: topics holding an INFO, now above zero; and no line outside the picker, the
        // prediction QuestPickerCoverageRetailTests makes for the PC masters (every console INFO keeps its QSTI, in
        // its base half: measure/).
        var tree = Assert.IsType<DialogueTreeResult>(view.Records.DialogueTree);
        var topicsWithInfo = tree.QuestTrees.Values.SelectMany(quest => quest.Topics).Concat(tree.OrphanTopics)
            .Count(topic => topic.InfoChain.Count > 0);
        Assert.True(topicsWithInfo > 0, "No topic of the selection view's tree holds an INFO.");
        var index = DialogueQuestTopicIndex.Build(tree, master.Game);
        var coverage = index.MeasureCoverage(tree);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{master.What}: {topicsWithInfo:N0} topics with an INFO; {coverage.Lines:N0} lines, "
            + $"{coverage.LinesUnderQuests:N0} under a quest node, {coverage.LinesInNoNode:N0} in no node.");
        Assert.True(coverage.Lines > 0);
        Assert.Equal(0, coverage.LinesInNoNode);

        // Look 110's search: the pinned line under its quest, in the GREETING topic, with its speaker and lines.
        var group = index.Find(pin.Quest);
        Assert.NotNull(group);
        var lines = DialogueQuestTopicIndex.FilterTopics(group.Topics, pin.Query)
            .Where(topic => topic.Topic.TopicFormId == Greeting)
            .SelectMany(topic => topic.Lines)
            .ToList();
        var line = Assert.Single(lines, node => node.Info.FormId == pin.Info);
        Assert.Equal(pin.ResponseOffset, line.Info.Offset);
        Assert.Equal(pin.ResponseOffset, view.Index.Records[pin.Info].Winner.Offset);
        Assert.Equal(pin.Speaker, line.Info.SpeakerFormId);
        Assert.Equal(pin.Lines, line.Info.Responses.Select(response => response.Text));
    }

    /// <summary>
    ///     The master's parse after its SHA-256 matched the measured file. Never disposed: RealAssetEsmCache owns it,
    ///     and its records re-read their stored bytes through its open file.
    /// </summary>
    private static async Task<UnifiedAnalysisResult> LoadAsync(string? path, string sha256, string what, bool alone)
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
    ///     A console master: its path, SHA-256 and name, its game, its stored INFO headers, its INFO FormIDs, and the
    ///     pinned line.
    /// </summary>
    private sealed record ConsoleMaster(string? Path, string Sha256, string What, BethesdaGame Game, int StoredInfo,
        int Infos, PinnedLine Pin);

    /// <summary>
    ///     The pinned INFO: its quest, its FormID, its two records' offsets, its GetIsID speaker, its lines and the
    ///     search look 110 typed.
    /// </summary>
    private sealed record PinnedLine(uint Quest, uint Info, long BaseOffset, long ResponseOffset, uint Speaker,
        string[] Lines, string Query);
}
