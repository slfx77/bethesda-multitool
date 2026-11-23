using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.CLI.Commands.Esm;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

/// <summary>
///     The format-aware semantic dispatch that replaced the TES3 branch inside <see cref="RecordParser" />: the
///     framing marker selects the TES3 parser, TES4 scans keep the typed parser, and cancellation, progress and
///     source ownership are unchanged. Expected values are literal fixture bytes, never another parser's output.
///     The class joins the global console collection because its command control swaps the process console.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class SemanticTes3DispatchTests
{
    [Fact]
    public void SelectedDefinitionsKeepOriginalIdsAndTypedValuesWithoutBuildingDisplayTrees()
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        using var accessor = new SemanticParseMemoryProbe(bytes);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length, null);
        var selected = SemanticFileLoader.ParseRecords(context,
            cancellationToken: TestContext.Current.CancellationToken, tes3DefinitionTypes: new HashSet<string> { "GMST" });

        Assert.Equal([0x101u, 0x102u], selected.GenericRecords.Select(record => record.FormId));
        Assert.Equal("fDispatchSecond", selected.FormIdToEditorId[0x102]);
        Assert.Equal(7.5f, selected.GenericRecords[1].Tes3?.GameSetting?.FloatValue);
        Assert.All(selected.GenericRecords, record =>
        {
            Assert.Empty(record.Fields);
            Assert.Null(record.DecodedTree);
        });

        var actorsOnly = SemanticFileLoader.ParseRecords(context,
            cancellationToken: TestContext.Current.CancellationToken, tes3DefinitionTypes: new HashSet<string> { "NPC_" });
        Assert.Empty(actorsOnly.GenericRecords);
        Assert.Empty(actorsOnly.FormIdToEditorId);
    }

    /// <summary>
    ///     The framing marker, not the game label, selects TES3, and the parser copies the scan's game as it is (the
    ///     file analyzer decides the label: Morrowind for a real TES3 scan since MW-GAME-IDENTITY, Unknown before, when
    ///     it read the game from a TES4 header only). Unknown and the contradictory FalloutNewVegas are labels no
    ///     loader gives a TES3 scan now; dispatch keyed on the game would hand both to the TES4 parser, which refuses
    ///     them. The loader's own label is pinned by Tes3GameIdentityLoadTests.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Unknown)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Tes3MarkerSelectsFourByteFramingWithoutReclassifyingTheGame(BethesdaGame game)
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        scan.Game = game;
        using var accessor = new SemanticParseMemoryProbe(bytes);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length, null);
        var progress = new SemanticParseProgressProbe();

        var records = SemanticFileLoader.ParseRecords(context, progress,
            cancellationToken: TestContext.Current.CancellationToken);

        AssertTes3Values(records);
        Assert.Equal(game, records.Game);
        Assert.Equal(game, scan.Game);
        Assert.Equal([(0, "Parsing TES3 records..."), (100, "Complete")], progress.Updates);
        Assert.Equal(2, accessor.ReadCount);
    }

    /// <summary>
    ///     Unknown and FNV TES4 scans still decode typed records without changing the scan's game. Sending a non-TES3
    ///     scan to the TES3 parser would yield a generic WEAP row, IsTes3 and no typed weapon.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Unknown)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Tes4TypedValuesAndGameSelectionStayUnchanged(BethesdaGame game)
    {
        var bytes = BuildRecordBytes(0x601, "WEAP", false,
            ("EDID", NullTermString("DispatchWeapon")), ("FULL", NullTermString("Dispatch Weapon")));
        var scan = new EsmRecordScanResult
        {
            Game = game,
            MainRecords = [new DetectedMainRecord("WEAP", (uint)(bytes.Length - 24), 0, 0x601, 0, false)]
        };
        using var accessor = new SemanticParseMemoryProbe(bytes);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length, null);

        var records = SemanticFileLoader.ParseRecords(context,
            cancellationToken: TestContext.Current.CancellationToken);

        var weapon = Assert.Single(records.Weapons);
        Assert.Equal("DispatchWeapon", weapon.EditorId);
        Assert.Equal("Dispatch Weapon", weapon.FullName);
        Assert.Equal(0x601u, weapon.FormId);
        Assert.False(records.IsTes3);
        Assert.Empty(records.GenericRecords);
        Assert.Equal(game, records.Game);
        Assert.Equal(game, scan.Game);
    }

    /// <summary>
    ///     Header detection resolves FNV on the context while the scan stays Unknown, which is the premise the FNV
    ///     game-detection census measures. A dispatcher that copied the resolved game into the scan fails here.
    /// </summary>
    [Fact]
    public void Tes4HeaderDetectionDoesNotOverwriteTheScanGame()
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.34f);
        var header = BuildRecordBytes(0, "TES4", false, ("HEDR", hedr));
        var weapon = BuildRecordBytes(0x601, "WEAP", false,
            ("EDID", NullTermString("HeaderWeapon")), ("FULL", NullTermString("Header Weapon")));
        var bytes = new byte[header.Length + weapon.Length];
        header.CopyTo(bytes, 0);
        weapon.CopyTo(bytes, header.Length);
        var scan = new EsmRecordScanResult
        {
            MainRecords =
            [
                new DetectedMainRecord("TES4", (uint)(header.Length - 24), 0, 0, 0, false),
                new DetectedMainRecord("WEAP", (uint)(weapon.Length - 24), 0, 0x601, header.Length, false)
            ]
        };
        using var accessor = new SemanticParseMemoryProbe(bytes);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length, null);
        // Precondition: the context, not the scan, carries the detected game into the parse.
        Assert.Equal(BethesdaGame.FalloutNewVegas, context.Game);

        var records = SemanticFileLoader.ParseRecords(context,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(BethesdaGame.Unknown, scan.Game);
        Assert.Equal(BethesdaGame.FalloutNewVegas, records.Game);
        Assert.Equal("HeaderWeapon", Assert.Single(records.Weapons).EditorId);
    }

    /// <summary>
    ///     The low-tier TES4 parser refuses a TES3 scan before reading. Leaving the TES3 branch in place would return
    ///     records; decoding with six-byte TES4 subrecord framing would read the fixture first.
    /// </summary>
    [Fact]
    public void RecordParserRefusesMisroutedTes3BeforeReading()
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        using var accessor = new SemanticParseMemoryProbe(bytes);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length, null);

        Assert.Throws<NotSupportedException>(() =>
            new RecordParser(context).ParseAll(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(0, accessor.ReadCount);
    }

    /// <summary>
    ///     Pre-cancellation neither starts progress nor reads, and leaves an outer cancellation scope in place.
    ///     Installing the token before the check without restoring it, or reporting first, fails here.
    /// </summary>
    [Fact]
    public void CanceledDispatchDoesNotReadOrReplaceThePriorToken()
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        using var accessor = new SemanticParseMemoryProbe(bytes);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length, null);
        using var prior = new CancellationTokenSource();
        using var priorScope = context.UseCancellation(prior.Token);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var progress = new SemanticParseProgressProbe();

        var failure = Assert.Throws<OperationCanceledException>(() =>
            SemanticFileLoader.ParseRecords(context, progress, cancellationToken: canceled.Token));

        Assert.Equal(canceled.Token, failure.CancellationToken);
        Assert.Equal(prior.Token, context.CancellationToken);
        Assert.Equal(0, accessor.ReadCount);
        Assert.Empty(progress.Updates);
    }

    /// <summary>
    ///     Cancellation after the first read stops the second record. Running the TES3 parser without installing the
    ///     caller's token on the context would read both records (two reads) before the final check threw.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationDuringTes3ReadStopsTheSecondRecord(bool definitionsOnly)
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        using var canceled = new CancellationTokenSource();
        using var accessor = new SemanticParseMemoryProbe(bytes, canceled.Cancel);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length, null);
        using var prior = new CancellationTokenSource();
        using var priorScope = context.UseCancellation(prior.Token);
        var progress = new SemanticParseProgressProbe();
        var types = definitionsOnly ? new HashSet<string> { "GMST" } : null;

        var failure = Assert.Throws<OperationCanceledException>(() =>
            SemanticFileLoader.ParseRecords(context, progress, cancellationToken: canceled.Token,
                tes3DefinitionTypes: types));

        Assert.Equal(canceled.Token, failure.CancellationToken);
        Assert.Equal(1, accessor.ReadCount);
        Assert.Equal(prior.Token, context.CancellationToken);
        Assert.Equal((0, "Parsing TES3 records..."), Assert.Single(progress.Updates));
        Assert.False(accessor.IsDisposed);
    }

    /// <summary>
    ///     A failing progress sink escapes with the prior token restored. Installing the token without a disposal
    ///     scope would leave the test token on the context after the exception.
    /// </summary>
    [Fact]
    public void FailedProgressRestoresThePriorContextWithoutReading()
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        using var accessor = new SemanticParseMemoryProbe(bytes);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length, null);
        using var prior = new CancellationTokenSource();
        using var priorScope = context.UseCancellation(prior.Token);
        var expected = new InvalidOperationException("progress failed");
        var progress = new SemanticParseProgressProbe(() => throw expected);

        var failure = Assert.Throws<InvalidOperationException>(() => SemanticFileLoader.ParseRecords(context,
            progress, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Same(expected, failure);
        Assert.Equal(prior.Token, context.CancellationToken);
        Assert.Equal(0, accessor.ReadCount);
        Assert.False(accessor.IsDisposed);
    }

    /// <summary>
    ///     The dispatch-only seam used by the cell and analyzer commands borrows the mapping and keeps the raw scan.
    ///     Running the loader's scan-intermediate release in the seam would clear the name references.
    /// </summary>
    [Fact]
    public void DispatchPreservesBorrowedMappingAndScanIntermediates()
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        var reference = new NameSubrecord(0x1234, 7, false);
        scan.NameReferences.Add(reference);
        using var mapping = MemoryMappedFile.CreateNew(null, bytes.Length);
        using var accessor = mapping.CreateViewAccessor(0, bytes.Length);
        accessor.WriteArray(0, bytes, 0, bytes.Length);
        var context = new RecordParserContext(scan, null, accessor, bytes.Length);
        using var prior = new CancellationTokenSource();
        using var priorScope = context.UseCancellation(prior.Token);

        var records = SemanticFileLoader.ParseRecords(context,
            cancellationToken: TestContext.Current.CancellationToken);

        AssertTes3Values(records);
        Assert.Same(reference, Assert.Single(scan.NameReferences));
        Assert.Equal(2, scan.MainRecords.Count);
        Assert.Equal((byte)'G', accessor.ReadByte(0));
        Assert.Equal(prior.Token, context.CancellationToken);
    }

    /// <summary>
    ///     The buffer loader dispatches TES3 and its disposable result never owns the supplied accessor. A loader left
    ///     on the TES4 parser would now throw; one that disposed the borrowed source would fail the final read.
    /// </summary>
    [Fact]
    public void BufferLoadUsesTes3AndLeavesTheBorrowedSourceOpen()
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        using var accessor = new SemanticParseMemoryProbe(bytes);
        var analysis = new AnalysisResult { EsmRecords = scan, FileSize = bytes.Length };
        using var loaded = SemanticFileLoader.LoadFromAnalysisResult(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".esm"),
            analysis, AnalysisFileType.EsmFile, new SemanticFileLoadOptions { RetainParserContext = true },
            accessor, bytes.Length, TestContext.Current.CancellationToken);

        AssertTes3Values(loaded.Records);
        Assert.Same(analysis, loaded.RawResult);
        Assert.Same(accessor, loaded.ParserContext!.Accessor);
        loaded.Dispose();

        Assert.False(accessor.IsDisposed);
        Assert.Null(loaded.ParserContext);
        var first = new byte[1];
        Assert.Equal(1, accessor.ReadArray(0, first, 0, 1));
        Assert.Equal((byte)'G', first[0]);
    }

    /// <summary>
    ///     The file loader owns its mapping until the result is disposed: readable before, closed after. Premature
    ///     disposal fails the first read and a leaked mapping fails the second.
    /// </summary>
    [Fact]
    public void FileLoadOwnsItsMappingUntilTheResultIsDisposed()
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "owned.esm");
        File.WriteAllBytes(path, bytes);
        using var loaded = SemanticFileLoader.LoadFromAnalysisResult(path,
            new AnalysisResult { EsmRecords = scan, FileSize = bytes.Length }, AnalysisFileType.EsmFile,
            new SemanticFileLoadOptions { RetainParserContext = true }, TestContext.Current.CancellationToken);
        var accessor = Assert.IsType<MemoryMappedViewAccessor>(loaded.Accessor);

        AssertTes3Values(loaded.Records);
        Assert.Equal((byte)'G', accessor.ReadByte(0));
        Assert.NotNull(loaded.ParserContext);
        loaded.Dispose();

        Assert.Null(loaded.ParserContext);
        Assert.Throws<ObjectDisposedException>(() => accessor.ReadByte(0));
    }

    /// <summary>
    ///     Cancellation raised by the first progress report releases the loader's own mapping. Swallowing the
    ///     cancellation fails the throw check; a leaked mapping fails the exclusive open.
    /// </summary>
    [Fact]
    public void CanceledFileLoadReleasesItsOwnedMapping()
    {
        var (bytes, scan) = SemanticTes3DispatchFixture.Create();
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "canceled.esm");
        File.WriteAllBytes(path, bytes);
        using var canceled = new CancellationTokenSource();
        var progress = new SemanticParseProgressProbe(canceled.Cancel);

        Assert.Throws<OperationCanceledException>(() => SemanticFileLoader.LoadFromAnalysisResult(path,
            new AnalysisResult { EsmRecords = scan, FileSize = bytes.Length }, AnalysisFileType.EsmFile,
            new SemanticFileLoadOptions { ParseProgress = progress }, canceled.Token));

        SemanticTes3DispatchFixture.AssertReleased(path, bytes.Length);
        Assert.Equal((0, "Parsing TES3 records..."), Assert.Single(progress.Updates));
    }

    /// <summary>
    ///     The real npc-trace command scans and parses a TES3 plugin, then reports the absent form. A cell command left
    ///     on the TES4 parser would throw NotSupportedException before the load line.
    /// </summary>
    [Fact]
    public async Task NpcTraceCommandStillLoadsTes3BeforeResolvingTheRequestedForm()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = await SemanticTes3DispatchFixture.WritePluginAsync(directory.Path, "cell-dispatch.esm",
            TestContext.Current.CancellationToken);

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(
            EsmCellCommand.CreateNpcTraceCommand(), [path, "0x00FFFFFE"], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("Loaded 0 cells", output, StringComparison.Ordinal);
        Assert.Contains("is not a recognized NPC_ base or ACHR ref", output, StringComparison.Ordinal);
        SemanticTes3DispatchFixture.AssertReleased(path, SemanticTes3DispatchFixture.Plugin().Length);
    }

    /// <summary>
    ///     Checks literal field values, original order and identity rather than comparing delegated parsers.
    /// </summary>
    private static void AssertTes3Values(RecordCollection records)
    {
        Assert.True(records.IsTes3);
        Assert.Equal(2, records.TotalRecordsProcessed);
        Assert.Collection(records.GenericRecords,
            first =>
            {
                Assert.Equal(0x101u, first.FormId);
                Assert.Equal("fDispatchFirst", first.EditorId);
                Assert.Equal(-1.25f, Assert.IsType<float>(first.Fields["FLTV.Value"]));
            },
            second =>
            {
                Assert.Equal(0x102u, second.FormId);
                Assert.Equal("fDispatchSecond", second.EditorId);
                Assert.Equal(7.5f, Assert.IsType<float>(second.Fields["FLTV.Value"]));
            });
        Assert.Empty(records.Weapons);
    }
}
