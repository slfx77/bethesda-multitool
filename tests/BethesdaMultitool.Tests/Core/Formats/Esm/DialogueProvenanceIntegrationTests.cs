using System.Globalization;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DialogueProvenanceIntegrationTests(SampleFileFixture samples)
{
    private readonly SampleFileFixture _samples = samples;

    [Fact]
    public async Task Provenance_OnXex44Dump_ResolvesVms42GoodbyeTopic()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(_samples.ReleaseDumpXex44 is null, "Release xex44 dump not available");

        var result = await WithParsedDumpAsync(_samples.ReleaseDumpXex44!, (parser, parsed, _) =>
        {
            var info = parsed.Dialogues.FirstOrDefault(dialogue => dialogue.FormId == 0x00146E1C);
            Assert.NotNull(info);

            var topic = parsed.DialogTopics.FirstOrDefault(dialogueTopic => dialogueTopic.FormId == 0x00147493);
            Assert.NotNull(topic);

            var inspector = new DialogueProvenanceInspector(parser._context, parsed.Dialogues);
            return (Info: info, TopicReport: inspector.InspectTopic(topic));
        });

        Assert.Contains(0x00147493u, result.Info.LinkToTopics);
        Assert.Equal("Goodbye.", result.TopicReport.DecodedText);
    }

    [Fact]
    public async Task Provenance_OnXex44Dump_ClassifiesMichelleBarterAsMissingTesFilePage()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(_samples.ReleaseDumpXex44 is null, "Release xex44 dump not available");

        var report = await WithParsedDumpAsync(_samples.ReleaseDumpXex44!, (parser, parsed, _) =>
        {
            var info = parsed.Dialogues.FirstOrDefault(dialogue => dialogue.FormId == 0x000E88EF);
            Assert.NotNull(info);

            var inspector = new DialogueProvenanceInspector(parser._context, parsed.Dialogues);
            return inspector.InspectInfo(info);
        });

        Assert.True(report.Dialogue.TesFileOffset > 0);
        Assert.Equal(DialogueTesFileScriptRecoveryStatus.MappedPageMissing, report.ResultScriptRecovery.Status);
    }

    /// <summary>
    ///     DUMP-PROVENANCE-GUI, the Dialogue tab's way: the dump loaded as the GUI loads it (no parser context kept),
    ///     its source made from the session's records, accessor, regions and own resolver, says the two facts the tests
    ///     above read through the parse's context, in the rows' words: DIAL 0x00147493's runtime name "Goodbye." and
    ///     INFO 0x000E88EF's missing plugin file page. Near miss: a source that needs the parser context the GUI drops,
    ///     or reads a record of another collection.
    /// </summary>
    [Fact]
    public async Task Provenance_OnXex44Dump_ReadsTheGuiSessionWithoutAParserContext()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(_samples.ReleaseDumpXex44 is null, "Release xex44 dump not available");

        var path = _samples.ReleaseDumpXex44!;
        var token = TestContext.Current.CancellationToken;
        using var session = await SemanticFileLoader.LoadAsync(path,
            new SemanticFileLoadOptions { FileType = AnalysisFileType.Minidump }, token);
        Assert.Null(session.ParserContext);
        Assert.NotNull(session.Accessor);
        var resolver = session.Resolver;
        var source = DumpDialogueProvenanceSource.TryCreate(session.FileType, new MmfMemoryAccessor(session.Accessor),
            new FileInfo(path).Length, session.RawResult.MinidumpInfo, session.Records,
            id => id == 0 ? null : resolver.GetEditorId(id) ?? resolver.GetDisplayName(id), token);
        Assert.NotNull(source);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        var topic = Assert.Single(source.Inspect(null, 0x00147493, strings, token).Sections);
        Assert.Equal("Goodbye.", Assert.Single(topic.Rows, row => row.Label == "Name from the runtime string").Value);

        var info = Assert.Single(source.Inspect(0x000E88EF, null, strings, token).Sections);
        Assert.Equal("That part of the plugin file is not in the dump",
            Assert.Single(info.Rows, row => row.Label == "Result script from the plugin's bytes").Value);
    }

    [Fact]
    public async Task ProtoEsm_MichelleBarterInfo_ContainsCanonicalShowBarterMenuCommand()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        // The July 2010 prototype's master: its INFO 0x000E88EF carries the SCTX "Showbartermenu" (measured 2026-10-14).
        Assert.SkipWhen(_samples.Xbox360July2010Esm is null, "Xbox 360 July 2010 prototype ESM not available");

        const ushort opcode = 0x1173;
        var command = ScriptFunctionTable.Get(opcode);
        Assert.NotNull(command);
        Assert.Equal("ShowBarterMenu", command.Name);
        Assert.Equal("sbm", command.ShortName);

        var dialogue = await WithParsedEsmAsync(_samples.Xbox360July2010Esm,
            parsed => { return parsed.Dialogues.FirstOrDefault(info => info.FormId == 0x000E88EF); });

        Assert.NotNull(dialogue);
        Assert.Contains(
            dialogue.ResultScripts,
            script => ContainsCommandSpelling(script.SourceText, command.Name) ||
                      ContainsCommandSpelling(script.SourceText, command.ShortName) ||
                      ContainsCommandSpelling(script.DecompiledText, command.Name) ||
                      ContainsCommandSpelling(script.DecompiledText, command.ShortName));
    }

    private static bool ContainsCommandSpelling(string? text, string spelling)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(spelling))
        {
            return false;
        }

        var start = 0;
        while ((start = text.IndexOf(spelling, start, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var end = start + spelling.Length;
            var hasIdentifierBefore = start > 0 && IsIdentifierCharacter(text[start - 1]);
            var hasIdentifierAfter = end < text.Length && IsIdentifierCharacter(text[end]);
            if (!hasIdentifierBefore && !hasIdentifierAfter)
            {
                return true;
            }

            start++;
        }

        return false;
    }

    private static bool IsIdentifierCharacter(char value)
    {
        return char.IsAsciiLetterOrDigit(value) || value == '_';
    }

    private static async Task<T> WithParsedDumpAsync<T>(
        string dumpPath,
        Func<RecordParser, RecordCollection, AnalysisResult, T> projector)
    {
        var analyzer = new MinidumpAnalyzer();
        var analysis = await analyzer.AnalyzeAsync(dumpPath, null, true, false, CancellationToken.None);

        using var mmf = MemoryMappedFile.CreateFromFile(dumpPath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        using var accessor = mmf.CreateViewAccessor(0, new FileInfo(dumpPath).Length, MemoryMappedFileAccess.Read);

        var parser = new RecordParser(
            analysis.EsmRecords!,
            analysis.FormIdMap,
            accessor,
            new FileInfo(dumpPath).Length,
            analysis.MinidumpInfo);
        var parsed = parser.ParseAll();
        return projector(parser, parsed, analysis);
    }

    private static async Task<T> WithParsedEsmAsync<T>(
        string esmPath,
        Func<RecordCollection, T> projector)
    {
        var analysis = await EsmFileAnalyzer.AnalyzeAsync(esmPath, null, CancellationToken.None);

        using var mmf = MemoryMappedFile.CreateFromFile(esmPath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        using var accessor = mmf.CreateViewAccessor(0, new FileInfo(esmPath).Length, MemoryMappedFileAccess.Read);

        var parser = new RecordParser(analysis.EsmRecords!, analysis.FormIdMap, accessor, new FileInfo(esmPath).Length);
        var parsed = parser.ParseAll();
        return projector(parsed);
    }
}