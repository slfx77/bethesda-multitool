using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Media.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 TEXTURES-BC slice T1 through the real NIF reader: every signed, floating-point and BC6H DDS declaration the
///     plan lists (DX10 DXGI values, the legacy BC4S, BC5S and numeric 0x71 FourCCs, and the DDPF_BUMPDUDV masks BMT's
///     BA2 extraction writes for R8G8B8A8_SNORM) is described with its true compression, channels, bits per pixel and
///     numeric domain, and reported by a <see cref="NifModelTextureSource.TextureDomainKind" /> native row and a
///     <see cref="NifModelTextureSource.TextureDomainDiagnostic" /> diagnostic; the BC5 normal's Z rule follows the
///     declared domain; and the Shared GLB writer reports signed BC5 normal lowering with separate decode/store bounds,
///     while other unsupported domains remain refused. Derived-output bookkeeping retains both signed approximation rows.
/// </summary>
public sealed class NifTextureDomainTests
{
    private const string TexturePath = @"textures\t\n.dds";

    /// <summary>
    ///     Each signed, floating-point or BC6H declaration keeps its original bytes and gets a descriptor stating its true
    ///     compression, channels and bits per pixel with no sRGB claim, one <c>bmt.nif.texture-domain</c> row naming the
    ///     DXGI format and its domain, and one domain diagnostic. Before T1 the header path left the uncompressed formats'
    ///     compression and channels unknown and named no domain at all (BC5S and BC4S had no compression either).
    ///     Control: <see cref="UnsignedDeclarations_GetNoDomainRow" />, through the same reader and harness.
    /// </summary>
    [Theory]
    [InlineData("dxgi:84", "BC5_SNORM", "BC5", "Rg", 8d, "snorm")]
    [InlineData("fourcc:BC5S", "BC5_SNORM", "BC5", "Rg", 8d, "snorm")]
    [InlineData("dxgi:81", "BC4_SNORM", "BC4", "R", 4d, "snorm")]
    [InlineData("fourcc:BC4S", "BC4_SNORM", "BC4", "R", 4d, "snorm")]
    [InlineData("dxgi:31", "R8G8B8A8_SNORM", "none", "Rgba", 32d, "snorm")]
    [InlineData("bump:q8w8v8u8", "R8G8B8A8_SNORM", "none", "Rgba", 32d, "snorm")]
    [InlineData("dxgi:10", "R16G16B16A16_FLOAT", "none", "Rgba", 64d, "float")]
    [InlineData("fourcc:q", "R16G16B16A16_FLOAT", "none", "Rgba", 64d, "float")]
    [InlineData("dxgi:2", "R32G32B32A32_FLOAT", "none", "Rgba", 128d, "float")]
    [InlineData("dxgi:26", "R11G11B10_FLOAT", "none", "Rgb", 32d, "ufloat")]
    [InlineData("dxgi:41", "R32_FLOAT", "none", "R", 32d, "float")]
    [InlineData("dxgi:95", "BC6H_UF16", "BC6H", "Rgb", 8d, "ufloat")]
    [InlineData("dxgi:96", "BC6H_SF16", "BC6H", "Rgb", 8d, "float")]
    public void SignedAndFloatDeclarations_AreDescribedWithTheirDomain(string declaration, string format,
        string compression, string channels, double bitsPerPixel, string domain)
    {
        var dds = Declare(declaration);
        var document = NifModelTextureSourceTests
            .ReadTextures(NifModelTextureSourceTests.PerPixel(0, TexturePath), (TexturePath, dds)).Document;
        var source = Assert.Single(document.Images).Source!;

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(dds)), source.Original!.Sha256);
        Assert.Null(source.StandardPayload);
        Assert.Equal(compression, source.Descriptor.Compression);
        Assert.Equal(Enum.Parse<SceneTextureChannels>(channels), source.Descriptor.Channels);
        Assert.Equal(bitsPerPixel, source.Descriptor.BitsPerPixel);
        Assert.Equal(SceneColorSpace.Unknown, source.Descriptor.ColorSpace);

        var row = Assert.Single(Rows(document, NifModelTextureSource.TextureDomainKind));
        Assert.Equal(SceneElementKind.Image, row.Target.Kind);
        Assert.Equal(0, row.Target.Index);
        var payload = JsonNode.Parse(row.PayloadJson)!;
        Assert.Equal(format, (string)payload["format"]!);
        Assert.Equal(domain, (string)payload["domain"]!);
        Assert.Equal(compression, (string)payload["compression"]!);
        var diagnostic = Assert.Single(document.Diagnostics,
            d => d.Code == NifModelTextureSource.TextureDomainDiagnostic);
        Assert.Contains(format, DiagnosticText(diagnostic), StringComparison.Ordinal);
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>
    ///     Control for <see cref="SignedAndFloatDeclarations_AreDescribedWithTheirDomain" />: unsigned declarations through
    ///     the same reader get no domain row and no domain diagnostic. The rows that discriminate take the header path,
    ///     where the domain gate is (Shared's inspection refuses every cube map and the numeric FourCC 0x24): FourCC DXT5
    ///     and ATI2 cube maps, a DX10 BC5_UNORM cube map and R16G16B16A16_UNORM, so a header path that gave every described
    ///     format a row would fail them; each row pins its path by level zero's mip presence (Unknown from the header,
    ///     Authored from inspection). The rows Shared's inspection admits (ATI2, BC5U, DXGI 83, BC7) show the inspected
    ///     path adds none.
    /// </summary>
    [Theory]
    [InlineData("fourcc:ATI2", "BC5", "Rg", false)]
    [InlineData("fourcc:BC5U", "BC5", "Rg", false)]
    [InlineData("dxgi:83", "BC5", "Rg", false)]
    [InlineData("dxgi:98", "BC7", "Rgba", false)]
    [InlineData("cube:DXT5", "BC3", "Rgba", true)]
    [InlineData("cube:ATI2", "BC5", "Rg", true)]
    [InlineData("dx10cube:83", "BC5", "Rg", true)]
    [InlineData("fourcc:$", "none", "Rgba", true)]
    public void UnsignedDeclarations_GetNoDomainRow(string declaration, string compression, string channels,
        bool headerPath)
    {
        var document = NifModelTextureSourceTests
            .ReadTextures(NifModelTextureSourceTests.PerPixel(0, TexturePath), (TexturePath, Declare(declaration)))
            .Document;
        var source = Assert.Single(document.Images).Source!;

        Assert.Equal(headerPath ? SceneTextureMipPresence.Unknown : SceneTextureMipPresence.Authored,
            source.Descriptor.MipLevels[0].Presence);
        Assert.Equal(compression, source.Descriptor.Compression);
        Assert.Equal(Enum.Parse<SceneTextureChannels>(channels), source.Descriptor.Channels);
        Assert.Empty(Rows(document, NifModelTextureSource.TextureDomainKind));
        Assert.DoesNotContain(document.Diagnostics, d => d.Code == NifModelTextureSource.TextureDomainDiagnostic);
    }

    /// <summary>
    ///     The BC5 normal's Z rule follows the declared domain: signed input for BC5_SNORM (DXGI 84, FourCC BC5S), unsigned
    ///     for BC5_UNORM (ATI2, BC5U, DXGI 83) and for BC5_TYPELESS (DXGI 82), whose domain the header leaves to the view;
    ///     every rule is the positive hemisphere, Assumed. A BC5_SNORM declared unsigned (the reader before T1) fails the
    ///     signed rows; the unsigned rows are the control, through the same harness.
    /// </summary>
    [Theory]
    [InlineData("dxgi:84", true)]
    [InlineData("fourcc:BC5S", true)]
    [InlineData("fourcc:ATI2", false)]
    [InlineData("fourcc:BC5U", false)]
    [InlineData("dxgi:83", false)]
    [InlineData("dxgi:82", false)]
    public void Bc5ZRule_FollowsTheDeclaredDomain(string declaration, bool signedInput)
    {
        var document = NifModelTextureSourceTests
            .ReadTextures(NifModelTextureSourceTests.PerPixel(0, TexturePath), (TexturePath, Declare(declaration)))
            .Document;
        var source = Assert.Single(document.Images).Source!;

        var rule = Assert.IsType<SceneNormalZReconstruction>(Assert.Single(source.DisplayTransforms));
        Assert.Equal(signedInput, rule.InputSigned);
        Assert.True(rule.PositiveZ);
        Assert.Equal(SceneValueProvenance.Assumed, rule.Provenance);
        Assert.Equal(SceneTextureChannels.Rg, source.Descriptor.Channels);
    }

    /// <summary>
    ///     A typeless BC5 (DXGI 82) states no numeric domain: its row and diagnostic say unknown rather than unsigned.
    ///     Control: BC5_UNORM (DXGI 83) has neither. Both are cube maps, which Shared's inspection refuses, so both take
    ///     the header path, where the domain gate is.
    /// </summary>
    [Theory]
    [InlineData(82u, true)]
    [InlineData(83u, false)]
    public void TypelessBc5_IsReportedAsUnknown(uint dxgi, bool typeless)
    {
        var document = NifModelTextureSourceTests
            .ReadTextures(NifModelTextureSourceTests.PerPixel(0, TexturePath), (TexturePath, Dx10Cube(dxgi)))
            .Document;

        var rows = Rows(document, NifModelTextureSource.TextureDomainKind);
        Assert.Equal(typeless ? 1 : 0, rows.Count);
        if (typeless)
        {
            Assert.Equal("unknown", (string)JsonNode.Parse(rows[0].PayloadJson)!["domain"]!);
        }
    }

    /// <summary>
    ///     An sRGB DXGI format on the header path (a BC7_UNORM_SRGB cube map, which Shared's inspection refuses as a cube)
    ///     declares its color space Authored from the format, as the inspected path does; control: BC7_UNORM (98) in the
    ///     same cube shape leaves it Unknown. Both rows also pin the RGBA channels the table states for BC7 (the header
    ///     alone left them unknown before T1), so the color space alone is what tells the two rows apart.
    /// </summary>
    [Theory]
    [InlineData(99u, true)]
    [InlineData(98u, false)]
    public void HeaderPathSrgbFormat_DeclaresItsColorSpace(uint dxgi, bool srgb)
    {
        var document = NifModelTextureSourceTests
            .ReadTextures(NifModelTextureSourceTests.PerPixel(0, TexturePath), (TexturePath, Dx10Cube(dxgi)))
            .Document;
        var descriptor = Assert.Single(document.Images).Source!.Descriptor;

        Assert.True(descriptor.IsCube);
        Assert.Equal("BC7", descriptor.Compression);
        Assert.Equal(SceneTextureChannels.Rgba, descriptor.Channels);
        Assert.Equal(srgb ? SceneColorSpace.Srgb : SceneColorSpace.Unknown, descriptor.ColorSpace);
        Assert.Equal(srgb ? SceneValueProvenance.Authored : SceneValueProvenance.Unknown,
            descriptor.ColorSpaceProvenance);
    }

    /// <summary>
    ///     Other signed, floating-point and BC6H domains remain unsupported: their pixels row is Degraded
    ///     <c>image.unsupported</c>, so the texture is reported, not silently decoded as unsigned. Control: a BC7
    ///     image through the same plan resolves Converted, so the Degraded rows are the formats' and not the harness's.
    /// </summary>
    [Theory]
    [InlineData("dxgi:81")]
    [InlineData("dxgi:31")]
    [InlineData("bump:q8w8v8u8")]
    [InlineData("dxgi:10")]
    [InlineData("fourcc:q")]
    [InlineData("dxgi:2")]
    [InlineData("dxgi:26")]
    [InlineData("dxgi:41")]
    [InlineData("dxgi:95")]
    [InlineData("dxgi:96")]
    public async Task SignedAndFloatImages_AreNeverExactOrConvertedInTheGlbPlan(string declaration)
    {
        var (plan, _) = await PlanGlbAsync(Declare(declaration));

        var pixels = Assert.Single(plan.Fidelity.Rows,
            r => r.FeatureId == "pixels" && r.Target.Kind == SceneElementKind.Image);
        Assert.Equal(ModelFidelityOutcome.Degraded, pixels.Outcome);
        Assert.Equal("image.unsupported", pixels.ReasonCode);
        Assert.DoesNotContain(plan.Fidelity.Rows,
            r => r.Target.Kind == SceneElementKind.Image &&
                 r.Outcome is ModelFidelityOutcome.Exact or ModelFidelityOutcome.Converted);

        var (control, controlWriter) = await PlanGlbAsync(SyntheticDds.Dx10(98, 4, 4, new byte[16]));
        var resolved = controlWriter.ResolveFidelity(control, TestContext.Current.CancellationToken);
        Assert.Equal(ModelFidelityOutcome.Converted, Assert.Single(resolved.Rows,
            r => r.FeatureId == "pixels" && r.Target.Kind == SceneElementKind.Image).Outcome);
    }

    /// <summary>
    ///     Explicitly signed BC5 normals resolve through PNG16 with separate Float32 decode and measured signed-store
    ///     bounds. Both DDS identities retain original bytes and never claim exact signed pixels or lossless conversion.
    ///     Nonzero signed endpoint samples distinguish this path from an unsigned decode or an all-zero placeholder.
    /// </summary>
    [Theory]
    [InlineData("dxgi:84")]
    [InlineData("fourcc:BC5S")]
    public async Task SignedBc5Normals_ResolveBoundedGlbLoweringAndRetainOriginal(string declaration)
    {
        var block = new byte[16];
        block[0] = block[1] = unchecked((byte)-64);
        block[8] = block[9] = 32;
        var dds = declaration == "dxgi:84"
            ? SyntheticDds.Dx10(84, 4, 4, block)
            : SyntheticDds.FourCc("BC5S", 4, 4, block);
        var (plan, writer) = await PlanGlbAsync(dds, normal: true);
        var source = Assert.Single(plan.Document.Images).Source!;
        var normal = Assert.IsType<SceneNormalZReconstruction>(Assert.Single(source.DisplayTransforms));
        Assert.True(normal.InputSigned);
        Assert.True(normal.PositiveZ);
        Assert.Null(source.StandardPayload);
        Assert.Equal(dds, source.Original!.CopyContent());

        var resolved = writer.ResolveFidelity(plan, TestContext.Current.CancellationToken);
        var decode = Assert.Single(resolved.Rows,
            r => r.Target.Kind == SceneElementKind.Image && r.FeatureId == "pixels/signed-decode");
        Assert.Equal(ModelFidelityOutcome.Approximated, decode.Outcome);
        Assert.Equal("image.bc5-snorm-float32-rounded", decode.ReasonCode);
        Assert.NotNull(decode.Bounds);
        Assert.Equal(1d / 33554432, decode.Bounds.MaximumError);
        Assert.Equal(1d / 33554432, decode.Bounds.ObservedError);
        Assert.True(decode.Bounds.IsWithinLimit);

        var store = Assert.Single(resolved.Rows,
            r => r.Target.Kind == SceneElementKind.Image && r.FeatureId == "pixels/signed-store");
        Assert.Equal(ModelFidelityOutcome.Approximated, store.Outcome);
        Assert.Equal("image.signed-normal-png16-quantized", store.ReasonCode);
        Assert.False(store.IsPending);
        Assert.NotNull(store.Bounds);
        Assert.Equal("signed-normal-sample-quantization", store.Bounds.Domain);
        Assert.Equal("signed-normal-component", store.Bounds.Unit);
        Assert.Equal(1d / ushort.MaxValue + 1e-15, store.Bounds.MaximumError);
        Assert.True(store.Bounds.ObservedError > 0);
        Assert.True(store.Bounds.IsWithinLimit);
        var pixels = Assert.Single(resolved.Rows,
            r => r.Target.Kind == SceneElementKind.Image && r.FeatureId == "pixels");
        Assert.Equal(ModelFidelityOutcome.Converted, pixels.Outcome);
        Assert.Equal("image.only-derived-output", pixels.ReasonCode);
        // Resource compaction removes the intermediate PNG. The dedicated signed rows above must survive
        // that bookkeeping; they describe the approximation still present in the material-specific output.
        Assert.DoesNotContain(resolved.Rows,
            r => r.Target.Kind == SceneElementKind.Image &&
                 r.FeatureId.StartsWith("pixels/signed-", StringComparison.Ordinal) &&
                 r.Outcome is ModelFidelityOutcome.Exact or ModelFidelityOutcome.Converted);
        Assert.Equal(dds, source.Original.CopyContent());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(dds)), source.Original.Sha256);
        Assert.Null(source.StandardPayload);
    }

    /// <summary>
    ///     BMT's BA2 extraction headers reach the reader as signed: an R8G8B8A8_SNORM entry (written with the
    ///     DDPF_BUMPDUDV masks), a BC5_SNORM entry (FourCC BC5S) and a BC4_SNORM entry (DX10, since T1) are each described
    ///     as signed through the real <see cref="Ba2DdsHeaderWriter" />. Control: an R16G16B16A16_UNORM entry (the numeric
    ///     FourCC 0x24, which Shared's inspection refuses too, so it takes the same header path) through the same writer
    ///     and reader has no domain row.
    /// </summary>
    [Theory]
    [InlineData(Ba2DxgiFormat.R8G8B8A8_SNORM, "snorm", 64 * 4)]
    [InlineData(Ba2DxgiFormat.BC5_SNORM, "snorm", 64)]
    [InlineData(Ba2DxgiFormat.BC4_SNORM, "snorm", 32)]
    [InlineData(Ba2DxgiFormat.R16G16B16A16_UNORM, null, 64 * 8)]
    public void Ba2ExtractionHeaders_ReachTheReaderWithTheirDomain(Ba2DxgiFormat format, string? domain,
        int surfaceBytes)
    {
        var dds = Ba2Dds(format, 4, 4, surfaceBytes);
        var document = NifModelTextureSourceTests
            .ReadTextures(NifModelTextureSourceTests.PerPixel(0, TexturePath), (TexturePath, dds)).Document;

        var rows = Rows(document, NifModelTextureSource.TextureDomainKind);
        if (domain is null)
        {
            Assert.Empty(rows);
            return;
        }

        var payload = JsonNode.Parse(Assert.Single(rows).PayloadJson)!;
        Assert.Equal(format.ToString(), (string)payload["format"]!);
        Assert.Equal(domain, (string)payload["domain"]!);
    }

    /// <summary>
    ///     A synthetic DDS for a declaration key: dxgi:N, fourcc:CODE, cube:CODE (a full FourCC cube map), dx10cube:N (a
    ///     full DX10 cube map) or bump:q8w8v8u8.
    /// </summary>
    private static byte[] Declare(string declaration)
    {
        var separator = declaration.IndexOf(':', StringComparison.Ordinal);
        var kind = declaration[..separator];
        var code = declaration[(separator + 1)..];
        return kind switch
        {
            "dxgi" => SyntheticDds.Dx10(uint.Parse(code, CultureInfo.InvariantCulture), 4, 4, new byte[256]),
            "fourcc" => SyntheticDds.FourCc(code, 4, 4, new byte[256]),
            "cube" => SyntheticDds.FourCc(code, 4, 4, SyntheticDds.Repeat(new byte[16], 6), cube: true),
            "dx10cube" => Dx10Cube(uint.Parse(code, CultureInfo.InvariantCulture)),
            "bump" => BumpDuDv32(4, 4),
            _ => throw new ArgumentOutOfRangeException(nameof(declaration), declaration, "Unknown declaration kind.")
        };
    }

    /// <summary>
    ///     A hand-laid legacy DDS declaring D3DFMT_Q8W8V8U8 by its pixel format (DDPF_BUMPDUDV 0x80000, 32 bits, masks
    ///     000000FF, 0000FF00, 00FF0000, FF000000), from Microsoft's DDS layout and DirectXTex's DDSPF_Q8W8V8U8.
    /// </summary>
    private static byte[] BumpDuDv32(int width, int height)
    {
        var header = new byte[128];
        Encoding.ASCII.GetBytes("DDS ").CopyTo(header, 0);
        Write(header, 4, 124);
        Write(header, 8, 0x1u | 0x2u | 0x4u | 0x8u | 0x1000u);
        Write(header, 12, (uint)height);
        Write(header, 16, (uint)width);
        Write(header, 20, (uint)(width * 4));
        Write(header, 76, 32);
        Write(header, 80, 0x80000);
        Write(header, 88, 32);
        Write(header, 92, 0x000000FF);
        Write(header, 96, 0x0000FF00);
        Write(header, 100, 0x00FF0000);
        Write(header, 104, 0xFF000000);
        Write(header, 108, 0x1000);
        return [.. header, .. new byte[width * height * 4]];
    }

    /// <summary>A DX10 DDS declaring a full cube map (miscFlag TEXTURECUBE and caps2 with all six faces), one BC7 level.</summary>
    private static byte[] Dx10Cube(uint dxgi)
    {
        var dds = SyntheticDds.Dx10(dxgi, 4, 4, SyntheticDds.Repeat(new byte[16], 6));
        Write(dds, 108, 0x1000u | 0x8u);
        Write(dds, 112, 0x200u | 0xFC00u);
        Write(dds, 136, 0x4);
        return dds;
    }

    /// <summary>The DDS BMT's BA2 extraction makes for a PC (tile mode 8) DX10 entry of one level: header plus zeros.</summary>
    private static byte[] Ba2Dds(Ba2DxgiFormat format, ushort width, ushort height, int surfaceBytes)
    {
        var texture = new Ba2TextureInfo
        {
            Unknown = 0,
            ChunkCount = 1,
            ChunkHeaderLength = 24,
            Height = height,
            Width = width,
            MipCount = 1,
            Format = (byte)format,
            IsCubemap = 0,
            TileMode = 8,
            Chunks =
            [
                new Ba2TextureChunk
                {
                    Offset = 0, PackedSize = 0, FullSize = (uint)surfaceBytes, StartMip = 0, EndMip = 0, Align = 0
                }
            ]
        };
        return [.. Ba2DdsHeaderWriter.BuildHeader(texture, 1), .. new byte[surfaceBytes]];
    }

    /// <summary>Plans the Shared GLB writer over one texture, bound as diffuse or explicitly as a normal.</summary>
    private static async Task<(ModelWritePlan Plan, ModelGlbWriter Writer)> PlanGlbAsync(byte[] dds, bool normal = false)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var nif = normal
            ? NifModelTextureSourceTests.PerPixel(0, "", TexturePath)
            : NifModelTextureSourceTests.PerPixel(0, TexturePath);
        var document = NifModelTextureSourceTests
            .ReadTextures(nif, (TexturePath, dds)).Document;
        var writer = new ModelGlbWriter();
        var environment = await writer.PreflightAsync(new Dictionary<string, string>(), cancellationToken);
        return (writer.Plan(document, environment, new ModelConvertOptions("glb"), cancellationToken), writer);
    }

    private static void Write(byte[] buffer, int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), value);
    }
}
