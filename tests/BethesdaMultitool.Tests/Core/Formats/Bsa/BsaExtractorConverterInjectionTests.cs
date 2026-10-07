using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Png;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>
///     Pins the M2.3 inversion of <see cref="BsaExtractor" />'s converter lookup (Phase F P73). DDX and NIF converters
///     come from the <see cref="IFileConverterResolver" /> handed to the enabling methods, never from the dispatch-tier
///     registry, and the registry-backed resolver the CLI and the GUI pass resolves the same format singletons the
///     extractor used to look up itself.
///     <para>
///         Every stored payload here is junk to the real NIF and DDX readers, so each assertion on the fake's marker
///         output discriminates: an extractor that still consulted the registry would parse the junk with the real
///         <see cref="NifFormat" />, fail ("Invalid NIF file") and write the stored bytes, and the fake would record no
///         parse, no conversion and no initialization.
///     </para>
/// </summary>
public sealed class BsaExtractorConverterInjectionTests : IDisposable
{
    private static readonly byte[] ConvertedMarker = "CONVERTED-BY-INJECTED-CONVERTER"u8.ToArray();
    private static readonly byte[] OtherMarker = "CONVERTED-BY-A-LATER-RESOLVER"u8.ToArray();

    private readonly string _root;

    public BsaExtractorConverterInjectionTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bsa-converter-injection-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    private string OutputDir => Path.Combine(_root, "out");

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
    public async Task EnableNifConversion_ConvertsThroughTheInjectedResolver()
    {
        var stored = Payload(0x11, 96);
        var nif = new FakeConvertingFormat(".nif", ConvertedMarker, true);
        var converters = new FakeResolver(nif);
        using var extractor = new BsaExtractor(WriteBsa("inject.bsa", ("meshes\\a.nif", stored)));

        Assert.True(extractor.EnableNifConversion(true, converters, true));
        Assert.True(extractor.NifConversionEnabled);

        var result = await extractor.ExtractFileToDiskAsync(Assert.Single(extractor.Archive.AllFiles), OutputDir);

        Assert.True(result.Success, result.Error);
        Assert.True(result.WasConverted);
        Assert.Equal("NIF BE->LE", result.ConversionType);
        Assert.Equal(Path.Combine(OutputDir, "meshes", "a.nif"), result.OutputPath);
        Assert.Equal(ConvertedMarker, await File.ReadAllBytesAsync(result.OutputPath));
        Assert.Equal(stored, nif.LastParsed);
        Assert.Equal(stored, nif.LastConverted);
        Assert.Equal([true], nif.InitializeCalls);
    }

    [Fact]
    public async Task ResolverWithoutANifConverter_LeavesConversionOffAndWritesTheStoredBytes()
    {
        var stored = Payload(0x21, 64);
        var converters = new FakeResolver();
        using var extractor = new BsaExtractor(WriteBsa("none.bsa", ("meshes\\b.nif", stored)));

        // A registry-backed extractor would answer true here: the registry always has a NIF converter.
        Assert.False(extractor.EnableNifConversion(true, converters));
        Assert.False(extractor.NifConversionEnabled);

        // The resolved null is cached per extension, as a registry miss was: a second call does not ask again.
        Assert.False(extractor.EnableNifConversion(true, converters));
        Assert.Equal(1, converters.ConverterCalls);

        var result = await extractor.ExtractFileToDiskAsync(Assert.Single(extractor.Archive.AllFiles), OutputDir);

        Assert.True(result.Success, result.Error);
        Assert.False(result.WasConverted);
        Assert.Null(result.ConversionType);
        Assert.Equal(stored, await File.ReadAllBytesAsync(result.OutputPath));
    }

    [Fact]
    public async Task LittleEndianNif_IsWrittenUnchangedAndNotCountedAsConverted()
    {
        var stored = Payload(0x31, 80);
        var nif = new FakeConvertingFormat(".nif", ConvertedMarker, false);
        using var extractor = new BsaExtractor(WriteBsa("pc.bsa", ("meshes\\c.nif", stored)));

        Assert.True(extractor.EnableNifConversion(true, new FakeResolver(nif)));
        var result = await extractor.ExtractFileToDiskAsync(Assert.Single(extractor.Archive.AllFiles), OutputDir);

        Assert.True(result.Success, result.Error);
        Assert.False(result.WasConverted);
        Assert.Null(result.ConversionType);
        Assert.Null(result.Error);
        Assert.Equal(stored, await File.ReadAllBytesAsync(result.OutputPath));
        Assert.Equal(stored, nif.LastParsed);
        Assert.Null(nif.LastConverted);
    }

    [Fact]
    public async Task EnableDdxConversion_WritesTheInjectedConvertersOutputAsDds()
    {
        var stored = Payload(0x41, 72);
        var ddx = new FakeConvertingFormat(".ddx", ConvertedMarker, true);
        using var extractor = new BsaExtractor(WriteBsa("ddx.bsa", ("textures\\t.ddx", stored)));

        Assert.True(extractor.EnableDdxConversion(true, new FakeResolver(ddx)));
        Assert.True(extractor.DdxConversionEnabled);

        var result = await extractor.ExtractFileToDiskAsync(Assert.Single(extractor.Archive.AllFiles), OutputDir);

        Assert.True(result.Success, result.Error);
        Assert.True(result.WasConverted);
        Assert.Equal("DDX->DDS", result.ConversionType);
        Assert.Equal(Path.Combine(OutputDir, "textures", "t.dds"), result.OutputPath);
        Assert.Equal(ConvertedMarker, await File.ReadAllBytesAsync(result.OutputPath));
        Assert.Equal(stored, ddx.LastConverted);
        Assert.Equal([false], ddx.InitializeCalls);
    }

    [Fact]
    public async Task TheFirstBoundResolverIsKept_ALaterResolverIsNeverConsulted()
    {
        var stored = Payload(0x51, 48);
        var first = new FakeConvertingFormat(".nif", ConvertedMarker, true);
        var later = new FakeConvertingFormat(".nif", OtherMarker, true);
        var laterResolver = new FakeResolver(later);
        using var extractor = new BsaExtractor(WriteBsa("bind.bsa", ("meshes\\d.nif", stored)));

        Assert.True(extractor.EnableNifConversion(true, new FakeResolver(first)));
        Assert.True(extractor.EnableNifConversion(true, laterResolver, true));

        var result = await extractor.ExtractFileToDiskAsync(Assert.Single(extractor.Archive.AllFiles), OutputDir);

        Assert.Equal(ConvertedMarker, await File.ReadAllBytesAsync(result.OutputPath));
        Assert.Equal(0, laterResolver.ConverterCalls);
        Assert.Equal(0, laterResolver.FormatCalls);
        Assert.Equal([false], first.InitializeCalls);
        Assert.Empty(later.InitializeCalls);
    }

    [Fact]
    public async Task ConvertBeforeAnyEnablingCall_ReportsNoConverter()
    {
        using var extractor = new BsaExtractor(WriteBsa("unbound.bsa", ("meshes\\e.nif", Payload(0x61, 32))));

        // The one contract change of the inversion: without a bound resolver there is nowhere to resolve from.
        // Before it, these two calls fell back to the registry lazily.
        var nif = await extractor.ConvertNifAsync(Payload(0x62, 32));
        var ddx = await extractor.ConvertDdxAsync(Payload(0x63, 32));

        Assert.False(nif.Success);
        Assert.Equal("NIF converter not initialized", nif.Notes);
        Assert.False(ddx.Success);
        Assert.Equal("Converter not initialized", ddx.Notes);
        Assert.False(extractor.NifConversionEnabled);
        Assert.False(extractor.DdxConversionEnabled);
    }

    [Fact]
    public void EnablingWithoutAResolver_IsRejected()
    {
        using var extractor = new BsaExtractor(WriteBsa("null.bsa", ("meshes\\f.nif", Payload(0x71, 16))));

        Assert.Throws<ArgumentNullException>(() => extractor.EnableNifConversion(true, null!));
        Assert.Throws<ArgumentNullException>(() => extractor.EnableDdxConversion(true, null!));
    }

    [Fact]
    public void RegistryResolver_ResolvesTheRegistryFormatSingletons()
    {
        var resolver = FormatRegistry.ConverterResolver;

        var nifConverter = resolver.ResolveConverter(".nif");
        Assert.IsType<NifFormat>(nifConverter);
        Assert.IsType<DdxFormat>(resolver.ResolveConverter(".ddx"));
        Assert.IsType<NifFormat>(resolver.ResolveConverter("NIF"));

        // One object parses and converts a NIF, as the extractor's two registry lookups returned before.
        Assert.Same(nifConverter, resolver.ResolveFormat(".nif"));
        Assert.Same(FormatRegistry.GetByExtension(".nif"), resolver.ResolveFormat(".nif"));

        // A registered format that is not a converter, and an unknown extension.
        Assert.IsType<PngFormat>(resolver.ResolveFormat(".png"));
        Assert.Null(resolver.ResolveConverter(".png"));
        Assert.Null(resolver.ResolveFormat(".not-a-registered-extension"));
        Assert.Null(resolver.ResolveConverter(".not-a-registered-extension"));
    }

    private static byte[] Payload(byte seed, int length)
    {
        var payload = new byte[length];
        for (var i = 0; i < length; i++)
        {
            payload[i] = (byte)(seed + i * 13);
        }

        return payload;
    }

    private string WriteBsa(string fileName, params (string Path, byte[] Data)[] files)
    {
        using var writer = new BsaWriter(false, embedFileNames: false);
        foreach (var (path, data) in files)
        {
            writer.AddFile(path, data);
        }

        var bsaPath = Path.Combine(_root, fileName);
        writer.Write(bsaPath);
        return bsaPath;
    }

    /// <summary>Resolves only the formats it was given, counting every lookup.</summary>
    private sealed class FakeResolver : IFileConverterResolver
    {
        private readonly FakeConvertingFormat[] _formats;

        public FakeResolver(params FakeConvertingFormat[] formats)
        {
            _formats = formats;
        }

        public int FormatCalls { get; private set; }

        public int ConverterCalls { get; private set; }

        public IFileFormat? ResolveFormat(string extension)
        {
            FormatCalls++;
            return Find(extension);
        }

        public IFileConverter? ResolveConverter(string extension)
        {
            ConverterCalls++;
            return Find(extension);
        }

        private FakeConvertingFormat? Find(string extension)
        {
            return _formats.FirstOrDefault(format =>
                string.Equals(format.Extension, extension, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    ///     A format module that is also a converter, as the registry's NIF and DDX modules are. Its parse marks the
    ///     payload convertible or not, and its conversion returns a fixed marker, recording what it was handed.
    /// </summary>
    private sealed class FakeConvertingFormat : FileFormatBase, IFileConverter
    {
        private const string ConvertibleKey = "fake.convertible";

        private readonly bool _convertible;
        private readonly string _extension;
        private readonly byte[] _output;

        public FakeConvertingFormat(string extension, byte[] output, bool convertible)
        {
            _extension = extension;
            _output = output;
            _convertible = convertible;
        }

        public List<bool> InitializeCalls { get; } = [];

        public byte[]? LastParsed { get; private set; }

        public byte[]? LastConverted { get; private set; }

        public override string FormatId => "fake" + _extension;

        public override string DisplayName => "Fake " + _extension;

        public override string Extension => _extension;

        public override FileCategory Category => FileCategory.Model;

        public override string OutputFolder => "fake";

        public override int MinSize => 1;

        public override int MaxSize => int.MaxValue;

        public override IReadOnlyList<FormatSignature> Signatures => [];

        public string TargetExtension => _extension;

        public string TargetFolder => "fake";

        public bool IsInitialized => InitializeCalls.Count > 0;

        public int ConvertedCount { get; private set; }

        public int FailedCount => 0;

        public override ParseResult? Parse(ReadOnlySpan<byte> data, int offset = 0)
        {
            LastParsed = data[offset..].ToArray();
            return new ParseResult { Format = "FAKE", Metadata = { [ConvertibleKey] = _convertible } };
        }

        public bool CanConvert(string signatureId, IReadOnlyDictionary<string, object>? metadata)
        {
            return metadata is not null && metadata.TryGetValue(ConvertibleKey, out var flag) && flag is true;
        }

        public Task<ConversionResult> ConvertAsync(byte[] data, IReadOnlyDictionary<string, object>? metadata = null)
        {
            LastConverted = data;
            ConvertedCount++;
            return Task.FromResult(new ConversionResult { Success = true, OutputData = _output });
        }

        public bool Initialize(bool verbose = false, Dictionary<string, object>? options = null)
        {
            InitializeCalls.Add(verbose);
            return true;
        }
    }
}
