using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>
///     The production NIF wiring of the BSA extractor, run by the default suite on synthetic bytes (Phase F P73): the
///     CLI's and the GUI's <c>EnableNifConversion(true, FormatRegistry.ConverterResolver)</c>, the registry's real
///     <see cref="NifFormat" /> parse deciding whether a file needs converting, and <see cref="NifConverter" /> doing
///     the conversion. The input is the hand-built big-endian FNV mesh <see cref="BigEndianNifBuilder" /> writes,
///     stored in a <see cref="BsaWriter" /> archive. <see cref="BsaExtractorRetailNifConversionTests" /> repeats both
///     cases on a retail July 2010 mesh behind <c>RUN_BUCKET_B</c>.
///     <para>
///         The oracle is <see cref="NifConverter.Convert(byte[])" /> run directly on the stored bytes, and the
///         conversion is checked to change them, so an identity pass, a skipped conversion or a write of the stored
///         bytes all fail.
///         Each case first pins the registry module's own reading of its input (big-endian, then little-endian), and
///         each requires the extract result's <c>Error</c> to be null: the extractor's conversion-failure fallback also
///         reports success, leaves the file unconverted and writes the stored bytes, so without that check a failed
///         parse of the little-endian file would pass for the pass-through branch.
///     </para>
///     <para>
///         The fakes in <see cref="BsaExtractorConverterInjectionTests" /> pin the resolver contract with junk
///         payloads; this class pins what production resolves through it, with payloads the real readers accept.
///     </para>
/// </summary>
public sealed class BsaExtractorSyntheticNifConversionTests : IDisposable
{
    private const string EntryPath = "meshes\\synthetic\\synthshape.nif";

    private readonly string _root = Directory.CreateTempSubdirectory("bsa-synthetic-nif-conversion-").FullName;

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
    public async Task BigEndianNif_ConvertsThroughTheRegistryResolverExactlyAsTheConverterDoes()
    {
        var stored = BigEndianNifBuilder.Build();
        Assert.True(ReadsAsBigEndian(stored), "The registry NIF module does not read the fixture as big-endian.");
        var direct = NifConverter.Convert(stored);
        Assert.True(direct.Success, direct.ErrorMessage);
        var expected = Assert.IsType<byte[]>(direct.OutputData);
        Assert.NotEqual(stored, expected);

        using var extractor = new BsaExtractor(WriteBsa("xbox-meshes.bsa", stored));
        Assert.True(extractor.EnableNifConversion(true, FormatRegistry.ConverterResolver));
        Assert.True(extractor.NifConversionEnabled);
        var output = Path.Combine(_root, "converted");
        var result = await extractor.ExtractFileToDiskAsync(Assert.Single(extractor.Archive.AllFiles), output);

        Assert.True(result.Success, result.Error);
        Assert.Null(result.Error);
        Assert.True(result.WasConverted);
        Assert.Equal("NIF BE->LE", result.ConversionType);
        Assert.Equal(Path.Combine(output, "meshes", "synthetic", "synthshape.nif"), result.OutputPath);
        Assert.Equal(expected, await File.ReadAllBytesAsync(result.OutputPath));
    }

    [Fact]
    public async Task LittleEndianNif_PassesThroughTheRegistryResolverUnchanged()
    {
        var converted = NifConverter.Convert(BigEndianNifBuilder.Build());
        Assert.True(converted.Success, converted.ErrorMessage);
        var littleEndian = Assert.IsType<byte[]>(converted.OutputData);

        // The real parse must accept the converted file and read it as little-endian. A failed parse would send the
        // extractor down its fallback, which writes these same bytes; Error below is what tells the two apart.
        Assert.False(ReadsAsBigEndian(littleEndian));

        using var extractor = new BsaExtractor(WriteBsa("pc-meshes.bsa", littleEndian));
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

    private string WriteBsa(string fileName, byte[] nif)
    {
        var bsaPath = Path.Combine(_root, fileName);
        using var writer = new BsaWriter(false, embedFileNames: false);
        writer.AddFile(EntryPath, nif);
        writer.Write(bsaPath);
        return bsaPath;
    }
}
