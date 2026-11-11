using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     SF-SCHEMA Fact 1b, a report that asserts nothing: every UNGATED type of the generated Starfield schema decoded the
///     way Fact 1 decodes the gated ones, over Starfield.esm only (the 14 masters hold 7,490,102 records, 689,041 REFR
///     among them, beyond a test's normal length), printing per type its clean and failed records and the issue paths,
///     as the evidence for a later gate change (R-G2).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Tool)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class StarfieldSchemaUngatedDecodeReportTests(ITestOutputHelper output)
{
    [Fact]
    public void Starfield_UngatedTypes_DecodeReport()
    {
        var starfield = RealAssetPaths.Masters.Starfield();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(starfield is not null,
            "Starfield.esm not found (set BETHESDA_TEST_DATA_ROOT or install Starfield).");

        var ungated = StarfieldSchema.Records
            .Where(r => !StarfieldSchemaGate.Types.Contains(r.Signature))
            .GroupBy(r => r.Signature, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var tables = LocalizedStringTables.TryLoad(starfield!);
        var perType = new Dictionary<string, (int Clean, int Failed, SchemaDecodeDiagnostics Issues)>(
            StringComparer.Ordinal);
        var cancellation = TestContext.Current.CancellationToken;

        foreach (var record in PluginRecordStream.Read(starfield!, ungated.ContainsKey))
        {
            cancellation.ThrowIfCancellationRequested();
            if (!ungated.TryGetValue(record.Signature, out var schema))
            {
                continue;
            }

            var diagnostics = new SchemaDecodeDiagnostics();
            SchemaRecordDecoder.Decode(schema, record.Subrecords, game: BethesdaGame.Starfield,
                formVersion: record.FormVersion, localizedStrings: tables, diagnostics: diagnostics);
            var failed = diagnostics.Count(SchemaDecodeIssue.Unmatched) + diagnostics.Count(SchemaDecodeIssue.Leftover) +
                         diagnostics.Count(SchemaDecodeIssue.Truncated) > 0;
            var (clean, failures, issues) = perType.TryGetValue(record.Signature, out var current)
                ? current
                : (0, 0, new SchemaDecodeDiagnostics());
            issues.Add(diagnostics);
            perType[record.Signature] = failed ? (clean, failures + 1, issues) : (clean + 1, failures, issues);
        }

        foreach (var (type, (clean, failed, issues)) in perType.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            output.WriteLine($"{type}: {clean} clean, {failed} with an Unmatched, Leftover or Truncated issue");
            foreach (var (key, entry) in issues.Entries
                         .Where(e => e.Key.Issue is not (SchemaDecodeIssue.Opaque or SchemaDecodeIssue.GroupEnded))
                         .OrderByDescending(e => e.Value.Count).Take(10))
            {
                output.WriteLine($"    {key.Path} {key.Issue} x{entry.Count}");
            }
        }
    }
}
