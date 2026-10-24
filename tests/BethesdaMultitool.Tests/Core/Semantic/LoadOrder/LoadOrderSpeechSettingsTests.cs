using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Core.Actors.Dialogue;
using BethesdaMultitool.Tests.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic.LoadOrder;

public sealed class LoadOrderSpeechSettingsTests
{
    [Fact]
    public void PreparationUsesOriginalOrderedInventoriesRatherThanWinnerFilteredRecords()
    {
        var order = Order();
        var master = Records(0f);
        var plugin = Records(0.5f);
        var view = LoadOrderSelectionView.FromParsedSources(order,
            [(order.Entries[0], master, Scan()), (order.Entries[1], plugin, Scan())]);
        Assert.True(view.HasCompleteGameSettingSources);
        Assert.Single(view.Records.GameSettings);
        master.GameSettings.Clear();
        plugin.GameSettings.Clear();
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head()], FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
            TestContext.Current.CancellationToken);
        var playback = ActorSpeechPlayback.Prepare(23, view, LipSpeechFixture.FirstChannel(0, 1f, 1f), rig, 30,
            TestContext.Current.CancellationToken);
        Assert.Equal(order.Entries[1].Path, playback.SpeechDelay.Winner!.SourceName);
        var overridden = Assert.Single(playback.SpeechDelay.Overridden);
        Assert.Equal(order.Entries[0].Path, overridden.SourceName);
        Assert.Equal(0f, overridden.Record.FloatValue);
        Assert.Equal(0.5f, playback.SpeechDelay.Value);
        // Audio+effective delay=0.55s has completed the two-row queue and its neutral tail.
        // Hardcoding zero would instead leave the head vertex at z=-0.5, as the playback test proves.
        Assert.Equal(0f, playback.Sample(23, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken)
            .GetPose(ActorSpeechPartKind.Head).Span[0].Z);
    }

    [Theory]
    [InlineData("omitted-source")]
    [InlineData("reversed-order")]
    [InlineData("unparsed-header")]
    [InlineData("unframed-record")]
    [InlineData("unidentified-record")]
    [InlineData("deleted-record")]
    [InlineData("duplicate-physical-record")]
    [InlineData("missing-master")]
    [InlineData("no-physical-evidence")]
    public void IncompleteOriginalInventoryCannotBecomeAPlaybackDefault(string scenario)
    {
        var order = scenario == "missing-master"
            ? PluginLoadOrder.Create(["Plugin.esp"], true, _ => ["Absent.esm"]) : Order();
        var first = Records(0.5f);
        var second = Records(0f);
        var scan = Scan();
        if (scenario == "unparsed-header")
        {
            second.GameSettings.Clear();
        }
        if (scenario == "unframed-record")
        {
            scan.MainRecords.Clear();
        }
        if (scenario == "unidentified-record")
        {
            second.GameSettings[0] = second.GameSettings[0] with { EditorId = null };
        }
        if (scenario == "deleted-record")
        {
            scan.MainRecords[0] = scan.MainRecords[0] with { Flags = 0x20u };
        }
        if (scenario == "duplicate-physical-record")
        {
            scan.MainRecords.Add(scan.MainRecords[0]);
            second.GameSettings.Add(second.GameSettings[0]);
        }
        LoadOrderSelectionView view;
        if (scenario == "no-physical-evidence")
        {
            view = LoadOrderSelectionView.FromSources(order, LoadOrderRecordIndex.Create(order, []),
                [(order.Entries[0], first), (order.Entries[1], second)]);
        }
        else if (scenario is "omitted-source" or "missing-master")
        {
            view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], first, Scan())]);
        }
        else if (scenario == "reversed-order")
        {
            view = LoadOrderSelectionView.FromParsedSources(order,
                [(order.Entries[1], second, scan), (order.Entries[0], first, Scan())]);
        }
        else
        {
            view = LoadOrderSelectionView.FromParsedSources(order,
                [(order.Entries[0], first, Scan()), (order.Entries[1], second, scan)]);
        }
        Assert.False(view.HasCompleteGameSettingSources);
        Assert.Throws<InvalidOperationException>(() => view.ResolveSpeechDelay());
    }

    [Fact]
    public void PhysicallyCompleteMalformedWinnerNeverFallsBackToTheMaster()
    {
        var order = Order();
        var malformed = Records(0f);
        malformed.GameSettings[0] = malformed.GameSettings[0] with { FloatValue = null };
        var view = LoadOrderSelectionView.FromParsedSources(order,
            [(order.Entries[0], Records(0.5f), Scan()), (order.Entries[1], malformed, Scan())]);
        Assert.True(view.HasCompleteGameSettingSources);
        var result = view.ResolveSpeechDelay(TestContext.Current.CancellationToken);
        Assert.Equal(SpeechDelayResolutionStatus.Malformed, result.Status);
        Assert.Null(result.Value);
        Assert.Null(result.Winner);
        Assert.Equal(order.Entries[1].Path, result.Candidates[^1].SourceName);
    }

    /// <summary>The actual selected-source preparation chooses TESV arithmetic and the winning original GMST.</summary>
    [Fact]
    public void OriginalSkyrimPreparationSelectsTheProvenClockRatherThanTheLegacyPolicy()
    {
        var token = TestContext.Current.CancellationToken;
        var order = Order();
        var delay = BitConverter.Int32BitsToSingle(0x3BB9AF6C);
        var master = Records(0f) with { Game = BethesdaGame.Skyrim };
        var plugin = Records(delay) with { Game = BethesdaGame.Skyrim };
        var view = LoadOrderSelectionView.FromParsedSources(order,
            [(order.Entries[0], master, Scan()), (order.Entries[1], plugin, Scan())]);
        Assert.Equal(BethesdaGame.Skyrim, view.Records.Game);
        Assert.True(view.HasCompleteGameSettingSources);
        var values = new float[33];
        values[0] = 1f;
        var timeline = new LipTimeline(160, 28, 1, -1, values, 0x0D);
        // This existing diagnostic rig isolates timing; it is not an original-Skyrim actor admission witness.
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head()], FaceGenMorphNamePolicy.ExactSource, token);
        var playback = ActorSpeechPlayback.Prepare(31, view, timeline, rig, 30, token);
        var legacy = new ActorSpeechPlayback(31, timeline, playback.SpeechDelay, rig, 30, token);
        var frame = playback.Sample(31, TimeSpan.Zero, token);
        var oldFrame = legacy.Sample(31, TimeSpan.Zero, token);

        Assert.Equal(order.Entries[1].Path, playback.SpeechDelay.Winner!.SourceName);
        Assert.Equal(delay, playback.SpeechDelay.Value);
        Assert.Single(playback.SpeechDelay.Overridden);
        // TESV 39ms minus its 1/30 neutral lead gives a 0.17 first-row fraction; legacy 38ms gives 0.14.
        Assert.InRange(frame.Weights.Span[0], 0.169999f, 0.170001f);
        Assert.InRange(oldFrame.Weights.Span[0], 0.139999f, 0.140001f);
        Assert.Equal(31L, frame.SourceGeneration);
        Assert.Equal(frame.Weights.ToArray(), playback.Sample(31, TimeSpan.Zero, token).Weights.ToArray());
        Assert.Throws<InvalidOperationException>(() => playback.Sample(32, TimeSpan.Zero, token));
        Assert.Equal(SpeechRigFixture.HeadRest, playback.Reset(31, token).GetPose(ActorSpeechPartKind.Head).ToArray());
    }

    private static PluginLoadOrder Order() => PluginLoadOrder.Create(["Master.esm", "Plugin.esp"], false,
        path => path.EndsWith("Plugin.esp", StringComparison.OrdinalIgnoreCase) ? ["Master.esm"] : []);

    private static RecordCollection Records(float delay) => new()
    {
        GameSettings = [new GameSettingRecord
        {
            FormId = 0x800, Offset = 24, EditorId = SpeechDelayResolver.EditorId,
            ValueType = GameSettingType.Float, FloatValue = delay
        }]
    };

    private static EsmRecordScanResult Scan() => new() { MainRecords = [new("GMST", 20, 0, 0x800, 24, false)] };
}
