using System.Buffers.Binary;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Nif;
using DDXConv;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Media.Images;
using Slfx77.Multitool.Media.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTextureSourceTests;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Independent source words, metadata, memory admission and target-selection controls for the thin adapter.</summary>
public sealed class NifHalfTextureFallbackTests
{
    private const string TexturePath = "textures/half.dds";

    /// <summary>The real reader preserves source identity and each raw alpha declaration while retaining exact finite words.</summary>
    /// <param name="alpha">Original defined DX10 alpha metadata, independently interpreted by the assertion.</param>
    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(3u)]
    public void OriginalAndFiniteHalfWordsSurviveTheRead(uint alpha)
    {
        var bytes = Fixture(alpha);
        var original = bytes.ToArray();
        var document = ReadTextures(PerPixel(0, TexturePath), (TexturePath, bytes)).Document;
        var source = Assert.Single(document.Images).Source!;
        var standard = Assert.IsType<SceneStandardImagePayload>(source.StandardPayload);
        Assert.Equal(original, source.Original!.CopyContent());
        Assert.Equal(original, bytes);
        Assert.Equal("DXGI", source.Descriptor.PixelFormatNamespace);
        Assert.Equal("10", source.Descriptor.PixelFormatCode);
        Assert.Equal("none", source.Descriptor.Compression);
        Assert.Equal(1, source.Descriptor.ArrayLayers);
        Assert.Null(standard.Descriptor.Compression);
        Assert.Null(standard.Descriptor.ArrayLayers);
        Assert.Equal(SceneAlphaMeaning.Unknown, source.Descriptor.AlphaMeaning);
        Assert.Equal(SceneColorSpace.Unknown, source.Descriptor.ColorSpace);
        Assert.Equal(SceneColorSpace.Unknown, standard.Descriptor.ColorSpace);
        Assert.Equal(SceneValueProvenance.Unknown, standard.Descriptor.ColorSpaceProvenance);
        Assert.Equal(alpha switch { 1 => SceneAlphaMeaning.Straight, 2 => SceneAlphaMeaning.Premultiplied,
            3 => SceneAlphaMeaning.Opaque, _ => SceneAlphaMeaning.Unknown }, standard.Descriptor.AlphaMeaning);
        Assert.Equal("OpenEXR", standard.Descriptor.PixelFormatNamespace);
        Assert.Equal("HALF", standard.Descriptor.PixelFormatCode);
        Assert.Equal(SceneTextureMipPresence.Unknown, source.Descriptor.MipLevels[0].Presence);
        Assert.Equal(SceneTextureMipPresence.Authored, standard.Descriptor.MipLevels[0].Presence);
        Assert.Equal(TexturePath, source.Location!.AssetReference!.Path);
        Assert.Equal(SceneImageOrigin.SourceReference, source.Origin);
        Assert.Empty(source.DisplayTransforms);
        Assert.Null(source.Derivation);
        Assert.Equal("53832299fb90e24811cd4df701049e66b9ffe68cf7548e22813434881cdcb317", standard.Payload.Sha256);
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifModelTextureSource.HalfFallbackDiagnostic);
        using var facts = JsonDocument.Parse(Assert.Single(document.NativeStates,
            row => row.Kind == NifModelTextureSource.TextureKind).PayloadJson);
        var fallback = facts.RootElement.GetProperty("dds").GetProperty("halfFallback");
        Assert.Equal("finite-half-standard-payload", fallback.GetProperty("status").GetString());
        Assert.Equal(standard.Payload.Sha256, fallback.GetProperty("outputSha256").GetString());
        Assert.Equal(427, fallback.GetProperty("outputBytes").GetInt32());
        Assert.False(fallback.GetProperty("nativePixelsQualified").GetBoolean());
        AssertWords(standard.Payload.Content, LiteralWords());
        bytes.AsSpan().Clear();
        Assert.Equal(original, source.Original.CopyContent());
        AssertWords(standard.Payload.Content, LiteralWords());
    }

    /// <summary>Inspection and preview do not invoke the new encoder; conversion invokes it exactly once.</summary>
    /// <param name="purpose">Actual reader purpose, with no target-specific or test feature flag.</param>
    /// <param name="calls">Independent expected call count.</param>
    [Theory]
    [InlineData(ModelReadPurpose.Inspection, 0)]
    [InlineData(ModelReadPurpose.Preview, 0)]
    [InlineData(ModelReadPurpose.Conversion, 1)]
    public void EncodingRemainsConversionOnly(ModelReadPurpose purpose, int calls)
    {
        var codec = new CountingCodec();
        var source = ReadTextures(PerPixel(0, TexturePath), purpose, codec, (TexturePath, Fixture())).Document.Images[0].Source!;
        Assert.Equal(calls, codec.Encodes);
        Assert.Equal(calls == 1, source.StandardPayload is not null);
        Assert.Equal(Fixture(), source.Original!.CopyContent());
    }

    /// <summary>Admission includes current original duplication and both encoded copies, while retention accounts only the final copy.</summary>
    /// <param name="budget">Two original buffers of 212 and two EXR buffers of 427 require 1278 bytes at the adapter peak.</param>
    /// <param name="accepted">Whether that exact independently computed peak fits.</param>
    [Theory]
    [InlineData(1278L, true)]
    [InlineData(1277L, false)]
    public async Task AggregatePeakPrecedesEncodingAndOwnedPayloadOutlivesCache(long budget, bool accepted)
    {
        var bytes = Fixture();
        var codec = new CountingCodec();
        var cache = new NifModelReadCache(budget);
        var companions = Companions((TexturePath, bytes));
        SceneImageSource source;
        try
        {
            source = ReadWith(PerPixel(0, TexturePath), companions.ResolveAsync, codec: codec, cache: cache).Document.Images[0].Source!;
            Assert.Equal(accepted ? 1 : 0, codec.Encodes);
            Assert.Equal(accepted ? 639 : 212, cache.AccountedBytes);
        }
        finally
        {
            await companions.DisposeAsync();
            await cache.DisposeAsync();
        }
        Assert.Equal(0, cache.AccountedBytes);
        Assert.Equal(bytes, source.Original!.CopyContent());
        Assert.Equal(accepted, source.StandardPayload is not null);
        if (accepted) AssertWords(source.StandardPayload!.Payload.Content, LiteralWords());
    }

    /// <summary>Metadata must independently agree with the source; no incompatible declaration reaches encoding.</summary>
    /// <param name="change">One same-payload descriptor corruption or unqualified interpretation.</param>
    [Theory]
    [InlineData("width")]
    [InlineData("height")]
    [InlineData("array")]
    [InlineData("cube")]
    [InlineData("channels")]
    [InlineData("bits")]
    [InlineData("compression")]
    [InlineData("compression-null")]
    [InlineData("compression-padding")]
    [InlineData("compression-case")]
    [InlineData("format")]
    [InlineData("layout")]
    [InlineData("srgb")]
    [InlineData("alpha")]
    [InlineData("mips")]
    public void ContradictoryDescriptorCannotCreateFallback(string change)
    {
        var bytes = Fixture();
        var cache = new NifModelReadCache(4096);
        Assert.True(cache.TryAccount(bytes.Length));
        var codec = new CountingCodec();
        Assert.Null(NifHalfTextureFallback.TryCreate(bytes, Descriptor(change), cache, codec,
            TestContext.Current.CancellationToken, out var reason));
        Assert.NotEmpty(reason);
        Assert.Equal(0, codec.Encodes);
        Assert.Equal(212, cache.AccountedBytes);
    }

    /// <summary>Original unsupported shapes, nonfinite words and ambiguous legacy identity survive unchanged without a fallback.</summary>
    /// <param name="change">Source declaration or HALF-word mutation.</param>
    [Theory]
    [InlineData("custom-alpha")]
    [InlineData("reserved-alpha")]
    [InlineData("pitch")]
    [InlineData("mips")]
    [InlineData("array")]
    [InlineData("cube")]
    [InlineData("tail")]
    [InlineData("infinity")]
    [InlineData("nan")]
    [InlineData("legacy113")]
    public void UnsupportedOriginalsRemainAvailable(string change)
    {
        var bytes = Fixture();
        switch (change)
        {
            case "custom-alpha": Put(bytes, 144, 4); break;
            case "reserved-alpha": Put(bytes, 144, 9); break;
            case "pitch": Put(bytes, 20, 40); break;
            case "mips": Put(bytes, 28, 2); break;
            case "array": Put(bytes, 140, 2); break;
            case "cube": Put(bytes, 136, 4); Put(bytes, 112, 0xfe00); break;
            case "tail": bytes = [.. bytes, 0]; break;
            case "infinity": BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(148), 0x7c00); break;
            case "nan": BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(148), 0xfe11); break;
            case "legacy113": bytes = [.. bytes.AsSpan(0, 128), .. bytes.AsSpan(148)]; Put(bytes, 84, 113); break;
            default: Assert.Fail("Unknown source control."); break;
        }
        var original = bytes.ToArray();
        var document = ReadTextures(PerPixel(0, TexturePath), (TexturePath, bytes)).Document;
        var source = document.Images[0].Source!;
        Assert.Null(source.StandardPayload);
        Assert.Null(source.Derivation);
        Assert.Equal(original, source.Original!.CopyContent());
        Assert.Equal(original, bytes);
        Assert.Contains(document.Diagnostics, row => row.Code == NifModelTextureSource.HalfFallbackDiagnostic);
    }

    /// <summary>Pre-cancellation or cancellation inside the encoder publishes no payload and does not charge retained output.</summary>
    /// <param name="during">Whether cancellation arrives only when the counted encoder seam is reached.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationCannotPublishOrChargeOutput(bool during)
    {
        using var cancel = new CancellationTokenSource();
        var bytes = Fixture();
        var cache = new NifModelReadCache(4096);
        Assert.True(cache.TryAccount(bytes.Length));
        var codec = new CountingCodec { BeforeEncode = cancel.Cancel };
        if (!during) cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => NifHalfTextureFallback.TryCreate(bytes, Descriptor(), cache,
            codec, cancel.Token, out _));
        Assert.Equal(during ? 1 : 0, codec.Encodes);
        Assert.Equal(212, cache.AccountedBytes);
        Assert.Equal(Fixture(), bytes);
    }

    /// <summary>A valid source sample mutation changes the produced lane, so a constant or stale EXR cannot satisfy the adapter.</summary>
    [Fact]
    public void ChangedOriginalSampleChangesTheOutput()
    {
        var bytes = Fixture();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(148), 0xc200); // independently known R=-3, not baseline -2
        var source = ReadTextures(PerPixel(0, TexturePath), (TexturePath, bytes)).Document.Images[0].Source!;
        var expected = LiteralWords();
        expected[0] = 0xc200;
        AssertWords(source.StandardPayload!.Payload.Content, expected);
        Assert.NotEqual("53832299fb90e24811cd4df701049e66b9ffe68cf7548e22813434881cdcb317", source.StandardPayload.Payload.Sha256);
    }

    /// <summary>Two authored references to identical content retain one image and invoke the producer once.</summary>
    [Fact]
    public void ContentDeduplicationDoesNotRepeatEncoding()
    {
        var codec = new CountingCodec();
        var document = ReadTextures(PerPixel(0, TexturePath, "", "textures/same.dds"), ModelReadPurpose.Conversion,
            codec, (TexturePath, Fixture()), ("textures/same.dds", Fixture())).Document;
        Assert.Single(document.Images);
        Assert.Equal(1, codec.Encodes);
        AssertWords(document.Images[0].Source!.StandardPayload!.Payload.Content, LiteralWords());
    }

    /// <summary>A refused nonfinite source consumes no retained output allowance needed by a following valid original.</summary>
    [Fact]
    public async Task RefusedEncodingDoesNotChargeTheNextImage()
    {
        var invalid = Fixture();
        BinaryPrimitives.WriteUInt16LittleEndian(invalid.AsSpan(148), 0x7c00);
        var cache = new NifModelReadCache(1490); // Two retained originals + second read buffer + both EXR copies.
        var companions = Companions((TexturePath, invalid), ("textures/valid.dds", Fixture()));
        try
        {
            var document = ReadWith(PerPixel(0, TexturePath, "", "textures/valid.dds"), companions.ResolveAsync,
                cache: cache).Document;
            Assert.Equal(2, document.Images.Count);
            Assert.Null(document.Images[0].Source!.StandardPayload);
            AssertWords(document.Images[1].Source!.StandardPayload!.Payload.Content, LiteralWords());
            Assert.Equal(851, cache.AccountedBytes);
        }
        finally
        {
            await companions.DisposeAsync();
            await cache.DisposeAsync();
        }
    }

    /// <summary>Known linear evidence and unknown color interpretation survive without a transfer or invented declaration.</summary>
    /// <param name="space">The original independently supplied color-space meaning.</param>
    [Theory]
    [InlineData(SceneColorSpace.Unknown)]
    [InlineData(SceneColorSpace.Linear)]
    public void ColorInterpretationAndEvidenceAreRetained(SceneColorSpace space)
    {
        var original = Descriptor(color: space);
        var cache = new NifModelReadCache(4096);
        Assert.True(cache.TryAccount(212));
        var standard = Assert.IsType<SceneStandardImagePayload>(NifHalfTextureFallback.TryCreate(Fixture(), original,
            cache, NifTextureCodec.Instance, TestContext.Current.CancellationToken, out var reason));
        Assert.Empty(reason);
        Assert.Equal(space, standard.Descriptor.ColorSpace);
        Assert.Equal(original.ColorSpaceProvenance, standard.Descriptor.ColorSpaceProvenance);
        Assert.Equal(original.ColorSpaceEvidence, standard.Descriptor.ColorSpaceEvidence);
        AssertWords(standard.Payload.Content, LiteralWords());
    }

    /// <summary>Independent GLB admission keeps its original DDS route and unchanged refusal; EXR does not become an invented GLB source.</summary>
    [Fact]
    public async Task ExrStandardDoesNotReplaceIndependentGlbSelection()
    {
        var writer = new ModelGlbWriter();
        var token = TestContext.Current.CancellationToken;
        var environment = await writer.PreflightAsync(new Dictionary<string, string>(), token);
        foreach (var purpose in new[] { ModelReadPurpose.Inspection, ModelReadPurpose.Conversion })
        {
            var document = ReadTextures(PerPixel(0, TexturePath), purpose, null, (TexturePath, Fixture())).Document;
            var plan = writer.Plan(document, environment, new ModelConvertOptions("glb"), token);
            var pixels = Assert.Single(plan.Fidelity.Rows, row => row.FeatureId == "pixels" && row.Target.Kind == SceneElementKind.Image);
            Assert.Equal(ModelFidelityOutcome.Degraded, pixels.Outcome);
            Assert.Equal("image.unsupported", pixels.ReasonCode);
            Assert.Equal(Fixture(), plan.Document.Images[0].Source!.Original!.CopyContent());
            Assert.Equal(purpose == ModelReadPurpose.Conversion, plan.Document.Images[0].Source!.StandardPayload is not null);
        }
    }

    /// <summary>Source declarations are constructed independently at public DDS wire offsets.</summary>
    private static byte[] Fixture(uint alpha = 1)
    {
        var bytes = new byte[212];
        "DDS "u8.CopyTo(bytes);
        Put(bytes, 4, 124); Put(bytes, 8, 0x100f); Put(bytes, 12, 2); Put(bytes, 16, 4); Put(bytes, 20, 32);
        Put(bytes, 28, 1); Put(bytes, 76, 32); Put(bytes, 80, 4); Put(bytes, 108, 0x1000);
        "DX10"u8.CopyTo(bytes.AsSpan(84));
        Put(bytes, 128, 10); Put(bytes, 132, 3); Put(bytes, 140, 1); Put(bytes, 144, alpha);
        var words = LiteralWords();
        for (var index = 0; index < words.Length; index++) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(148 + index * 2), words[index]);
        return bytes;
    }

    /// <summary>Independent input HALF words include signed zeros, subnormals, HDR and hidden RGB at zero alpha.</summary>
    private static ushort[] LiteralWords() => [0xc000, 0, 0x3800, 0x3c00, 0x3c01, 0x4400, 0x7bff, 0x3400,
        1, 0x0400, 0x8000, 0, 0xb800, 0x4c00, 0x4000, 0x3a00,
        0x3c00, 0x3800, 0x3400, 0x3000, 0x4200, 0xbc00, 0x4400, 0x3c00,
        0, 0x8001, 0x0401, 0x3800, 0x3555, 0x3c00, 0xc400, 0];

    /// <summary>Checks the independently specified 331-byte header, two offsets, 8-byte chunk heads and A/B/G/R planar words.</summary>
    private static void AssertWords(ReadOnlySpan<byte> exr, ushort[] words)
    {
        Assert.Equal(427, exr.Length);
        Assert.Equal(20000630u, BinaryPrimitives.ReadUInt32LittleEndian(exr));
        Assert.Equal(347ul, BinaryPrimitives.ReadUInt64LittleEndian(exr[331..]));
        Assert.Equal(387ul, BinaryPrimitives.ReadUInt64LittleEndian(exr[339..]));
        for (var y = 0; y < 2; y++)
        {
            for (var plane = 0; plane < 4; plane++)
            {
                for (var x = 0; x < 4; x++)
                {
                    var expected = words[y * 16 + x * 4 + (3 - plane)];
                    Assert.Equal(expected, BinaryPrimitives.ReadUInt16LittleEndian(exr[(355 + y * 40 + plane * 8 + x * 2)..]));
                }
            }
        }
    }

    /// <summary>Supplies independently controlled original metadata to discriminate every compatibility gate.</summary>
    private static SceneTextureDescriptor Descriptor(string? change = null, SceneColorSpace? color = null) => new(
        width: change == "width" ? 3 : 4, height: change == "height" ? 1 : 2,
        arrayLayers: change == "array" ? 2 : 1, isCube: change == "cube",
        mipLevels: change == "mips" ? [] : [new SceneTextureMip(0, SceneTextureMipPresence.Unknown,
            change == "width" ? 3 : 4, change == "height" ? 1 : 2)],
        pixelFormatNamespace: "DXGI", pixelFormatCode: change == "format" ? "11" : "10",
        bitsPerPixel: change == "bits" ? 32 : 64, channels: change == "channels" ? SceneTextureChannels.Rg : SceneTextureChannels.Rgba,
        compression: CompressionFor(change), colorSpace: color ?? (change == "srgb" ? SceneColorSpace.Srgb : SceneColorSpace.Unknown),
        colorSpaceProvenance: color == SceneColorSpace.Linear ? SceneValueProvenance.Authored : SceneValueProvenance.Unknown,
        colorSpaceEvidence: color == SceneColorSpace.Linear ? "independent fixture interpretation" : null,
        alphaMeaning: change == "alpha" ? SceneAlphaMeaning.Premultiplied : SceneAlphaMeaning.Unknown,
        layout: change == "layout" ? "tiled" : "linear");

    /// <summary>Uses the real packed-format descriptor by default and preserves exact contradictory spellings as controls.</summary>
    private static string? CompressionFor(string? change) => change switch
    {
        "compression" => "BC7",
        "compression-null" => null,
        "compression-padding" => "none ",
        "compression-case" => "None",
        _ => "none"
    };

    /// <summary>Writes literal source header words, without production header builders.</summary>
    private static void Put(Span<byte> bytes, int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes[at..], value);

    /// <summary>Counts actual encoder calls and supports cancellation at the existing application seam.</summary>
    private sealed class CountingCodec : INifTextureCodec
    {
        /// <summary>Number of encoder entries.</summary>
        public int Encodes { get; private set; }
        /// <summary>Optional cancellation control before forwarding.</summary>
        public Action? BeforeEncode { get; init; }
        /// <inheritdoc />
        public DdsImageInfo InspectDds(ReadOnlySpan<byte> content, CancellationToken token) => NifTextureCodec.Instance.InspectDds(content, token);
        /// <inheritdoc />
        public byte[] RelayoutDdx(byte[] ddx, DecodeDiagnostics diagnostics) => NifTextureCodec.Instance.RelayoutDdx(ddx, diagnostics);
        /// <inheritdoc />
        public byte[] EncodeBc5SnormFloatExr(ReadOnlyMemory<byte> content, long maximumDecodedBytes,
            long maximumEncodedBytes, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("This fixture must not invoke signed pixel decoding.");

        /// <inheritdoc />
        public byte[] EncodeHalfExr(int width, int height, ReadOnlyMemory<byte> pixels, long maximumBytes, CancellationToken token)
        {
            Encodes++;
            BeforeEncode?.Invoke();
            return NifTextureCodec.Instance.EncodeHalfExr(width, height, pixels, maximumBytes, token);
        }
    }
}
