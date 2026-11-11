using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Guards localized display-name resolution: on a localized plugin (Skyrim/FO4/FO76) a FULL/RNAM holds a
///     4-byte string-table index, so display names must come from the table — never from rendering the index
///     bytes as Windows-1252 text. Two regressions produced that mojibake: a raw FULL pre-scan that won the
///     first-write TryAdd race (base records), and INFO RNAM (dialogue prompt) read raw then surfaced as the
///     topic display name (DIAL). This asserts almost no display name is a raw index. Skipped when the real
///     game plugin is absent (env-gated, like the parity tests).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public class LocalizedBaseNameResolutionTests
{
    [Theory]
    [InlineData("Skyrim", @"Data\Skyrim.esm")]
    [InlineData("Fallout 4", @"Data\Fallout4.esm")]
    public async Task LocalizedDisplayNames_ResolveCleanly(string gameFolder, string relativePath)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.SteamGameFile(gameFolder, relativePath);
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage(Path.GetFileName(relativePath)));

        var result = await RealAssetEsmCache.LoadAsync(
            esm, TestContext.Current.CancellationToken);

        var total = 0;
        var rawIndex = 0;
        foreach (var (_, name) in result.Records.FormIdToDisplayName)
        {
            total++;
            if (LooksLikeRawStringIndex(name))
            {
                rawIndex++;
            }
        }

        Assert.True(total > 1000, $"Expected many display names; got {total}.");
        var rawFraction = (double)rawIndex / total;
        Assert.True(rawFraction < 0.005,
            $"{Path.GetFileName(esm)}: {rawFraction:P2} of {total} display names ({rawIndex}) look like raw " +
            $".STRINGS indices rendered as bytes — localized resolution regressed.");
    }

    /// <summary>
    ///     The record's display name (the FULL pre-scan, <c>ReadFullName</c>) and its decoded FULL node agree: the
    ///     node reads .STRINGS (NG-LSTRINGS; Skyrim and Fallout 4 FULL are all STRINGS ids) and shows the same text.
    ///     Takes the first 5,000 records in FormID order whose tree holds exactly one FULL node and whose name is not
    ///     empty. Near miss: reading FULL through .DLSTRINGS fails on every record (its ids are STRINGS ids).
    /// </summary>
    [Theory]
    [InlineData("Skyrim", @"Data\Skyrim.esm")]
    [InlineData("Fallout 4", @"Data\Fallout4.esm")]
    public async Task DecodedTreeFull_EqualsTheRecordsDisplayName(string gameFolder, string relativePath)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.SteamGameFile(gameFolder, relativePath);
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage(Path.GetFileName(relativePath)));

        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);

        var checkedRecords = 0;
        var mismatches = new List<string>();
        foreach (var record in result.Records.GenericRecords.OrderBy(record => record.FormId))
        {
            if (checkedRecords == 5000)
            {
                break;
            }

            if (string.IsNullOrEmpty(record.FullName) || record.DecodedTree is not { } tree)
            {
                continue;
            }

            var fulls = new List<DecodedNode>();
            CollectSigned(tree, "FULL", fulls);
            if (fulls.Count != 1)
            {
                continue;
            }

            checkedRecords++;
            var full = fulls[0];
            if (full.StringTable != LStringKind.Strings ||
                !string.Equals(full.Value, record.FullName, StringComparison.Ordinal))
            {
                mismatches.Add(
                    $"{record.RecordType} {record.FormId:X8}: {full.StringTable} '{full.Value}' vs '{record.FullName}'");
            }
        }

        Assert.True(checkedRecords > 1000, $"Expected many named records; got {checkedRecords}.");
        Assert.True(mismatches.Count == 0,
            $"{mismatches.Count} of {checkedRecords} FULL nodes differ from the display name: " +
            string.Join("; ", mismatches.Take(10)));
    }

    private static void CollectSigned(IReadOnlyList<DecodedNode> nodes, string signature, List<DecodedNode> found)
    {
        foreach (var node in nodes)
        {
            if (string.Equals(node.Signature, signature, StringComparison.Ordinal))
            {
                found.Add(node);
            }

            CollectSigned(node.Children, signature, found);
        }
    }

    // A resolved string is real prose (accented chars like é/å and spaces are fine). A raw 4-byte index
    // rendered as text is short, carries a high-bit/control byte, and has no spaces — that's the signature we
    // reject without flagging legitimate non-ASCII names.
    private static bool LooksLikeRawStringIndex(string? s)
    {
        return !string.IsNullOrEmpty(s) && s.Length <= 4 && !s.Contains(' ') && s.Any(c => c < 0x20 || c >= 0x7F);
    }
}