using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Minidump;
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