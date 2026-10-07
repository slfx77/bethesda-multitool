using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>
///     Retail extra for the P73 wiring, beside the default-suite
///     <see cref="BsaExtractorSyntheticNifConversionTests" />: an Xbox 360 NIF extracted from the July 2010
///     prototype's meshes archive with conversion enabled through <see cref="FormatRegistry.ConverterResolver" /> must
///     come out exactly as <see cref="NifConverter" /> converts the stored bytes, and the converted, little-endian
///     file must pass through unchanged and uncounted.
///     <para>
///         The oracle is the converter run directly on the stored bytes, not the extractor. An extractor that resolved
///         the wrong module, skipped the conversion or wrote the stored bytes differs from it; the conversion is also
///         checked to change the bytes at all, so an identity pass could not satisfy it. Each case first pins the
///         registry NIF module's own reading of its input (big-endian, then little-endian), and each requires
///         <see cref="BsaExtractResult.Error" /> to be null: the extractor's conversion-failure fallback also reports
///         success, leaves the file unconverted and writes the stored bytes, so without that check a failed parse of
///         the little-endian file would pass for the pass-through branch.
///     </para>
///     <para>
///         The archive is the one fixture; the entry is pinned to the path a read-only probe of that archive's
///         directory found, its only <c>tincan01.nif</c>. When the archive is present a missing entry fails rather
///         than skips, because a reader that listed nothing would otherwise turn both cases into skips.
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class BsaExtractorRetailNifConversionTests : IDisposable
{
    private const string EntryPath = "meshes\\clutter\\junk\\tincan01.nif";

    private readonly string _root;

    /// <summary>Runs the Bucket-B guard before creating the scratch directory: a skipped run writes nothing.</summary>
    public BsaExtractorRetailNifConversionTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        _root = Directory.CreateTempSubdirectory("bsa-retail-nif-conversion-").FullName;
    }

    /// <summary>Deletes the scratch directory.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; a leaked temp directory is harmless.
        }
    }

    [Fact]
    public async Task JulyPrototypeNif_ConvertsThroughTheRegistryResolverExactlyAsTheConverterDoes()
    {
        using var extractor = OpenJulyMeshes(out var entry);
        var stored = extractor.ExtractFile(entry);
        Assert.True(ReadsAsBigEndian(stored), $"The registry NIF module does not read {entry.FullPath} as big-endian.");
        var direct = NifConverter.Convert(stored);
        Assert.True(direct.Success, $"Direct conversion of {entry.FullPath} failed: {direct.ErrorMessage}");
        var expected = Assert.IsType<byte[]>(direct.OutputData);
        Assert.NotEqual(stored, expected);

        Assert.True(extractor.EnableNifConversion(true, FormatRegistry.ConverterResolver));
        var result = await extractor.ExtractFileToDiskAsync(entry, Path.Combine(_root, "converted"));

        Assert.True(result.Success, result.Error);
        Assert.Null(result.Error);
        Assert.True(result.WasConverted);
        Assert.Equal("NIF BE->LE", result.ConversionType);
        Assert.Equal(expected, await File.ReadAllBytesAsync(result.OutputPath));
    }

    [Fact]
    public async Task LittleEndianNif_PassesThroughTheRegistryResolverUnchanged()
    {
        byte[] littleEndian;
        using (var julyMeshes = OpenJulyMeshes(out var entry))
        {
            var converted = NifConverter.Convert(julyMeshes.ExtractFile(entry));
            Assert.True(converted.Success, $"Direct conversion of {entry.FullPath} failed: {converted.ErrorMessage}");
            littleEndian = Assert.IsType<byte[]>(converted.OutputData);
        }

        // The real parse must accept the converted file and read it as little-endian. A failed parse would send the
        // extractor down its fallback, which writes these same bytes; Error below is what tells the two apart.
        Assert.False(ReadsAsBigEndian(littleEndian));

        var pcArchive = Path.Combine(_root, "pc-meshes.bsa");
        using (var writer = new BsaWriter(false, embedFileNames: false))
        {
            writer.AddFile(EntryPath, littleEndian);
            writer.Write(pcArchive);
        }

        using var extractor = new BsaExtractor(pcArchive);
        Assert.True(extractor.EnableNifConversion(true, FormatRegistry.ConverterResolver));
        var result = await extractor.ExtractFileToDiskAsync(
            Assert.Single(extractor.Archive.AllFiles), Path.Combine(_root, "passthrough"));

        Assert.True(result.Success, result.Error);
        Assert.Null(result.Error);
        Assert.False(result.WasConverted);
        Assert.Null(result.ConversionType);
        Assert.Equal(littleEndian, await File.ReadAllBytesAsync(result.OutputPath));
    }

    /// <summary>The registry NIF module's own endianness verdict; it must parse the file to give one.</summary>
    private static bool ReadsAsBigEndian(byte[] nif)
    {
        var format = Assert.IsType<NifFormat>(FormatRegistry.ConverterResolver.ResolveFormat(".nif"));
        var parsed = Assert.IsType<ParseResult>(format.Parse(nif));
        return Assert.IsType<bool>(parsed.Metadata["bigEndian"]);
    }

    private static BsaExtractor OpenJulyMeshes(out BsaFileRecord entry)
    {
        var bsaPath = RealAssetPaths.NewVegasBuilds.X360July2010("Fallout - Meshes.bsa");
        Assert.SkipWhen(bsaPath is null, RealAssetPaths.SkipMessage("The July 2010 Xbox 360 prototype meshes archive"));

        var extractor = new BsaExtractor(bsaPath!);
        var found = extractor.Archive.Folders
            .SelectMany(folder => folder.Files)
            .FirstOrDefault(file => string.Equals(file.FullPath, EntryPath, StringComparison.OrdinalIgnoreCase));
        if (found is null)
        {
            extractor.Dispose();
        }

        Assert.True(found is not null, $"{bsaPath} is present but lists no `{EntryPath}`.");
        entry = found!;
        return extractor;
    }
}
