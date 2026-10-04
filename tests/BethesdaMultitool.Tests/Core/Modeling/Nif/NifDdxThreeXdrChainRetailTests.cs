using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using DDXConv;
using DDXConv.Compression;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Every 3XDR entry of the Xbox 360 Final <c>Fallout - Textures.bsa</c> (866: 714 declaring a chain, 152 a single
///     level) through the real DDXConv and the DDX gate, against a digest the independent Python model wrote
///     (<c>Resources/Ddx/xdr-chain-digests-x360-final-textures.tsv</c>: the 2026-09-28 measurement's
///     <c>xdr_layout.py</c> run over the BSA bytes, never this code): the output carries exactly the declared levels,
///     every level's bytes hash to the model's, mip 0 is byte-identical to the earlier mip-0-only decode (the public
///     macro-block untile over the same stream), the counters are clean, the route is the engine chain and the gate
///     passes. The single-level entries are unchanged: one level, equal to that earlier decode.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class NifDdxThreeXdrChainRetailTests
{
    private const string DigestRelativePath =
        @"tests\BethesdaMultitool.Tests\Resources\Ddx\xdr-chain-digests-x360-final-textures.tsv";

    /// <summary>
    ///     The whole population, one entry at a time: the digest lists every 3XDR entry and nothing else, the counts
    ///     are the measurement's (714 + 152; DXT1 154, DXT3 102, DXT5 117, ATI2 493), and each entry passes
    ///     <see cref="CheckEntry" />.
    /// </summary>
    [Fact]
    public void FinalTexturesBsa_EveryThreeXdrEntry_CarriesItsDeclaredChain()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bsaPath = RealAssetPaths.NewVegasBuilds.X360Final2010("Fallout - Textures.bsa");
        Assert.SkipWhen(bsaPath is null, RealAssetPaths.SkipMessage("The Xbox 360 Final Fallout - Textures.bsa"));

        var digests = LoadDigests(Path.Combine(SourceContract.RepoRoot, DigestRelativePath));
        Assert.Equal(866, digests.Count);

        using var extractor = new BsaExtractor(bsaPath!);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var mipped = 0;
        var single = 0;
        var byFormat = new Dictionary<byte, int>();
        foreach (var file in extractor.Archive.AllFiles)
        {
            if (!file.FullPath.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var ddx = extractor.ExtractFile(file);
            if (ddx.Length < NifDdxHeader.Size || !ddx.AsSpan(0, 4).SequenceEqual("3XDR"u8))
            {
                continue;
            }

            var key = file.FullPath.ToLowerInvariant();
            Assert.True(digests.TryGetValue(key, out var digest), $"{file.FullPath} is a 3XDR entry the digest does not list");
            Assert.True(seen.Add(key), $"{file.FullPath} appears twice in the archive");
            CheckEntry(file.FullPath, ddx, digest!);
            if (digest!.Levels > 1)
            {
                mipped++;
            }
            else
            {
                single++;
            }

            byFormat[digest.Format] = byFormat.GetValueOrDefault(digest.Format) + 1;
        }

        Assert.Equal(digests.Count, seen.Count);
        Assert.Equal((714, 152), (mipped, single));
        Assert.Equal((154, 102, 117, 493),
            (byFormat.GetValueOrDefault((byte)0x52), byFormat.GetValueOrDefault((byte)0x53),
                byFormat.GetValueOrDefault((byte)0x54), byFormat.GetValueOrDefault((byte)0x71)));
    }

    /// <summary>
    ///     One entry: the header reads as the digest says (version 4 the engine's way), the relayout declares the
    ///     declared levels, every level hashes to the model's bytes, mip 0 equals the earlier decode, the counters
    ///     are clean with the engine-chain route, nothing is trimmed, Shared's inspection admits the output and the
    ///     gate passes.
    /// </summary>
    private static void CheckEntry(string path, byte[] ddx, DigestRow digest)
    {
        Assert.True(NifDdxHeader.TryRead(ddx, out var header, out var failure), $"{path}: {failure}");
        Assert.NotNull(header);
        Assert.Equal((digest.Format, digest.Width, digest.Height, digest.Levels),
            (header.FormatByte, header.Width, header.Height, header.DeclaredMipCount));
        Assert.Equal(4, header.Version);

        var diagnostics = new DecodeDiagnostics();
        var dds = NifTextureCodec.Instance.RelayoutDdx(ddx, diagnostics);
        var counters = NifDdxCounters.From(diagnostics);
        Assert.True(NifDdsHeader.TryRead(dds, out var output), $"{path}: the relayout is not a readable DDS");
        Assert.NotNull(output);
        Assert.Equal((header.Width, header.Height, header.DeclaredMipCount),
            (output.Width, output.Height, output.Levels));
        Assert.NotNull(output.BlockBytes);

        long position = output.DataOffset;
        for (var level = 0; level < output.Levels; level++)
        {
            var size = NifDdsHeader.LevelBytes(output.Width, output.Height, level, output.BlockBytes.Value);
            var actual = Convert.ToHexStringLower(SHA256.HashData(dds.AsSpan((int)position, (int)size)));
            Assert.True(string.Equals(digest.LevelSha256[level], actual, StringComparison.Ordinal),
                $"{path}: level {level} ({size} bytes) differs from the Python model");
            position += size;
        }

        Assert.Equal((long)dds.Length, position);

        var stream = DecodeStream(ddx);
        Assert.Equal(digest.StreamBytes, stream.Length);
        var mipZero = TextureUtilities.UntileMacroBlocks(stream, header.Width, header.Height,
            TextureUtilities.GetBlockSize(header.FormatByte), true, header.FormatByte);
        Assert.True(dds.AsSpan(output.DataOffset, mipZero.Length).SequenceEqual(mipZero),
            $"{path}: mip 0 differs from the earlier mip-0-only decode");

        Assert.Equal(nameof(DdxXdrRoute.EngineChain), counters.ThreeXdrRoute);
        Assert.Null(counters.ThreeXdrRefusal);
        Assert.True(counters.IsLossless, $"{path}: {counters.ToEvidence()}");
        Assert.Equal((0, 0L, 0L, 0, 0, 0),
            (counters.TruncatedReads, counters.PaddedBytes, counters.DroppedTrailingBytes,
                counters.DroppedTrailingDataBlocks, counters.FullAtlasFallbacks, counters.FilledMipTailBlocks));

        var trim = NifDdsMipTrim.Trim(dds, header.DeclaredMipCount);
        Assert.Same(dds, trim.Bytes);
        var info = NifTextureCodec.Instance.InspectDds(dds, CancellationToken.None);
        // Shared reads dwMipMapCount at 28 as a uint; the header's count is an int (mip-max + 1).
        Assert.Equal((uint)header.DeclaredMipCount, info.DeclaredMipCount);
        var facts = new NifDdxOutputFacts(output.Width, output.Height, trim.Levels, trim.TrimmedLevels,
            trim.UndeclaredNonZeroLevels, true, null);
        var gate = NifDdxGate.Evaluate(header, counters, facts);
        Assert.True(gate.Passed, $"{path}: {gate.Reason}");
    }

    /// <summary>The single XMemCompress stream after the header, through the shipped decoder; it must consume the whole payload.</summary>
    private static byte[] DecodeStream(byte[] ddx)
    {
        using var decompressor = new LzxDecompressor();
        var input = ddx[NifDdxHeader.Size..];
        var inputCount = input.Length;
        var output = new byte[1 << 16];
        var outputCount = output.Length;
        Assert.Equal(0, decompressor.Decompress(input, 0, ref inputCount, output, 0, ref outputCount));
        Assert.Equal(input.Length, inputCount);
        return output[..outputCount];
    }

    /// <summary>
    ///     The digest: one row per entry, tab-separated: the lower-case archive path, the format byte (two hex digits),
    ///     width, height, levels, stream bytes, footprint bytes, then one SHA-256 (hex) per level of the model's
    ///     PC-order bytes. Lines starting with # are provenance.
    /// </summary>
    private static Dictionary<string, DigestRow> LoadDigests(string path)
    {
        Assert.True(File.Exists(path), $"the digest file is missing: {path}");
        var rows = new Dictionary<string, DigestRow>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var fields = line.Split('\t');
            var levels = int.Parse(fields[4], CultureInfo.InvariantCulture);
            Assert.Equal(7 + levels, fields.Length);
            rows.Add(fields[0], new DigestRow(
                byte.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                int.Parse(fields[2], CultureInfo.InvariantCulture),
                int.Parse(fields[3], CultureInfo.InvariantCulture),
                levels,
                int.Parse(fields[5], CultureInfo.InvariantCulture),
                int.Parse(fields[6], CultureInfo.InvariantCulture),
                fields[7..]));
        }

        return rows;
    }

    private sealed record DigestRow(
        byte Format,
        int Width,
        int Height,
        int Levels,
        int StreamBytes,
        int FootprintBytes,
        string[] LevelSha256);
}
