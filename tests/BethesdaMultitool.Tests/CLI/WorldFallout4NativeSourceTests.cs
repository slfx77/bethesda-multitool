// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Standalone Fallout 4/76 world admission retains terrain and distinguishes a full master from a dependent plugin.</summary>
public sealed class WorldFallout4NativeSourceTests
{
    /// <summary>Header admission leaves terrain identities, source bytes and caller-owned mapping unchanged.</summary>
    [Fact]
    public void StandaloneMasterPreservesTerrainAndSourceOwnership()
    {
        using var fixture = new SourceFixture();
        var heights = new LandHeightmap { HeightDeltas = new sbyte[1089], HeightOffset = 73 };
        var cell = new CellRecord { FormId = 0x900, GridX = 0, GridY = 0,
            Heightmap = heights, OwnLandHeightmap = heights, HiddenLandQuadrants = 15 };
        var world = new WorldspaceRecord { FormId = 0x3C, Cells = [cell] };
        fixture.Source.Records.Cells.Add(cell);
        fixture.Source.Records.Worldspaces.Add(world);
        WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout4Source(fixture.Source, TestContext.Current.CancellationToken);
        Assert.Same(cell, Assert.Single(fixture.Source.Records.Cells));
        Assert.Same(cell, Assert.Single(world.Cells));
        Assert.Same(heights, cell.Heightmap);
        Assert.Same(heights, cell.OwnLandHeightmap);
        Assert.Equal(15, cell.HiddenLandQuadrants);
        Assert.Equal((byte)'T', fixture.Source.Accessor!.ReadByte(0));
        Assert.Equal(fixture.Bytes, File.ReadAllBytes(fixture.Path));
    }

    /// <summary>Only the independently admitted standalone world games bypass implicit selected-record composition.</summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion, true)]
    [InlineData(BethesdaGame.Fallout4, true)]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    [InlineData(BethesdaGame.Skyrim, false)]
    [InlineData(BethesdaGame.Fallout76, true)]
    [InlineData(BethesdaGame.Unknown, false)]
    public void StandaloneRoutingDoesNotWidenOtherGames(BethesdaGame game, bool expected) =>
        Assert.Equal(expected, WorldTerrainNativeCaptureCommand.SupportsStandaloneWorldSource(game));

    /// <summary>Even a single explicitly selected FO4 master retains the existing unsupported-order refusal.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitFallout4LoadOrderRemainsUnsupported(bool secondPlugin)
    {
        using var fixture = new SourceFixture();
        var paths = new[] { fixture.Path };
        if (secondPlugin)
        {
            var second = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(fixture.Path)!, "Other.esm");
            File.WriteAllBytes(second, fixture.Bytes);
            paths = [fixture.Path, second];
        }
        Assert.True(WorldTerrainNativeCaptureCommand.SupportsStandaloneWorldSource(GameDetector.DetectFromFile(fixture.Path).Game));
        await Assert.ThrowsAsync<NotSupportedException>(() => SelectedViewCli.LoadAsync(
            fixture.Path, paths, false, TestContext.Current.CancellationToken));
        Assert.Equal((byte)'T', fixture.Source.Accessor!.ReadByte(0));
    }

    /// <summary>Absent source-order evidence and authored dependencies remain unsupported.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public void MissingOrNonzeroMasterCountIsUnsupported(int? count)
    {
        using var fixture = new SourceFixture();
        fixture.Source.RawResult.EsmRecords!.PluginMasterCount = count;
        Assert.Throws<NotSupportedException>(() => WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout4Source(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>Independent complete-header validation refuses misleading scan metadata and unqualified layouts.</summary>
    [Theory]
    [InlineData("master")]
    [InlineData("not-master")]
    [InlineData("light")]
    [InlineData("oblivion")]
    [InlineData("big-endian")]
    public void UnqualifiedPhysicalHeaderIsUnsupported(string fault)
    {
        using var fixture = new SourceFixture(fault);
        Assert.Throws<NotSupportedException>(() => WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout4Source(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>A tolerant parsed prefix cannot admit malformed or out-of-bounds header payloads.</summary>
    [Theory]
    [InlineData("tail")]
    [InlineData("payload")]
    [InlineData("extent")]
    [InlineData("duplicate-hedr")]
    [InlineData("short")]
    [InlineData("short-payload")]
    public void MalformedHeaderIsRejected(string fault)
    {
        using var fixture = new SourceFixture(fault);
        Assert.Throws<InvalidDataException>(() => WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout4Source(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>Semantic and raw-scan identity must both name the admitted PC layout.</summary>
    [Theory]
    [InlineData("semantic-game")]
    [InlineData("scan-game")]
    [InlineData("big-endian")]
    [InlineData("record-size")]
    [InlineData("tes3")]
    public void ForeignMetadataIsUnsupported(string fault)
    {
        using var fixture = new SourceFixture(fault);
        var scan = fixture.Source.RawResult.EsmRecords!;
        switch (fault)
        {
            case "semantic-game": break; // Set through the init-only record collection in the fixture.
            case "scan-game": scan.Game = BethesdaGame.Skyrim; break;
            case "big-endian": scan.MainRecords[0] = scan.MainRecords[0] with { IsBigEndian = true }; break;
            case "record-size": scan.MainRecords[0] = scan.MainRecords[0] with { HeaderSize = 20 }; break;
            case "tes3": scan.IsTes3 = true; break;
        }
        Assert.Throws<NotSupportedException>(() => WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout4Source(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>Cancellation precedes any attempt to access source metadata or a mapping.</summary>
    [Fact]
    public void CancellationDoesNotRequireAnOpenSource()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var source = new UnifiedAnalysisResult();
        Assert.Throws<OperationCanceledException>(() =>
            WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout4Source(source, cancelled.Token));
    }

    /// <summary>A terrain-only Fallout 76 master keeps its original grid and source mapping.</summary>
    [Fact]
    public void Fallout76StaticSourcePreservesNativeTerrainAndOwnership()
    {
        using var fixture = new SourceFixture(game: BethesdaGame.Fallout76);
        var native = new float[129, 129];
        native[1, 1] = 32;
        var heights = new LandHeightmap { HeightDeltas = [], ExactHeights = native };
        var cell = new CellRecord { FormId = 0x900, GridX = 0, GridY = 0, Heightmap = heights };
        fixture.Source.Records.Cells.Add(cell);
        Assert.Null(WorldTerrainNativeCaptureCommand.CreateStandaloneWorldActors(fixture.Source,
            TestContext.Current.CancellationToken));
        Assert.Same(cell, Assert.Single(fixture.Source.Records.Cells));
        Assert.Same(native, cell.Heightmap!.ExactHeights);
        Assert.Equal(32f, native[1, 1]);
        Assert.Equal((byte)'T', fixture.Source.Accessor!.ReadByte(0));
        Assert.Equal(fixture.Bytes, File.ReadAllBytes(fixture.Path));
    }

    /// <summary>A Fallout 4 master without NPC records needs no actor catalog.</summary>
    [Fact]
    public void Fallout4TerrainOnlySourceReturnsNoActors()
    {
        using var fixture = new SourceFixture();
        Assert.Null(WorldTerrainNativeCaptureCommand.CreateStandaloneWorldActors(fixture.Source,
            TestContext.Current.CancellationToken));
        Assert.Equal((byte)'T', fixture.Source.Accessor!.ReadByte(0));
    }

    /// <summary>Physical NPC identities survive lazy decoding; a runtime ID with the same low bits is not an alias.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4, 0x00002F1Eu)]
    [InlineData(BethesdaGame.Fallout76, 0x00405EA1u)]
    public void StandaloneActorRetainsPhysicalIdentityAfterMappingRelease(BethesdaGame game, uint id)
    {
        using var fixture = new SourceFixture(game: game, additionalRecords:
            [.. Record("NPC_", id), .. Record("REFR", 0xFF000000 | id)]);
        var descriptor = Assert.Single(fixture.Source.RawResult.EsmRecords!.MainRecords,
            record => record.RecordType == "NPC_");
        var catalog = WorldTerrainNativeCaptureCommand.CreateStandaloneWorldActors(fixture.Source,
            TestContext.Current.CancellationToken);
        Assert.NotNull(catalog);
        var actor = Assert.Single(catalog.Actors);
        Assert.Equal(id, actor.BaseFormId);
        Assert.Equal(id, actor.Source.FileLocalFormId);
        Assert.Equal(id, actor.Source.LoadOrderFormId);
        Assert.Equal(fixture.Path, actor.Source.FilePath);
        Assert.Equal(System.IO.Path.GetFileName(fixture.Path), actor.Source.Plugin);
        Assert.Equal(descriptor.Offset, actor.Source.Offset);
        Assert.Equal("NPC_", actor.Source.Signature);
        Assert.Equal("Actor01", actor.Source.EditorId);
        Assert.False(actor.Source.WasClamped);
        Assert.Same(actor, catalog.Resolve(new PlacedReference { RecordType = "ACHR", BaseFormId = id }));
        Assert.Null(catalog.Resolve(new PlacedReference { RecordType = "ACHR", BaseFormId = 0xFF000000 | id }));
        Assert.Equal((byte)'T', fixture.Source.Accessor!.ReadByte(0));

        fixture.Source.Dispose();
        var resolver = catalog.OpenAppearance(TestContext.Current.CancellationToken);
        Assert.Equal(game, resolver.Game);
        Assert.Equal(id, Assert.Single(resolver.GetAllNpcs()).Key);
        Assert.Equal(fixture.Bytes, File.ReadAllBytes(fixture.Path));
    }

    /// <summary>Duplicate, deleted, conflicting and foreign-slot identities cannot become a placed actor.</summary>
    [Theory]
    [InlineData("NPC_", 0x00002F1Eu, 0u, true)]
    [InlineData("NPC_", 0x00002F1Eu, 0x20u, true)]
    [InlineData("NPC_", 0x00002F1Eu, 0x20u, false)]
    [InlineData("REFR", 0x00002F1Eu, 0u, true)]
    [InlineData("REFR", 0x01002F1Eu, 0u, true)]
    public void AmbiguousOrDeletedActorIsExcluded(string signature, uint id, uint flags, bool includeLive)
    {
        byte[] original = includeLive ? Record("NPC_", 0x2F1E) : [];
        using var fixture = new SourceFixture(additionalRecords: [.. original, .. Record(signature, id, flags)]);
        Assert.Null(WorldTerrainNativeCaptureCommand.CreateStandaloneWorldActors(fixture.Source,
            TestContext.Current.CancellationToken));
        Assert.Equal((byte)'T', fixture.Source.Accessor!.ReadByte(0));
        Assert.Equal(fixture.Bytes, File.ReadAllBytes(fixture.Path));
    }

    /// <summary>Lazy reopening refuses stale physical headers and changed files instead of decoding another actor.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LazyActorDecodeRejectsStaleSource(bool staleDescriptor)
    {
        using var fixture = new SourceFixture(additionalRecords: Record("NPC_", 0x2F1E));
        if (staleDescriptor)
        {
            var records = fixture.Source.RawResult.EsmRecords!.MainRecords;
            var index = records.FindIndex(record => record.RecordType == "NPC_");
            records[index] = records[index] with { Flags = 0x400 };
        }
        var catalog = WorldTerrainNativeCaptureCommand.CreateStandaloneWorldActors(fixture.Source,
            TestContext.Current.CancellationToken);
        Assert.NotNull(catalog);
        fixture.Source.Dispose();
        if (staleDescriptor)
        {
            Assert.Throws<InvalidDataException>(() => catalog.OpenAppearance(TestContext.Current.CancellationToken));
        }
        else
        {
            File.WriteAllBytes(fixture.Path, [.. fixture.Bytes, 0]);
            Assert.Throws<IOException>(() => catalog.OpenAppearance(TestContext.Current.CancellationToken));
        }
    }

    private static byte[] Record(string signature, uint id, uint flags = 0)
    {
        var record = EsmTestRecordBuilder.BuildMinimalRecordLE(signature, id, "EDID", "Actor01\0"u8.ToArray());
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(8), flags);
        return record;
    }

    /// <summary>FO76 cannot use explicit selected-record composition, even with only one selected plugin.</summary>
    [Fact]
    public async Task ExplicitFallout76LoadOrderRemainsUnsupported()
    {
        using var fixture = new SourceFixture(game: BethesdaGame.Fallout76);
        Assert.True(WorldTerrainNativeCaptureCommand.SupportsStandaloneWorldSource(
            GameDetector.DetectFromFile(fixture.Path).Game));
        await Assert.ThrowsAsync<NotSupportedException>(() => SelectedViewCli.LoadAsync(
            fixture.Path, [fixture.Path], false, TestContext.Current.CancellationToken));
        Assert.Equal((byte)'T', fixture.Source.Accessor!.ReadByte(0));
    }

    /// <summary>FO76 physical-header checks cannot be bypassed with independent successful scan metadata.</summary>
    [Theory]
    [InlineData("master")]
    [InlineData("not-master")]
    [InlineData("light")]
    [InlineData("oblivion")]
    [InlineData("big-endian")]
    [InlineData("semantic-game")]
    public void Fallout76UnqualifiedSourceIsUnsupported(string fault)
    {
        using var fixture = new SourceFixture(fault, BethesdaGame.Fallout76);
        Assert.Throws<NotSupportedException>(() => WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout76Source(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>The new route retains bounded complete-header validation.</summary>
    [Theory]
    [InlineData("extent")]
    [InlineData("payload")]
    [InlineData("duplicate-hedr")]
    [InlineData("short")]
    public void Fallout76MalformedHeaderIsRejected(string fault)
    {
        using var fixture = new SourceFixture(fault, BethesdaGame.Fallout76);
        Assert.Throws<InvalidDataException>(() => WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout76Source(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>Unknown and nonzero dependencies cannot be treated as a standalone FO76 master.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public void Fallout76MissingOrNonzeroMasterCountIsUnsupported(int? count)
    {
        using var fixture = new SourceFixture(game: BethesdaGame.Fallout76);
        fixture.Source.RawResult.EsmRecords!.PluginMasterCount = count;
        Assert.Throws<NotSupportedException>(() => WorldTerrainNativeCaptureCommand.CreateStandaloneWorldActors(
            fixture.Source, TestContext.Current.CancellationToken));
    }

    /// <summary>FO76 remains dry-only; the previous FO4 water admission is unchanged.</summary>
    [Fact]
    public void Fallout76WaterRemainsUnsupported()
    {
        WorldTerrainNativeCaptureCommand.ValidateWaterSupport(BethesdaGame.Fallout76, false);
        WorldTerrainNativeCaptureCommand.ValidateWaterSupport(BethesdaGame.Fallout4, true);
        Assert.Throws<NotSupportedException>(() =>
            WorldTerrainNativeCaptureCommand.ValidateWaterSupport(BethesdaGame.Fallout76, true));
    }

    /// <summary>
    ///     Morrowind's sea is one lattice the capture does not bind yet, and its cells carry no per-cell water, so
    ///     --water is refused rather than succeeding with no sea. Near miss: admitted, drawing nothing.
    /// </summary>
    [Fact]
    public void MorrowindWaterIsRefusedUntilTheCaptureBindsTheSea()
    {
        WorldTerrainNativeCaptureCommand.ValidateWaterSupport(BethesdaGame.Morrowind, false);
        Assert.Throws<NotSupportedException>(() =>
            WorldTerrainNativeCaptureCommand.ValidateWaterSupport(BethesdaGame.Morrowind, true));
    }

    /// <summary>New FO76 captures use neutral lighting; authored grading and --hour remain explicitly unsupported.</summary>
    [Fact]
    public void Fallout76NeutralCaptureDoesNotAdmitAtmosphereOrGrading()
    {
        var context = new WorldTerrainImageSpaceContext(BethesdaGame.Fallout76,
            new WorldspaceRecord { FormId = 0x100 }, [], [], "none");
        var cells = new Dictionary<(int X, int Y), CellRecord>();
        Assert.Equal("neutral", context.Resolve(cells, Vector3.Zero).Source);
        Assert.Throws<NotSupportedException>(() =>
            (context with { Selector = "automatic" }).Resolve(cells, Vector3.Zero));
        Assert.Throws<NotSupportedException>(() =>
            WorldAtmosphereCaptureContext.Create(context, 12, []));
    }

    /// <summary>Cancellation precedes any source access in both the new validator and actor selection.</summary>
    [Fact]
    public void Fallout76CancellationDoesNotRequireSourceMapping()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var source = new UnifiedAnalysisResult();
        Assert.Throws<OperationCanceledException>(() =>
            WorldTerrainNativeCaptureCommand.ValidateStandaloneFallout76Source(source, cancelled.Token));
        Assert.Throws<OperationCanceledException>(() =>
            WorldTerrainNativeCaptureCommand.CreateStandaloneWorldActors(source, cancelled.Token));
    }

    /// <summary>Independent valid scan metadata accompanies a tiny physical master or a deliberately malformed header.</summary>
    private sealed class SourceFixture : IDisposable
    {
        private readonly string _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bmt-fo4-world-" + Guid.NewGuid().ToString("N"));
        internal string Path { get; }
        internal byte[] Bytes { get; }
        internal UnifiedAnalysisResult Source { get; }

        internal SourceFixture(string fault = "none", BethesdaGame game = BethesdaGame.Fallout4,
            byte[]? additionalRecords = null)
        {
            Directory.CreateDirectory(_directory);
            Path = System.IO.Path.Combine(_directory, game == BethesdaGame.Fallout76 ? "SeventySix.esm" : "Fallout4.esm");
            var hedr = new byte[12];
            BinaryPrimitives.WriteSingleLittleEndian(hedr, 0.95f);
            var header = EsmTestRecordBuilder.BuildMinimalRecordLE("TES4", 0, "HEDR", hedr);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 1);
            var stat = EsmTestRecordBuilder.BuildMinimalRecordLE("STAT", 0x800, "EDID", "Static01\0"u8.ToArray());
            additionalRecords ??= [];
            var scan = EsmDescriptorScanner.Scan([.. header, .. stat, .. additionalRecords]).ScanResult;
            scan.Game = game;
            scan.PluginMasterCount = 0; // Physical header validation must not trust this independent zero.
            if (fault == "not-master") BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 0);
            if (fault == "light") BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 0x201);
            byte[] tail = fault switch
            {
                "master" => [.. "MAST"u8, 10, 0, .. "Other.esm\0"u8],
                "tail" => [(byte)'M'],
                "payload" => [.. "CNAM"u8, 4, 0, (byte)'A'],
                "duplicate-hedr" => [.. "HEDR"u8, 12, 0, .. hedr],
                _ => []
            };
            header = [.. header, .. tail];
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(18 + tail.Length));
            if (fault == "extent") BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), 65536);
            if (fault == "oblivion") header = [.. header.AsSpan(0, 20), .. header.AsSpan(24)];
            if (fault == "big-endian") "4SET"u8.CopyTo(header);
            Bytes = fault switch
            {
                "short" => header[..24],
                "short-payload" => header[..36],
                _ => [.. header, .. stat, .. additionalRecords]
            };
            File.WriteAllBytes(Path, Bytes);
            Source = new UnifiedAnalysisResult
            {
                FileType = AnalysisFileType.EsmFile, FilePath = Path,
                Records = new RecordCollection { Game = fault == "semantic-game" ? BethesdaGame.Skyrim : game },
                RawResult = new AnalysisResult { FilePath = Path, FileSize = Bytes.Length, EsmRecords = scan }
            };
            var mapping = MemoryMappedFile.CreateFromFile(Path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
            Source.SetDisposables(mapping, mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read));
        }

        public void Dispose()
        {
            Source.Dispose();
            Directory.Delete(_directory, recursive: true);
        }
    }
}
