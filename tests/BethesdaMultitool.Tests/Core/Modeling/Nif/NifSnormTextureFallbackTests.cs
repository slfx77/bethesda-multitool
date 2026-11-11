// SPDX-License-Identifier: 0BSD

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using DDXConv;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Media.Images;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTextureSourceTests;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Checks retained originals, conversion-only signed data preparation and exact accounting through the NIF reader.</summary>
public sealed class NifSnormTextureFallbackTests
{
    private const string TexturePath = "textures/signed.dds";

    /// <summary>Both original spellings retain every mip while the distinct FLOAT derivation contains only the decoded top level.</summary>
    /// <param name="dx10">Whether original storage declares DXGI84 rather than FourCC BC5S.</param>
    /// <param name="mips">One top level or a complete three-level chain.</param>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public void OriginalAndDerivedSamplesStaySeparate(bool dx10, int mips)
    {
        var bytes = Fixture(dx10, mips);
        var original = bytes.ToArray();
        var codec = new CountingCodec();
        var document = ReadTextures(PerPixel(0, TexturePath), ModelReadPurpose.Conversion, codec,
            (TexturePath, bytes)).Document;
        var source = Assert.Single(document.Images).Source!;
        var derived = Assert.IsType<SceneImageDerivation>(source.Derivation);
        Assert.Equal(1, codec.Encodes);
        Assert.Equal(256, codec.DecodedAllowance);
        Assert.Equal(651, codec.EncodedAllowance);
        Assert.Equal(original, source.Original!.CopyContent());
        Assert.Equal(original, bytes);
        Assert.Null(source.StandardPayload);
        Assert.Equal("dds", source.Container);
        Assert.Equal(dx10 ? "DXGI" : "FourCC", source.Descriptor.PixelFormatNamespace);
        Assert.Equal(dx10 ? "84" : "BC5S", source.Descriptor.PixelFormatCode);
        Assert.Equal(SceneTextureChannels.Rg, source.Descriptor.Channels);
        Assert.Equal(SceneColorSpace.Unknown, source.Descriptor.ColorSpace);
        Assert.Equal(mips, source.Descriptor.MipLevels.Count);
        Assert.Equal(TexturePath, source.Location!.AssetReference!.Path);
        Assert.Equal(SceneImageOrigin.SourceReference, source.Origin);
        var normal = Assert.IsType<SceneNormalZReconstruction>(Assert.Single(source.DisplayTransforms));
        Assert.True(normal.InputSigned);
        Assert.True(normal.PositiveZ);
        Assert.Equal(NifSnormTextureFallback.Recipe, derived.Recipe);
        Assert.Equal("OpenEXR", derived.Descriptor!.PixelFormatNamespace);
        Assert.Equal("FLOAT", derived.Descriptor.PixelFormatCode);
        Assert.Equal(128d, derived.Descriptor.BitsPerPixel);
        Assert.Single(derived.Descriptor.MipLevels);
        Assert.Equal(SceneTextureMipPresence.Authored, derived.Descriptor.MipLevels[0].Presence);
        Assert.Equal(SceneColorSpace.Linear, derived.Descriptor.ColorSpace);
        Assert.Equal(SceneAlphaMeaning.Opaque, derived.Descriptor.AlphaMeaning);
        AssertFloatWords(derived.Payload!.Content, -1, 1);
        using var details = JsonDocument.Parse(derived.DetailsJson!);
        Assert.Equal(source.Original.Sha256, details.RootElement.GetProperty("sourceSha256").GetString());
        Assert.Equal(derived.Payload.Sha256, details.RootElement.GetProperty("outputSha256").GetString());
        Assert.Equal("not-baked", details.RootElement.GetProperty("normalZ").GetString());
        Assert.Equal(1d / 33554432,
            details.RootElement.GetProperty("maximumAbsoluteComponentError").GetDouble());
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifModelTextureSource.SnormFallbackDiagnostic);
        SceneValidation.ValidateStructure(document);
        bytes.AsSpan().Clear();
        Assert.Equal(original, source.Original.CopyContent());
        AssertFloatWords(derived.Payload.Content, -1, 1);
    }

    /// <summary>Inspection and preview keep original signed storage but never enter conversion pixel work.</summary>
    /// <param name="purpose">Actual caller purpose.</param>
    /// <param name="calls">Expected encoder invocations.</param>
    [Theory]
    [InlineData(ModelReadPurpose.Inspection, 0)]
    [InlineData(ModelReadPurpose.Preview, 0)]
    [InlineData(ModelReadPurpose.Conversion, 1)]
    public void EncodingRemainsConversionOnly(ModelReadPurpose purpose, int calls)
    {
        var codec = new CountingCodec();
        var bytes = Fixture(false);
        var source = ReadTextures(PerPixel(0, TexturePath), purpose, codec, (TexturePath, bytes))
            .Document.Images[0].Source!;
        Assert.Equal(calls, codec.Encodes);
        Assert.Equal(calls == 1, source.Derivation is not null);
        Assert.Null(source.StandardPayload);
        Assert.Equal(bytes, source.Original!.CopyContent());
        Assert.True(Assert.IsType<SceneNormalZReconstruction>(Assert.Single(source.DisplayTransforms)).InputSigned);
    }

    /// <summary>Two 144-byte original copies, 256 decoded bytes and two 651-byte EXR copies bound the actual adapter peak.</summary>
    /// <param name="budget">Exact peak or one byte less.</param>
    /// <param name="accepted">Whether pixel work is admitted.</param>
    [Theory]
    [InlineData(1846L, true)]
    [InlineData(1845L, false)]
    public async Task PeakAdmissionPrecedesCodecAndRetainsOnlyPublishedOutput(long budget, bool accepted)
    {
        var bytes = Fixture(false);
        var codec = new CountingCodec();
        var cache = new NifModelReadCache(budget);
        var companions = Companions((TexturePath, bytes));
        SceneImageSource source;
        try
        {
            var document = ReadWith(PerPixel(0, TexturePath), companions.ResolveAsync, codec: codec, cache: cache).Document;
            source = document.Images[0].Source!;
            Assert.Equal(accepted ? 1 : 0, codec.Encodes);
            Assert.Equal(accepted ? 795 : 144, cache.AccountedBytes);
            Assert.Equal(!accepted, document.Diagnostics.Any(row => row.Code == NifModelTextureSource.SnormFallbackDiagnostic));
        }
        finally
        {
            await companions.DisposeAsync();
            await cache.DisposeAsync();
        }

        Assert.Equal(0, cache.AccountedBytes);
        Assert.Equal(bytes, source.Original!.CopyContent());
        Assert.Equal(accepted, source.Derivation is not null);
        if (accepted)
        {
            AssertFloatWords(source.Derivation!.Payload!.Content, -1, 1);
        }
    }

    /// <summary>Unsupported or incomplete originals remain available and never reach the pixel codec.</summary>
    /// <param name="change">A source condition that must prevent conversion admission.</param>
    [Theory]
    [InlineData("missing-tail")]
    [InlineData("truncated-top")]
    [InlineData("array")]
    [InlineData("cube")]
    [InlineData("premultiplied")]
    [InlineData("custom-alpha")]
    public void UnqualifiedOriginalsRemainUntouched(string change)
    {
        var bytes = Fixture(true);
        switch (change)
        {
            case "missing-tail": Put(bytes, 28, 3); break;
            case "truncated-top": bytes = bytes[..^1]; break;
            case "array": Put(bytes, 140, 2); break;
            case "cube": Put(bytes, 136, 4); break;
            case "premultiplied": Put(bytes, 144, 2); break;
            case "custom-alpha": Put(bytes, 144, 4); break;
            default: Assert.Fail("Unknown source mutation."); break;
        }

        var codec = new CountingCodec();
        var document = ReadTextures(PerPixel(0, TexturePath), ModelReadPurpose.Conversion, codec,
            (TexturePath, bytes)).Document;
        var source = document.Images[0].Source!;
        Assert.Equal(0, codec.Encodes);
        Assert.Null(source.Derivation);
        Assert.Null(source.StandardPayload);
        Assert.Equal(bytes, source.Original!.CopyContent());
        Assert.Contains(document.Diagnostics, row => row.Code == NifModelTextureSource.SnormFallbackDiagnostic);
    }

    /// <summary>Codec refusal, unexpected output extent and propagated I/O failure cannot charge a retained derivation.</summary>
    /// <param name="failureKind">Failure injected at the existing conversion codec seam.</param>
    [Theory]
    [InlineData("unsupported")]
    [InlineData("invalid")]
    [InlineData("extent")]
    [InlineData("io")]
    public async Task CodecFailuresDoNotPublishOrChargeOutput(string failureKind)
    {
        var bytes = Fixture(false);
        await using var cache = new NifModelReadCache(4096);
        Assert.True(cache.TryAccount(bytes.Length));
        var failure = new IOException("Original codec failure.");
        var codec = new CountingCodec
        {
            Failure = failureKind switch
            {
                "unsupported" => new NotSupportedException("Unsupported conversion."),
                "invalid" => new InvalidDataException("Invalid converted storage."),
                "io" => failure,
                _ => null
            },
            WrongExtent = failureKind == "extent"
        };
        SceneImageDerivation? result = null;
        if (failureKind == "io")
        {
            Assert.Same(failure, Assert.Throws<IOException>(() => result = NifSnormTextureFallback.TryCreate(
                bytes, Descriptor(), cache, codec, TestContext.Current.CancellationToken, out _)));
        }
        else
        {
            result = NifSnormTextureFallback.TryCreate(bytes, Descriptor(), cache, codec,
                TestContext.Current.CancellationToken, out var reason);
            Assert.NotEmpty(reason);
        }

        Assert.Null(result);
        Assert.Equal(1, codec.Encodes);
        Assert.Equal(144, cache.AccountedBytes);
        Assert.Equal(Fixture(false), bytes);
    }

    /// <summary>Cancellation before encoding or inside the codec publishes nothing and leaves retained accounting unchanged.</summary>
    /// <param name="during">Whether to cancel only after entering the encoder.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationCannotPublishOrChargeOutput(bool during)
    {
        var bytes = Fixture(false);
        await using var cache = new NifModelReadCache(4096);
        Assert.True(cache.TryAccount(bytes.Length));
        using var cancel = new CancellationTokenSource();
        var codec = new CountingCodec { BeforeEncode = cancel.Cancel };
        if (!during)
        {
            cancel.Cancel();
        }

        Assert.ThrowsAny<OperationCanceledException>(() => NifSnormTextureFallback.TryCreate(bytes, Descriptor(),
            cache, codec, cancel.Token, out _));
        Assert.Equal(during ? 1 : 0, codec.Encodes);
        Assert.Equal(144, cache.AccountedBytes);
        Assert.Equal(Fixture(false), bytes);
    }

    /// <summary>A changed signed endpoint changes both retained source identity and the independently inspected FLOAT lane.</summary>
    [Fact]
    public void ChangedOriginalCannotReuseStaleDerivedSamples()
    {
        var bytes = Fixture(false);
        var baseline = ReadTextures(PerPixel(0, TexturePath), (TexturePath, bytes)).Document.Images[0].Source!;
        bytes[128] = 0;
        var changed = ReadTextures(PerPixel(0, TexturePath), (TexturePath, bytes)).Document.Images[0].Source!;
        Assert.NotEqual(baseline.Original!.Sha256, changed.Original!.Sha256);
        Assert.NotEqual(baseline.Derivation!.Payload!.Sha256, changed.Derivation!.Payload!.Sha256);
        AssertFloatWords(baseline.Derivation.Payload.Content, -1, 1);
        AssertFloatWords(changed.Derivation.Payload.Content, 0, 1);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), changed.Original.Sha256);
    }

    /// <summary>Equivalent numeric domains cannot excuse a source descriptor naming the wrong actual container identity.</summary>
    /// <param name="dx10">The actual original spelling; the supplied descriptor deliberately names the other one.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DescriptorIdentityMustMatchTheOriginal(bool dx10)
    {
        var bytes = Fixture(dx10);
        await using var cache = new NifModelReadCache(4096);
        Assert.True(cache.TryAccount(bytes.Length));
        var codec = new CountingCodec();
        Assert.Null(NifSnormTextureFallback.TryCreate(bytes, Descriptor(!dx10), cache, codec,
            TestContext.Current.CancellationToken, out var reason));
        Assert.NotEmpty(reason);
        Assert.Equal(0, codec.Encodes);
        Assert.Equal(bytes.Length, cache.AccountedBytes);
    }

    /// <summary>Uses the independently laid DDS wire fixture with different lower-level samples, never a production encoder.</summary>
    private static byte[] Fixture(bool dx10, int mips = 1)
    {
        var blocks = new byte[mips * 16];
        blocks[0] = 0x81; // R endpoint -127; every selector zero.
        blocks[1] = 0x7f;
        blocks[8] = 0x7f; // G endpoint +127; every selector zero.
        blocks[9] = 0x81;
        for (var index = 16; index < blocks.Length; index++)
        {
            blocks[index] = 0x55;
        }

        return dx10 ? SyntheticDds.Dx10(84, 4, 4, blocks, mips) : SyntheticDds.FourCc("BC5S", 4, 4, blocks, mips);
    }

    /// <summary>Supplies explicit signed single-level metadata for direct failure/accounting tests.</summary>
    /// <param name="dx10">The exact declared source spelling.</param>
    private static SceneTextureDescriptor Descriptor(bool dx10 = false) => new(4, 4, arrayLayers: 1, isCube: false,
        mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Unknown, 4, 4)],
        pixelFormatNamespace: dx10 ? "DXGI" : "FourCC", pixelFormatCode: dx10 ? "84" : "BC5S", bitsPerPixel: 8,
        channels: SceneTextureChannels.Rg, compression: "BC5", layout: "linear");

    /// <summary>Inspects literal fixed-profile offsets and every FLOAT component without calling the codec's decoder.</summary>
    private static void AssertFloatWords(ReadOnlySpan<byte> exr, float red, float green)
    {
        Assert.Equal(651, exr.Length);
        Assert.Equal(20000630u, BinaryPrimitives.ReadUInt32LittleEndian(exr));
        for (var channel = 0; channel < 4; channel++)
        {
            Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(exr[(30 + channel * 18)..]));
        }

        for (var row = 0; row < 4; row++)
        {
            var offset = 363 + row * 72;
            Assert.Equal((ulong)offset, BinaryPrimitives.ReadUInt64LittleEndian(exr[(331 + row * 8)..]));
            Assert.Equal(row, BinaryPrimitives.ReadInt32LittleEndian(exr[offset..]));
            Assert.Equal(64, BinaryPrimitives.ReadInt32LittleEndian(exr[(offset + 4)..]));
            float[] channels = [1, 0, green, red];
            for (var plane = 0; plane < 4; plane++)
            {
                for (var x = 0; x < 4; x++)
                {
                    Assert.Equal(channels[plane], BinaryPrimitives.ReadSingleLittleEndian(
                        exr[(offset + 8 + plane * 16 + x * 4)..]));
                }
            }
        }
    }

    /// <summary>Changes one public DDS header word without reusing its parser.</summary>
    private static void Put(Span<byte> bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[offset..], value);

    /// <summary>Counts only the actual signed conversion seam and can inject independent refusal or cancellation.</summary>
    private sealed class CountingCodec : INifTextureCodec
    {
        /// <summary>The number of signed encoder entries.</summary>
        public int Encodes { get; private set; }
        /// <summary>The actual Float32 allocation allowance passed across the seam.</summary>
        public long DecodedAllowance { get; private set; }
        /// <summary>The actual encoded EXR allowance passed across the seam.</summary>
        public long EncodedAllowance { get; private set; }
        /// <summary>Optional control for cancellation at encoder entry.</summary>
        public Action? BeforeEncode { get; init; }
        /// <summary>Optional original exception to propagate from the encoder.</summary>
        public Exception? Failure { get; init; }
        /// <summary>Returns an independently wrong payload length when set.</summary>
        public bool WrongExtent { get; init; }

        /// <inheritdoc />
        public DdsImageInfo InspectDds(ReadOnlySpan<byte> content, CancellationToken token) =>
            NifTextureCodec.Instance.InspectDds(content, token);

        /// <inheritdoc />
        public byte[] RelayoutDdx(byte[] ddx, DecodeDiagnostics diagnostics) =>
            throw new InvalidOperationException("This DDS fixture must not invoke DDX relayout.");

        /// <inheritdoc />
        public byte[] EncodeHalfExr(int width, int height, ReadOnlyMemory<byte> pixels, long maximumBytes,
            CancellationToken token) => throw new InvalidOperationException("This signed fixture must not invoke HALF encoding.");

        /// <inheritdoc />
        public byte[] EncodeBc5SnormFloatExr(ReadOnlyMemory<byte> content, long maximumDecodedBytes,
            long maximumEncodedBytes, CancellationToken token)
        {
            Encodes++;
            DecodedAllowance = maximumDecodedBytes;
            EncodedAllowance = maximumEncodedBytes;
            BeforeEncode?.Invoke();
            if (Failure is { } failure)
            {
                throw failure;
            }

            return WrongExtent ? new byte[650] : NifTextureCodec.Instance.EncodeBc5SnormFloatExr(content,
                maximumDecodedBytes, maximumEncodedBytes, token);
        }
    }
}
