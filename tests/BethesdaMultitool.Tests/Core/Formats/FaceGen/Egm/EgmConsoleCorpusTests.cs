using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;

/// <summary>
///     The console New Vegas EGM corpus against its PC counterparts through <see cref="BsaExtractor" /> and
///     <see cref="EgmReader" />: the PlayStation 3 stores all 275 big-endian in a separate FaceGen archive, the Xbox 360
///     stores the PC files themselves, and every one decodes to the PC values.
/// </summary>
/// <remarks>
///     <para>
///         Every expected value was produced on 2026-10-13 by <c>TestOutput/console-egm-20261013/scripts/</c>
///         (<c>expectations.py</c> and <c>verify_egm.py</c>), which read the archives with their own BSA reader and decode
///         the EGMs without BMT code. In each build: 275 EGMs, all on basis key 2001060901 with 50 symmetric and 30
///         asymmetric modes, 22,000 modes and 39,634,800 packed components. The PC 2022, PC 2010 disc and Xbox 360 files
///         are byte-identical, so their source census is <c>EgmCorpusTests</c>' census. The PlayStation 3 files, all in
///         <c>FALLOUT - FACEGEN.BSA</c> (stored uncompressed), are each exactly the PC file with every u32, float32 and
///         int16 byte-swapped and the magic and the 40 reserved bytes (zero in every file) as stored: 275 of 275 rebuild
///         the PC bytes. The PlayStation 3 meshes archive holds no EGM, and its 36 EGT and 49 TRI are the PC files byte
///         for byte, little-endian.
///     </para>
///     <para>
///         Controls the same scripts scored against the PlayStation 3 files, all failing: the little-endian framing (0 of
///         275 frame the file), a big-endian header over a little-endian body (0 of 22,000 modes equal; 207,982 of
///         39,634,800 components equal by coincidence, byte-palindromic values), big-endian scales over little-endian
///         components (0 modes) and the reverse (0 scales), and a body swapped as u32 words (0 modes). The big-endian
///         framing of every PC and Xbox 360 file fails too (0 of 825), so content alone decides the order.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class EgmConsoleCorpusTests
{
    private const uint FalloutNewVegasBasis = 2001060901;
    private const int CensusCount = 275;
    private const int ModeCount = 22_000;
    private const long ComponentCount = 39_634_800;
    private const string Ps3FaceGenArchive = "FALLOUT - FACEGEN.BSA";
    private const string Ps3MeshesArchive = "FALLOUT - MESHES.BSA";
    private const string PcMeshesArchive = "Fallout - Meshes.bsa";

    /// <summary>SHA-256 over lines "path, SHA-256" (tab separated) of the PC and Xbox 360 EGMs; EgmCorpusTests' census.</summary>
    private const string LittleEndianSourceCensus = "24DE4FFA8EC7180768A6F67AF472457A32049A1A5543A2F6CF90244D8AB3D224";

    /// <summary>The same lines over the PlayStation 3 EGMs.</summary>
    private const string Ps3SourceCensus = "4769E56E5166F433F9FDE6C8FA6FF98A21E06E2C1ED48E8B87C8531661D10307";

    /// <summary>
    ///     SHA-256 over lines "path, vertices, symmetric modes, asymmetric modes, basis key, reserved hex, mode payload
    ///     hash" (tab separated), the same in every build. The payload hash covers every mode's scale and packed components
    ///     written little-endian in source order.
    /// </summary>
    private const string DecodedCensus = "4AEFD7E18E27AFEF4A0788233CCCFED12EEF096314B7CA24E2C0E6DFDC337C1A";

    /// <summary>SHA-256 over lines "path, SHA-256" of the 36 EGT and 49 TRI in each meshes archive, the same in every build.</summary>
    private const string EgtTriCensus = "81E096D1898BA4C7A96E332E7E520817302DD692E2F399971B711F094A0AF9F0";
    private const int EgtTriCount = 85;

    /// <summary>Requires the explicit real-asset opt-in.</summary>
    public EgmConsoleCorpusTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     The PlayStation 3 FaceGen archive holds only EGMs, 275 of them, every one read big-endian, and they reproduce the
    ///     independent source and decoded censuses. Rejects a reader that refuses them, reads any little-endian, or decodes
    ///     any field differently from the PC file.
    /// </summary>
    [Fact]
    public void PlayStation3FaceGenArchiveHoldsEveryEgmBigEndian()
    {
        using var extractor = new BsaExtractor(RequirePs3(Ps3FaceGenArchive));
        Assert.All(extractor.Archive.AllFiles,
            static file => Assert.EndsWith(".egm", file.FullPath, StringComparison.OrdinalIgnoreCase));
        var census = Census(extractor, expectBigEndian: true);
        Assert.Equal(CensusCount, census.Count);
        Assert.Equal(ModeCount, census.Modes);
        Assert.Equal(ComponentCount, census.Components);
        Assert.Equal(Ps3SourceCensus, census.Source);
        Assert.Equal(DecodedCensus, census.Decoded);
    }

    /// <summary>
    ///     The Xbox 360 meshes archive holds the PC EGM files themselves, little-endian, with the same decoded census.
    ///     Rejects a reader that treats a console archive's EGMs as big-endian.
    /// </summary>
    [Fact]
    public void Xbox360EgmsAreThePcFilesLittleEndian()
    {
        var archive = RealAssetPaths.NewVegasBuilds.X360Final2010(PcMeshesArchive);
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage("The Xbox 360 New Vegas " + PcMeshesArchive));
        using var extractor = new BsaExtractor(archive);
        var census = Census(extractor, expectBigEndian: false);
        Assert.Equal(CensusCount, census.Count);
        Assert.Equal(ModeCount, census.Modes);
        Assert.Equal(ComponentCount, census.Components);
        Assert.Equal(LittleEndianSourceCensus, census.Source);
        Assert.Equal(DecodedCensus, census.Decoded);
    }

    /// <summary>
    ///     The PC meshes archive reproduces the same two censuses, so the decoded census pinned for the consoles is the PC
    ///     decode. Rejects a decoded-census format that differs from the independent script's.
    /// </summary>
    [Fact]
    public void PcEgmsReproduceTheDecodedCensus()
    {
        using var extractor = new BsaExtractor(RequirePc());
        var census = Census(extractor, expectBigEndian: false);
        Assert.Equal(CensusCount, census.Count);
        Assert.Equal(LittleEndianSourceCensus, census.Source);
        Assert.Equal(DecodedCensus, census.Decoded);
    }

    /// <summary>
    ///     Every PlayStation 3 EGM decodes, field for field, to its PC counterpart at the same path: counts, basis key,
    ///     reserved bytes, every scale's bits and every packed component; only the encoded bytes differ. Rejects a reader
    ///     that swaps only the header, only the scales or only the components.
    /// </summary>
    [Fact]
    public void EveryPlayStation3EgmMatchesItsPcCounterpartBitForBit()
    {
        var token = TestContext.Current.CancellationToken;
        using var console = new BsaExtractor(RequirePs3(Ps3FaceGenArchive));
        using var pc = new BsaExtractor(RequirePc());
        var files = 0;
        var equalModes = 0;
        var components = 0L;
        string? firstMismatch = null;
        foreach (var record in EgmRecords(console))
        {
            var big = EgmReader.Read(console.ExtractFile(record), token);
            var counterpart = Assert.IsType<BsaFileRecord>(pc.Archive.FindFile(record.FullPath));
            var little = EgmReader.Read(pc.ExtractFile(counterpart), token);
            Assert.True(big.IsBigEndian, record.FullPath);
            Assert.False(little.IsBigEndian, counterpart.FullPath);
            Assert.Equal(little.VertexCount, big.VertexCount);
            Assert.Equal(little.BasisKey, big.BasisKey);
            Assert.Equal(little.Reserved.ToArray(), big.Reserved.ToArray());
            Assert.Equal(little.EncodedSize, big.EncodedSize);
            Assert.NotEqual(little.SourceHash, big.SourceHash);
            Assert.Equal(little.SymmetricModes.Count, big.SymmetricModes.Count);
            Assert.Equal(little.AsymmetricModes.Count, big.AsymmetricModes.Count);
            foreach (var (expected, actual) in little.SymmetricModes.Concat(little.AsymmetricModes)
                         .Zip(big.SymmetricModes.Concat(big.AsymmetricModes)))
            {
                components += actual.PackedDeltas.Length;
                if (BitConverter.SingleToUInt32Bits(expected.Scale) == BitConverter.SingleToUInt32Bits(actual.Scale) &&
                    expected.PackedDeltas.Span.SequenceEqual(actual.PackedDeltas.Span))
                {
                    equalModes++;
                }
                else
                {
                    firstMismatch ??= record.FullPath;
                }
            }

            files++;
        }

        Assert.Null(firstMismatch);
        Assert.Equal(CensusCount, files);
        Assert.Equal(ModeCount, equalModes);
        Assert.Equal(ComponentCount, components);
    }

    /// <summary>
    ///     The PlayStation 3 meshes archive holds no EGM, and its EGT and TRI files are the PC files byte for byte: the
    ///     byte swap is the EGM's alone. Rejects a census that expects the console EGT or TRI to be swapped too.
    /// </summary>
    [Fact]
    public void PlayStation3MeshesArchiveHoldsNoEgmAndThePcEgtAndTriFiles()
    {
        using var console = new BsaExtractor(RequirePs3(Ps3MeshesArchive));
        Assert.DoesNotContain(console.Archive.AllFiles,
            static file => file.FullPath.EndsWith(".egm", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((EgtTriCount, EgtTriCensus), EgtTriSourceCensus(console));
        using var pc = new BsaExtractor(RequirePc());
        Assert.Equal((EgtTriCount, EgtTriCensus), EgtTriSourceCensus(pc));
    }

    /// <summary>Resolves one archive of the staged PlayStation 3 build, or skips.</summary>
    /// <param name="archive">The archive's file name as the disc stores it.</param>
    /// <returns>The archive path.</returns>
    private static string RequirePs3(string archive)
    {
        var path = RealAssetPaths.NewVegasBuilds.Ps3Final2010(archive);
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("The PlayStation 3 New Vegas " + archive));
        return path;
    }

    /// <summary>Resolves the staged 2022 PC meshes archive the expectations were measured on, or skips.</summary>
    /// <returns>The archive path.</returns>
    private static string RequirePc()
    {
        var path = RealAssetPaths.NewVegasBuilds.Steam2022(PcMeshesArchive);
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("The 2022 PC New Vegas " + PcMeshesArchive));
        return path;
    }

    /// <summary>The archive's EGM records ordered by lower-case path, as the independent script orders its lines.</summary>
    /// <param name="extractor">The open archive.</param>
    /// <returns>The ordered records.</returns>
    private static BsaFileRecord[] EgmRecords(BsaExtractor extractor)
    {
        return extractor.Archive.AllFiles
            .Where(static file => file.FullPath.EndsWith(".egm", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static file => file.FullPath.ToLowerInvariant(), StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Reads every EGM in the archive and builds both censuses, checking each document's byte order and shape.</summary>
    /// <param name="extractor">The open archive.</param>
    /// <param name="expectBigEndian">The byte order every EGM in this archive must report.</param>
    /// <returns>The counts and the two census hashes.</returns>
    private static CensusResult Census(BsaExtractor extractor, bool expectBigEndian)
    {
        var source = new StringBuilder();
        var decoded = new StringBuilder();
        var count = 0;
        var modes = 0;
        var components = 0L;
        string? wrongOrder = null;
        foreach (var record in EgmRecords(extractor))
        {
            var path = record.FullPath.ToLowerInvariant();
            var document = EgmReader.Read(extractor.ExtractFile(record), TestContext.Current.CancellationToken);
            if (document.IsBigEndian != expectBigEndian)
            {
                wrongOrder ??= path;
            }

            Assert.Equal(FalloutNewVegasBasis, document.BasisKey);
            Assert.Equal(50, document.SymmetricModes.Count);
            Assert.Equal(30, document.AsymmetricModes.Count);
            source.Append(path).Append('\t').Append(document.SourceHash).Append('\n');
            decoded.Append(path).Append('\t')
                .Append(document.VertexCount.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(document.SymmetricModes.Count.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(document.AsymmetricModes.Count.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(document.BasisKey.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(Convert.ToHexString(document.Reserved.Span)).Append('\t')
                .Append(ModePayloadHash(document)).Append('\n');
            count++;
            modes += document.SymmetricModes.Count + document.AsymmetricModes.Count;
            components += (long)(document.SymmetricModes.Count + document.AsymmetricModes.Count) * document.VertexCount * 3;
        }

        Assert.Null(wrongOrder);
        return new CensusResult(count, modes, components, Hash(source), Hash(decoded));
    }

    /// <summary>The count and SHA-256 of lines "path, SHA-256" over the archive's EGT and TRI files in lower-case path order.</summary>
    /// <param name="extractor">The open archive.</param>
    /// <returns>The file count and the census hash.</returns>
    private static (int Count, string Hash) EgtTriSourceCensus(BsaExtractor extractor)
    {
        var lines = new StringBuilder();
        var count = 0;
        foreach (var record in extractor.Archive.AllFiles
                     .Where(static file => file.FullPath.EndsWith(".egt", StringComparison.OrdinalIgnoreCase) ||
                                           file.FullPath.EndsWith(".tri", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(static file => file.FullPath.ToLowerInvariant(), StringComparer.Ordinal))
        {
            lines.Append(record.FullPath.ToLowerInvariant()).Append('\t')
                .Append(Convert.ToHexString(SHA256.HashData(extractor.ExtractFile(record)))).Append('\n');
            count++;
        }

        return (count, Hash(lines));
    }

    /// <summary>SHA-256 of every mode's float32 scale and packed int16 XYZ values, little-endian, in source order.</summary>
    /// <param name="document">The decoded document, in either source byte order.</param>
    /// <returns>The uppercase hex digest.</returns>
    private static string ModePayloadHash(EgmDocument document)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> scale = stackalloc byte[4];
        foreach (var mode in document.SymmetricModes.Concat(document.AsymmetricModes))
        {
            BinaryPrimitives.WriteSingleLittleEndian(scale, mode.Scale);
            hash.AppendData(scale);
            var packed = mode.PackedDeltas.Span;
            var bytes = new byte[packed.Length * 2];
            for (var index = 0; index < packed.Length; index++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index * 2), packed[index]);
            }

            hash.AppendData(bytes);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Uppercase SHA-256 of the builder's UTF-8 text.</summary>
    /// <param name="lines">The census lines.</param>
    /// <returns>The uppercase hex digest.</returns>
    private static string Hash(StringBuilder lines)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lines.ToString())));
    }

    /// <summary>One archive's EGM counts and census hashes.</summary>
    /// <param name="Count">The number of EGM files.</param>
    /// <param name="Modes">Symmetric plus asymmetric modes over every file.</param>
    /// <param name="Components">Packed int16 components over every mode.</param>
    /// <param name="Source">SHA-256 of the source census lines.</param>
    /// <param name="Decoded">SHA-256 of the decoded census lines.</param>
    private sealed record CensusResult(int Count, int Modes, long Components, string Source, string Decoded);
}
