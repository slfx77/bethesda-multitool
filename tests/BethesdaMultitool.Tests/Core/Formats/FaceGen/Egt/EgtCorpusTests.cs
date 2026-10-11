using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egt;

/// <summary>
///     The retail EGT census of Oblivion, Fallout 3 and New Vegas through the strict reader and the production loader,
///     counted by outcome (opt-in with <c>RUN_BUCKET_B=1</c>).
/// </summary>
/// <remarks>
///     <para>
///         Population: every <c>.egt</c> entry in every archive <see cref="BsaDiscovery" /> classifies as meshes beside the
///         installed master (Oblivion 9 archives, Fallout 3 6, New Vegas 11). Measured 2026-10-10 by
///         <c>TestOutput/egt-strict-reader-20261010/scripts/survey_egt.py</c>, an independent Python reader of the same
///         archives: Oblivion 20 files, Fallout 3 36, New Vegas 36, every one inside the base game's meshes archive and
///         every one accepted by the strict profile (0 refused); 32, 64 or 256 texels square, 50 symmetric and 0 asymmetric
///         morphs, basis word 81, reserved bytes zero. The Fallout 3 and New Vegas sets are the same 36 files byte for byte,
///         so their census digests are equal. The same 36 also pass in the New Vegas 1.0 disc, Xbox 360 and
///         PlayStation 3 builds (receipts/egt-strict-survey-other-builds.tsv), which this class does not open.
///     </para>
///     <para>
///         A digest is SHA-256 over <c>"&lt;lower-case path&gt;\t&lt;SHA-256&gt;\n"</c> lines in ordinal path order. Every
///         file must also equal the frozen retired parser (<see cref="LegacyEgtParserOracle" />) bit for bit, scales and
///         planes, which is what makes the switch pixel-neutral on retail data: the texture evaluator is unchanged and now
///         sees exactly the arrays it saw before. Rejects a strict profile that would refuse a retail file (after A11 that
///         fails the actor) and a reader that decodes any retail plane differently.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class EgtCorpusTests
{
    private const string FalloutCensusSha256 = "98F7CFF741C1807AC5D5AE14DD30C2603124D223A9025A6081D911F98204B0A6";
    private const string OblivionCensusSha256 = "B78C1067FC4E5E6B2E03B83540BE954EEE8F72AF3702D586B473E35EE8C7BAAB";

    /// <summary>The texel squares retail ships: bodies, hands and ears 32, eyes 64, heads (and two ears) 256.</summary>
    private static readonly int[] RetailSizes = [32, 64, 256];

    /// <summary>Requires the explicit real-asset opt-in.</summary>
    public EgtCorpusTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>Oblivion: 20 EGTs, all accepted, equal to the retired parser, loaded through the production path.</summary>
    [Fact]
    public void Oblivion_EveryRetailEgtPassesTheStrictReaderUnchanged()
    {
        AssertCensus(RealAssetPaths.Masters.Oblivion(), "Installed Oblivion.esm", 20, OblivionCensusSha256);
    }

    /// <summary>Fallout 3: 36 EGTs, all accepted, equal to the retired parser, loaded through the production path.</summary>
    [Fact]
    public void Fallout3_EveryRetailEgtPassesTheStrictReaderUnchanged()
    {
        AssertCensus(RealAssetPaths.Masters.Fallout3(), "Installed Fallout3.esm", 36, FalloutCensusSha256);
    }

    /// <summary>New Vegas: 36 EGTs, all accepted, equal to the retired parser, loaded through the production path.</summary>
    [Fact]
    public void FalloutNewVegas_EveryRetailEgtPassesTheStrictReaderUnchanged()
    {
        AssertCensus(RealAssetPaths.Masters.FalloutNv(), "Installed FalloutNV.esm", 36, FalloutCensusSha256);
    }

    private static void AssertCensus(string? master, string label, int expectedCount, string expectedDigest)
    {
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(label));
        var archives = BsaDiscovery.Discover(master).MeshesBsaPaths;
        Assert.SkipWhen(archives.Length == 0, RealAssetPaths.SkipMessage($"Meshes archives beside {label}"));
        var token = TestContext.Current.CancellationToken;

        var census = new List<(string Path, string Hash)>();
        var refused = new List<string>();
        foreach (var archive in archives)
        {
            using var extractor = new BsaExtractor(archive);
            foreach (var record in extractor.Archive.AllFiles
                         .Where(static file => file.FullPath.EndsWith(".egt", StringComparison.OrdinalIgnoreCase)))
            {
                var bytes = extractor.ExtractFile(record);
                var path = record.FullPath.ToLowerInvariant();
                try
                {
                    var document = EgtReader.Read(bytes, token);
                    AssertRetailShape(path, document);
                    AssertEqualsTheRetiredParser(path, bytes, document);
                    census.Add((path, document.SourceHash));
                }
                catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
                {
                    refused.Add($"{Path.GetFileName(archive)}::{path}: {exception.Message}");
                }
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{label}: {census.Count} accepted, {refused.Count} refused, over {archives.Length} meshes archive(s)");
        Assert.Empty(refused);
        Assert.Equal(expectedCount, census.Count);
        var lines = new StringBuilder();
        foreach (var (path, hash) in census.OrderBy(static entry => entry.Path, StringComparer.Ordinal))
        {
            lines.Append(path).Append('\t').Append(hash).Append('\n');
        }

        Assert.Equal(expectedDigest, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lines.ToString()))));
        AssertProductionLoaderAgrees(archives, census);
    }

    /// <summary>The shape every retail EGT shares; a file outside it is a new population to look at, not noise.</summary>
    private static void AssertRetailShape(string path, EgtDocument document)
    {
        Assert.True(document.Rows == document.Cols, $"{path}: {document.Cols} x {document.Rows} texels");
        Assert.Contains(document.Rows, RetailSizes);
        Assert.Equal(50, document.SymmetricMorphs.Length);
        Assert.Empty(document.AsymmetricMorphs);
        Assert.Equal(81u, document.BasisKey);
        Assert.Equal(new byte[36], document.Reserved.ToArray());
    }

    /// <summary>Scales and planes equal the frozen retired parser's, bit for bit.</summary>
    private static void AssertEqualsTheRetiredParser(string path, byte[] bytes, EgtDocument document)
    {
        var legacy = Assert.IsType<LegacyEgtParserOracle.Document>(LegacyEgtParserOracle.Parse(bytes));
        Assert.Equal(legacy.Rows, document.Rows);
        Assert.Equal(legacy.Cols, document.Cols);
        Assert.Equal(legacy.SymmetricMorphs.Length, document.SymmetricMorphs.Length);
        for (var index = 0; index < legacy.SymmetricMorphs.Length; index++)
        {
            var expected = legacy.SymmetricMorphs[index];
            var actual = document.SymmetricMorphs[index];
            Assert.True(BitConverter.SingleToUInt32Bits(expected.Scale) == BitConverter.SingleToUInt32Bits(actual.Scale) &&
                        expected.DeltaR.AsSpan().SequenceEqual(actual.DeltaR) &&
                        expected.DeltaG.AsSpan().SequenceEqual(actual.DeltaG) &&
                        expected.DeltaB.AsSpan().SequenceEqual(actual.DeltaB),
                $"{path}: morph {index} differs from the retired parser.");
        }
    }

    /// <summary>
    ///     Every census path through <see cref="NpcMeshHelpers.LoadAndCacheEgt" /> over the discovered archive set loads
    ///     the same file (same hash) with an <c>archive::path</c> locator.
    /// </summary>
    private static void AssertProductionLoaderAgrees(string[] archives, List<(string Path, string Hash)> census)
    {
        using var meshes = MeshArchiveSet.Open(archives[0], archives.Length > 1 ? archives[1..] : null);
        var cache = new Dictionary<string, EgtRenderSource>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, hash) in census)
        {
            var document = Assert.IsType<EgtDocument>(NpcMeshHelpers.LoadAndCacheEgt(path, meshes, cache));
            Assert.Equal(hash, document.SourceHash);
            Assert.Equal(EgtRenderSourceStatus.Loaded, cache[path].Status);
            Assert.EndsWith("::" + path, cache[path].SourceLocator, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(census.Count, cache.Count);
    }
}
