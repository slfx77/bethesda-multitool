// SPDX-License-Identifier: 0BSD

using System.Buffers.Binary;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using SessionLoadOrder = BethesdaMultitool.LoadOrder;

namespace BethesdaMultitool.Tests.App;

/// <summary>Exercises the actual GUI session's selected-source factory without a window or graphics device.</summary>
public sealed class LoadOrderSelectionTests
{
    /// <summary>A single Skyrim master supplies real physical owners and the original speech GMST inventory.</summary>
    [Fact]
    public async Task SingleSkyrimPrimaryPublishesExactActorAndSpeechSources()
    {
        using var fixture = new Sources();
        var source = fixture.Create("Skyrim.esm", BethesdaGame.Skyrim, 0x900, "Actor", 0.125f);
        using var order = new SessionLoadOrder();

        var view = await order.GetSelectedViewAsync(source.Path, AnalysisFileType.EsmFile, source.Records, source.Scan);

        Assert.NotNull(view);
        Assert.Same(view, order.SelectedView);
        Assert.Equal(source.Path, Assert.Single(view.Order.Entries).Path);
        Assert.Empty(view.Order.MissingMasters);
        Assert.Equal(BethesdaGame.Skyrim, view.Records.Game);
        var actor = Assert.Single(view.Records.GenericRecords);
        Assert.Equal(0x900u, actor.FormId);
        Assert.Equal("Actor", actor.EditorId);
        var identity = ActorSourceIdentity.FromSelectedView(view);
        var winner = identity.ResolveWinningRecord!(0x900);
        Assert.NotNull(winner);
        Assert.Equal(source.Path, winner.FilePath);
        Assert.Equal(source.Scan.MainRecords[1].Offset, winner.Offset);
        Assert.Equal(0x900u, identity.MapSchemaReference!(0x900, 0x900));
        Assert.True(view.HasCompleteGameSettingSources);
        var delay = view.ResolveSpeechDelay(TestContext.Current.CancellationToken);
        Assert.Equal(0.125f, delay.Value);
        Assert.Equal(source.Path, delay.Winner!.SourceName);
        Assert.Equal(source.Records.GameSettings[0], Assert.Single(view.GameSettingSources).Settings[0]);
    }

    /// <summary>A later source's master namespace, rather than its numeric file-local ID, determines the actor winner.</summary>
    [Fact]
    public async Task SkyrimOverrideRetainsItsOwnDeclaringNamespace()
    {
        using var fixture = new Sources();
        var master = fixture.Create("Base.esm", BethesdaGame.Skyrim, 0x900, "Base", 0f);
        var primary = fixture.Create("Actors.esp", BethesdaGame.Skyrim, 0x01000900, "Primary", 0.125f, "Base.esm");
        var patch = fixture.Create("Patch.esp", BethesdaGame.Skyrim, 0x900, "Winner", 0.25f, "Actors.esp", "Base.esm");
        using var order = new SessionLoadOrder();
        order.Entries.Add(master.Entry());
        order.Entries.Add(patch.Entry());

        var view = await order.GetSelectedViewAsync(primary.Path, AnalysisFileType.EsmFile, primary.Records, primary.Scan);

        Assert.NotNull(view);
        Assert.Equal(new[] { "Base.esm", "Actors.esp", "Patch.esp" }, view.Order.Entries.Select(entry => entry.Name));
        var actor = Assert.Single(view.Records.GenericRecords, record => record.FormId == 0x01000900);
        Assert.Equal("Winner", actor.EditorId);
        var identity = ActorSourceIdentity.FromSelectedView(view);
        var winner = identity.ResolveWinningRecord!(0x01000900);
        Assert.NotNull(winner);
        Assert.Equal(patch.Path, winner.FilePath);
        Assert.Equal(0x900u, winner.FileLocalFormId);
        Assert.Equal(0x01000900u, identity.MapSchemaReference!(0x01000900, 0x900));
        Assert.Equal(0x900u, identity.MapSchemaReference!(0x01000900, 0x01000900));
        Assert.Equal(0x01000900u, primary.Records.GenericRecords[0].FormId);
        Assert.Equal("Primary", primary.Records.GenericRecords[0].EditorId);
    }

    [Fact]
    public async Task OblivionInventoryAndRecordsUseTheSameSelectedPlugin()
    {
        using var fixture = new Sources();
        var master = fixture.Create("Oblivion.esm", BethesdaGame.Oblivion, 0x900, "Base", 0f);
        var patch = fixture.Create("Dlc.esp", BethesdaGame.Oblivion, 0x900, "Winner", 0f, "Oblivion.esm");
        using var order = new SessionLoadOrder();

        Assert.Null(await order.GetSelectedViewAsync(master.Path, AnalysisFileType.EsmFile,
            master.Records, master.Scan, forDialogue: true));
        order.Entries.Add(patch.Entry());

        var view = await order.GetSelectedViewAsync(master.Path, AnalysisFileType.EsmFile, master.Records, master.Scan);

        Assert.NotNull(view);
        Assert.Equal("Winner", Assert.Single(view.Records.GenericRecords).EditorId);
        var identity = ActorSourceIdentity.FromSelectedView(view);
        Assert.Equal("Dlc.esp", identity.ResolveWinningPlugin!(0x900));
        Assert.Same(view, await order.GetSelectedViewAsync(master.Path, AnalysisFileType.EsmFile,
            master.Records, master.Scan));
    }

    /// <summary>Incomplete or unrelated source snapshots cannot be published as a selected dialogue source.</summary>
    [Theory]
    [InlineData("primary-scan")]
    [InlineData("entry-scan")]
    [InlineData("mixed-game")]
    [InlineData("capture")]
    public async Task InvalidSourceEvidenceDoesNotPublishSelection(string scenario)
    {
        using var fixture = new Sources();
        var primary = fixture.Create("Skyrim.esm", BethesdaGame.Skyrim, 0x900, "Primary", 0f);
        var patch = fixture.Create("Patch.esp", BethesdaGame.Skyrim, 0x01000901, "Patch", 0f, "Skyrim.esm");
        var entry = patch.Entry();
        if (scenario == "entry-scan") entry.SelectionEvidence = null;
        if (scenario == "mixed-game") entry.Records = patch.Records with { Game = BethesdaGame.FalloutNewVegas };
        if (scenario == "capture") entry = new LoadOrderEntry
        {
            FilePath = patch.Path, FileType = AnalysisFileType.Minidump,
            Records = patch.Records, SelectionEvidence = patch.Scan
        };
        using var order = new SessionLoadOrder();
        order.Entries.Add(entry);

        await Assert.ThrowsAsync<InvalidOperationException>(() => order.GetSelectedViewAsync(primary.Path,
            AnalysisFileType.EsmFile, primary.Records, scenario == "primary-scan" ? null : primary.Scan));
        Assert.Null(order.SelectedView);
    }

    /// <summary>A primary with an unavailable master remains inspectable but cannot invent a speech timing default.</summary>
    [Fact]
    public async Task MissingMasterRemainsExplicitAndRefusesSpeechTiming()
    {
        using var fixture = new Sources();
        var primary = fixture.Create("Actors.esp", BethesdaGame.Skyrim, 0x01000900, "Actor", 0.125f, "Absent.esm");
        using var order = new SessionLoadOrder();

        var view = await order.GetSelectedViewAsync(primary.Path, AnalysisFileType.EsmFile, primary.Records, primary.Scan);

        Assert.NotNull(view);
        Assert.Equal("Absent.esm", Assert.Single(view.Order.MissingMasters));
        Assert.False(view.HasCompleteGameSettingSources);
        Assert.Throws<InvalidOperationException>(() => view.ResolveSpeechDelay(TestContext.Current.CancellationToken));
    }

    /// <summary>Same-source consumers share one task; disposal retires that selection before a later source is accepted.</summary>
    [Fact]
    public async Task SameSnapshotSharesSelectionAndDisposeRetiresIt()
    {
        using var fixture = new Sources();
        var first = fixture.Create("First.esm", BethesdaGame.Skyrim, 0x900, "First", 0f);
        var second = fixture.Create("Second.esm", BethesdaGame.Skyrim, 0x901, "Second", 0f);
        using var order = new SessionLoadOrder();
        var pending = order.GetSelectedViewAsync(first.Path, AnalysisFileType.EsmFile, first.Records, first.Scan);
        Assert.Same(pending, order.GetSelectedViewAsync(first.Path, AnalysisFileType.EsmFile, first.Records, first.Scan));
        var original = await pending;
        Assert.NotNull(original);
        order.Dispose();
        Assert.Null(order.SelectedView);

        var replacement = await order.GetSelectedViewAsync(second.Path, AnalysisFileType.EsmFile, second.Records, second.Scan);

        Assert.NotNull(replacement);
        Assert.NotSame(original, replacement);
        Assert.Equal(second.Path, Assert.Single(replacement.Order.Entries).Path);
        Assert.Equal(first.Path, Assert.Single(original.Order.Entries).Path);
    }

    /// <summary>Dialogue explicitly requests standalone Fallout ownership; other consumers reuse it only afterward.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public async Task FalloutPrimaryPublishesExactActorAndSpeechSources(BethesdaGame game)
    {
        using var fixture = new Sources();
        var source = fixture.Create("Master.esm", game, 0x900, "Actor", 0.125f);
        using var order = new SessionLoadOrder();

        Assert.Null(await order.GetSelectedViewAsync(source.Path, AnalysisFileType.EsmFile, source.Records, source.Scan));
        Assert.Null(order.SelectedView);
        var view = await order.GetSelectedViewAsync(source.Path, AnalysisFileType.EsmFile,
            source.Records, source.Scan, forDialogue: true);

        Assert.NotNull(view);
        Assert.Same(view, order.SelectedView);
        Assert.Same(view, await order.GetSelectedViewAsync(source.Path, AnalysisFileType.EsmFile, source.Records, source.Scan));
        Assert.Equal(source.Path, Assert.Single(view.Order.Entries).Path);
        Assert.Empty(view.Order.MissingMasters);
        Assert.Equal(game, view.Records.Game);
        var identity = ActorSourceIdentity.FromSelectedView(view);
        var winner = identity.ResolveWinningRecord!(0x900);
        Assert.NotNull(winner);
        Assert.Equal(source.Path, winner.FilePath);
        Assert.Equal(source.Scan.MainRecords[1].Offset, winner.Offset);
        Assert.Equal(0x900u, identity.MapSchemaReference!(0x900, 0x900));
        Assert.True(view.HasCompleteGameSettingSources);
        var delay = view.ResolveSpeechDelay(TestContext.Current.CancellationToken);
        Assert.Equal(0.125f, delay.Value);
        Assert.Equal(source.Path, delay.Winner!.SourceName);
    }

    /// <summary>Explicit Fallout sources keep the existing winner and original GMST inventory behavior.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public async Task FalloutSupplementarySourcesStillSelectTheirOriginalWinner(BethesdaGame game)
    {
        using var fixture = new Sources();
        var primary = fixture.Create("Master.esm", game, 0x900, "Primary", 0f);
        var patch = fixture.Create("Patch.esp", game, 0x900, "Winner", 0.25f, "Master.esm");
        using var order = new SessionLoadOrder();
        order.Entries.Add(patch.Entry());

        var view = await order.GetSelectedViewAsync(primary.Path, AnalysisFileType.EsmFile, primary.Records, primary.Scan);

        Assert.NotNull(view);
        Assert.Equal(game, view.Records.Game);
        Assert.Equal("Winner", Assert.Single(view.Records.GenericRecords).EditorId);
        var delay = view.ResolveSpeechDelay(TestContext.Current.CancellationToken);
        Assert.Equal(0.25f, delay.Value);
        Assert.Equal(patch.Path, delay.Winner!.SourceName);
        Assert.Equal(primary.Path, Assert.Single(delay.Overridden).SourceName);
    }

    /// <summary>Only supported families retain the small physical scan needed to resolve overlapping inventory.</summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion, true)]
    [InlineData(BethesdaGame.Skyrim, true)]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.Morrowind, false)]
    [InlineData(BethesdaGame.Fallout4, false)]
    public void CapturesThePhysicalEvidenceForSupportedPlugins(BethesdaGame game, bool supported)
    {
        // An empty list is a shared instance: one group makes Assert.Same see a missing copy.
        var original = new EsmRecordScanResult
        {
            Game = game,
            PlacementGroups = [new BethesdaMultitool.Core.Formats.Esm.Parsing.GrupHeaderInfo { Offset = 24, GroupType = 1 }]
        };
        var evidence = SessionLoadOrder.CaptureSelectionEvidence(game, original);
        if (supported)
        {
            Assert.NotNull(evidence);
            Assert.NotSame(original, evidence);
            Assert.Equal(game, evidence.Game);
            Assert.Same(original.MainRecords, evidence.MainRecords);
            Assert.Same(original.EditorIds, evidence.EditorIds);
            Assert.Same(original.PlacementGroups, evidence.PlacementGroups);
            Assert.Same(original.LandRecords, evidence.LandRecords);
        }
        else
        {
            Assert.Null(evidence);
        }
        Assert.Null(SessionLoadOrder.CaptureSelectionEvidence(game, null));
    }

    /// <summary>Other standalone plugin families and captured sources remain outside this selected-source route.</summary>
    [Theory]
    [InlineData(AnalysisFileType.Minidump, BethesdaGame.Skyrim)]
    [InlineData(AnalysisFileType.EsmFile, BethesdaGame.Fallout4)]
    public async Task UnsupportedPrimarySourcesRemainUnselected(AnalysisFileType type, BethesdaGame game)
    {
        using var order = new SessionLoadOrder();
        Assert.Null(await order.GetSelectedViewAsync("not-read.esm", type,
            new RecordCollection { Game = game }, new EsmRecordScanResult()));
        Assert.Null(order.SelectedView);
    }

    /// <summary>Owns only tiny header/record fixtures; disposal occurs after every selected-source task has completed.</summary>
    private sealed class Sources : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory("bmt-session-selection-").FullName;

        /// <summary>Writes an actual TES4 header, one GMST and one NPC header in the supplied local namespace.</summary>
        internal Source Create(string name, BethesdaGame game, uint actorId, string editorId, float delay,
            params string[] masters)
        {
            var headerSize = game == BethesdaGame.Oblivion ? 20 : 24;
            byte[] BuildRecord(string signature, uint formId, params (string, byte[])[] fields)
            {
                var record = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE(signature, formId, fields);
                return headerSize == 20 ? [.. record.AsSpan(0, 20), .. record.AsSpan(24)] : record;
            }

            var headerFields = new List<(string, byte[])> { ("HEDR", new byte[12]) };
            BinaryPrimitives.WriteSingleLittleEndian(headerFields[0].Item2, game == BethesdaGame.Oblivion ? 1f : 1.7f);
            foreach (var master in masters)
            {
                headerFields.Add(("MAST", EsmTestRecordBuilder.NullTermString(master)));
                headerFields.Add(("DATA", new byte[8]));
            }
            var header = BuildRecord("TES4", 0, headerFields.ToArray());
            var value = new byte[4];
            BinaryPrimitives.WriteSingleLittleEndian(value, delay);
            var setting = BuildRecord("GMST", 0x800,
                ("EDID", EsmTestRecordBuilder.NullTermString(SpeechDelayResolver.EditorId)), ("DATA", value));
            var actor = BuildRecord("NPC_", actorId,
                ("EDID", EsmTestRecordBuilder.NullTermString(editorId)));
            var path = Path.Combine(_directory, name);
            File.WriteAllBytes(path, [.. header, .. setting, .. actor]);
            var records = new RecordCollection
            {
                Game = game,
                GameSettings = [new GameSettingRecord
                {
                    FormId = 0x800, Offset = header.Length, EditorId = SpeechDelayResolver.EditorId,
                    ValueType = GameSettingType.Float, FloatValue = delay
                }],
                GenericRecords = [new GenericEsmRecord
                {
                    FormId = actorId, Offset = header.Length + setting.Length, RecordType = "NPC_", EditorId = editorId
                }]
            };
            var scan = new EsmRecordScanResult
            {
                Game = game, MainRecords =
                [new("GMST", (uint)(setting.Length - headerSize), 0, 0x800, header.Length, false) { HeaderSize = headerSize },
                    new("NPC_", (uint)(actor.Length - headerSize), 0, actorId, header.Length + setting.Length, false)
                        { HeaderSize = headerSize }]
            };
            return new Source(path, records, scan);
        }

        /// <summary>Removes only this test's completed source fixtures.</summary>
        public void Dispose() => Directory.Delete(_directory, true);
    }

    /// <summary>One caller-retained parsed snapshot and its exact on-disk header evidence.</summary>
    private sealed record Source(string Path, RecordCollection Records, EsmRecordScanResult Scan)
    {
        /// <summary>Supplies the existing session entry contract without decoding or replacing a source.</summary>
        internal LoadOrderEntry Entry() => new()
        {
            FilePath = Path,
            FileType = AnalysisFileType.EsmFile,
            Records = Records,
            SelectionEvidence = SessionLoadOrder.CaptureSelectionEvidence(Records.Game, Scan)
        };
    }
}
