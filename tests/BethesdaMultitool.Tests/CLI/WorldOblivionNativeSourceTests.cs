// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Standalone Oblivion admission keeps native terrain and physical actor provenance together.</summary>
public sealed class WorldOblivionNativeSourceTests
{
    /// <summary>Only physical winners become actors, while the source terrain and mapping remain live.</summary>
    [Fact]
    public void ActorSourcesPreserveOffsetsAndDoNotRecomposeTerrain()
    {
        using var fixture = new SourceFixture();
        var source = fixture.Source;
        var heights = new LandHeightmap { HeightDeltas = new sbyte[1089], HeightOffset = 73 };
        var cell = new CellRecord { FormId = 0x900, GridX = 0, GridY = 0,
            Heightmap = heights, OwnLandHeightmap = heights, HiddenLandQuadrants = 15 };
        source.Records.Cells.Add(cell);
        var world = new WorldspaceRecord { FormId = 0x3C, Cells = [cell] };
        source.Records.Worldspaces.Add(world);
        var actors = WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(source, TestContext.Current.CancellationToken);
        Assert.Equal(2, actors.Actors.Count);
        var npc = Assert.Single(actors.Actors, actor => actor.BaseFormId == 0x800);
        var creature = Assert.Single(actors.Actors, actor => actor.BaseFormId == 0x801);
        Assert.Equal("NPC_", npc.Source.Signature);
        Assert.Equal("CREA", creature.Source.Signature);
        Assert.Equal(38L, npc.Source.Offset);
        Assert.Equal(72L, creature.Source.Offset);
        Assert.Equal(fixture.Path, npc.Source.FilePath);
        Assert.Equal(0x800u, npc.Source.FileLocalFormId);
        Assert.Equal(0x800u, npc.Source.LoadOrderFormId);
        Assert.Same(cell, Assert.Single(source.Records.Cells));
        Assert.Same(cell, Assert.Single(world.Cells));
        Assert.Same(heights, cell.Heightmap);
        Assert.Same(heights, cell.OwnLandHeightmap);
        Assert.Equal(15, cell.HiddenLandQuadrants);
        Assert.Equal((byte)'T', source.Accessor!.ReadByte(0));
        Assert.Equal(fixture.Bytes, File.ReadAllBytes(fixture.Path));
    }

    /// <summary>An unrelated original-source slot outlier does not disqualify physical actor records.</summary>
    [Fact]
    public void UnrelatedSourceSlotOutlierPreservesPhysicalActors()
    {
        using var fixture = new SourceFixture(additionalRecord: ("REFR", 0x01000900));
        var actors = WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(
            fixture.Source, TestContext.Current.CancellationToken);
        Assert.Equal(2, actors.Actors.Count);
        Assert.All(actors.Actors, actor =>
        {
            Assert.False(actor.Source.WasClamped);
            Assert.Equal(actor.Source.FileLocalFormId, actor.Source.LoadOrderFormId);
            Assert.Equal(fixture.Path, actor.Source.FilePath);
        });
        Assert.Equal(38L, Assert.Single(actors.Actors, actor => actor.BaseFormId == 0x800).Source.Offset);
        Assert.Equal(72L, Assert.Single(actors.Actors, actor => actor.BaseFormId == 0x801).Source.Offset);
        Assert.Equal((byte)'T', fixture.Source.Accessor!.ReadByte(0));
    }

    /// <summary>Both ordinary type conflicts and clamped aliases retain ambiguity instead of fabricating an actor.</summary>
    [Theory]
    [InlineData(0x00000800u)]
    [InlineData(0x01000800u)]
    public void UnrelatedRecordAliasExcludesAmbiguousActor(uint formId)
    {
        using var fixture = new SourceFixture(additionalRecord: ("REFR", formId));
        var actors = WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(
            fixture.Source, TestContext.Current.CancellationToken);
        var creature = Assert.Single(actors.Actors);
        Assert.Equal(0x801u, creature.BaseFormId);
        Assert.Equal("CREA", creature.Source.Signature);
        Assert.False(creature.Source.WasClamped);
    }

    /// <summary>An unavailable actor or equipment source slot remains a refusal, including non-actor appearance dependencies.</summary>
    [Theory]
    [InlineData("NPC_")]
    [InlineData("WEAP")]
    public void AppearanceSourceSlotOutlierIsRejected(string signature)
    {
        using var fixture = new SourceFixture(additionalRecord: (signature, 0x01000900));
        Assert.Throws<InvalidDataException>(() => WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>An unread master count is not equivalent to an authored zero.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public void MissingOrNonzeroMasterMetadataIsUnsupported(int? count)
    {
        using var fixture = new SourceFixture();
        fixture.Source.RawResult.EsmRecords!.PluginMasterCount = count;
        Assert.Throws<NotSupportedException>(() => WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>The complete header overrides a misleading zero-MAST scan and must be a PC full master.</summary>
    [Theory]
    [InlineData("master")]
    [InlineData("not-master")]
    [InlineData("modern")]
    public void UnqualifiedHeaderIsUnsupported(string fault)
    {
        using var fixture = new SourceFixture(fault);
        Assert.Throws<NotSupportedException>(() => WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>Tolerant parser prefixes cannot admit truncated tails or a claimed payload beyond the mapping.</summary>
    [Theory]
    [InlineData("tail")]
    [InlineData("payload")]
    [InlineData("extent")]
    public void MalformedHeaderIsRejected(string fault)
    {
        using var fixture = new SourceFixture(fault);
        Assert.Throws<InvalidDataException>(() => WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>A foreign or big-endian scan cannot borrow the PC admission from semantic game metadata.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForeignScanIsUnsupported(bool bigEndian)
    {
        using var fixture = new SourceFixture();
        var scan = fixture.Source.RawResult.EsmRecords!;
        if (bigEndian) scan.MainRecords[0] = scan.MainRecords[0] with { IsBigEndian = true };
        else scan.Game = BethesdaGame.FalloutNewVegas;
        Assert.Throws<NotSupportedException>(() => WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>Cancellation wins before accessing a source path or mapping.</summary>
    [Fact]
    public void CancellationDoesNotRequireAnOpenSource()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var source = new UnifiedAnalysisResult();
        Assert.Throws<OperationCanceledException>(() =>
            WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(source, cancelled.Token));
    }

    /// <summary>A tiny real record stream supplies independent offsets and ambiguous/deleted controls.</summary>
    private sealed class SourceFixture : IDisposable
    {
        private readonly string _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bmt-oblivion-world-" + Guid.NewGuid().ToString("N"));
        internal string Path { get; }
        internal byte[] Bytes { get; }
        internal UnifiedAnalysisResult Source { get; }

        internal SourceFixture(string fault = "none", (string Signature, uint FormId)? additionalRecord = null)
        {
            Directory.CreateDirectory(_directory);
            Path = System.IO.Path.Combine(_directory, "Oblivion.esm");
            var hedr = new byte[12];
            BinaryPrimitives.WriteSingleLittleEndian(hedr, 0.8f);
            var header = Record("TES4", 0, "HEDR", hedr, fault == "modern");
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), fault == "not-master" ? 0u : 1u);
            byte[] tail = fault switch
            {
                "master" => [.. "MAST"u8, 10, 0, .. "Other.esm\0"u8],
                "tail" => [(byte)'M'],
                "payload" => [.. "CNAM"u8, 4, 0, (byte)'A'],
                _ => []
            };
            header = [.. header, .. tail];
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(18 + tail.Length));
            if (fault == "extent") BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), 65536);
            var npc = Record("NPC_", 0x800, "EDID", "Actor01\0"u8.ToArray());
            var creature = Record("CREA", 0x801, "EDID", "Creature01\0"u8.ToArray());
            var deleted = Record("NPC_", 0x802, "EDID", "Deleted\0"u8.ToArray());
            BinaryPrimitives.WriteUInt32LittleEndian(deleted.AsSpan(8), 0x20);
            var duplicate = Record("NPC_", 0x803, "EDID", "Duplicate\0"u8.ToArray());
            var additional = additionalRecord is { } added
                ? Record(added.Signature, added.FormId, "EDID", "Additional\0"u8.ToArray()) : [];
            Bytes = [.. header, .. npc, .. creature, .. deleted, .. duplicate, .. duplicate, .. additional];
            File.WriteAllBytes(Path, Bytes);
            var scan = EsmDescriptorScanner.Scan(Bytes).ScanResult;
            scan.Game = BethesdaGame.Oblivion;
            scan.PluginMasterCount = 0; // Independent metadata; the helper must verify the complete header too.
            Source = new UnifiedAnalysisResult
            {
                FileType = AnalysisFileType.EsmFile, FilePath = Path,
                Records = new RecordCollection { Game = BethesdaGame.Oblivion },
                RawResult = new AnalysisResult { FilePath = Path, FileSize = Bytes.Length, EsmRecords = scan }
            };
            var mapping = MemoryMappedFile.CreateFromFile(Path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
            Source.SetDisposables(mapping, mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read));
        }

        private static byte[] Record(string signature, uint id, string field, byte[] payload, bool modern = false)
        {
            var record = EsmTestRecordBuilder.BuildMinimalRecordLE(signature, id, field, payload);
            return modern ? record : [.. record.AsSpan(0, 20), .. record.AsSpan(24)];
        }

        public void Dispose()
        {
            Source.Dispose();
            Directory.Delete(_directory, recursive: true);
        }
    }
}
