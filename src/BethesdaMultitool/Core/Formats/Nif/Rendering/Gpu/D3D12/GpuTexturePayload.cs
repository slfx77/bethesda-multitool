using BethesdaMultitool.Core.Formats.Dds;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>The pixel format a GPU texture payload is uploaded in: uncompressed RGBA8 or a block-compressed BC variant.</summary>
internal enum GpuTexturePayloadFormat
{
    Rgba8,
    BC1,
    BC2,
    BC3,
    BC4,
    BC5,
    BC7,
    BC4S,
    BC5S
}

/// <summary>
///     How the shader decodes a normal-map sample. BC5 stores only X/Y; an SNORM SRV additionally
///     returns those channels already in [-1, 1], while UNORM/RGBA samples still need remapping.
/// </summary>
internal enum GpuNormalDecodeMode
{
    None = 0,
    Bc5ReconstructZ = 1,
    Bc5SignedReconstructZ = 2
}

/// <summary>
///     A texture ready for GPU upload: its format, dimensions, and full mip chain. For cubemaps
///     (<see cref="ArraySize" /> = 6) <see cref="MipLevels" /> holds the six faces' chains
///     face-major (face 0 mip 0..N, face 1 mip 0..N, …) — the same order as both the DDS file
///     layout and D3D12's subresource indexing (mip + arraySlice × mipLevels).
/// </summary>
internal sealed record GpuTexturePayload(
    GpuTexturePayloadFormat Format,
    int Width,
    int Height,
    IReadOnlyList<GpuTextureMipPayload> MipLevels,
    int ArraySize = 1)
{
    internal IReadOnlyList<BethesdaMultitool.Core.Assets.AssetSelectionReceipt> AssetReadReceipts { get; init; } = [];
    internal string? Derivation { get; init; }

    /// <summary>How many of the file's largest mips this payload leaves out.</summary>
    internal int OmittedMips { get; init; }

    /// <summary>The size of the file's largest mip, when the payload leaves it out.</summary>
    internal (int Width, int Height)? FileSize { get; init; }

    /// <summary>
    ///     Whether the source file stores its texels in an sRGB format (a DDS_HEADER_DXT10 dxgiFormat of 29, 72, 75,
    ///     78, 91, 93 or 99; <see cref="DdsStoredColorEncoding" />). Only a drawn Starfield layer stack reads it (B23):
    ///     the upload format and the SRV do not change.
    /// </summary>
    internal bool StoredSrgb { get; init; }

    public int MipCount => MipLevels.Count / Math.Max(ArraySize, 1);

    public bool IsCubemap => ArraySize == 6;

    public bool IsCompressed => Format != GpuTexturePayloadFormat.Rgba8;

    public GpuNormalDecodeMode NormalDecodeMode =>
        Format switch
        {
            GpuTexturePayloadFormat.BC5 => GpuNormalDecodeMode.Bc5ReconstructZ,
            GpuTexturePayloadFormat.BC5S => GpuNormalDecodeMode.Bc5SignedReconstructZ,
            _ => GpuNormalDecodeMode.None
        };

    public long ByteSize => MipLevels.Sum(static level => (long)level.Bytes.Length);

    /// <summary>The same single texture without its <paramref name="count" /> largest mips, sharing the remaining bytes.</summary>
    internal GpuTexturePayload WithoutLargestMips(int count) => count <= 0
        ? this
        : this with
        {
            Width = MipLevels[count].Width,
            Height = MipLevels[count].Height,
            MipLevels = MipLevels.Skip(count).ToArray(),
            OmittedMips = OmittedMips + count,
            FileSize = FileSize ?? (Width, Height)
        };

    /// <summary>
    ///     Managed storage retained by this payload, counting a shared encoded DDS only once.
    ///     Unlike upload bytes, this includes headers and any unused bytes in a retained array.
    /// </summary>
    internal long RetainedByteSize
    {
        get
        {
            long bytes = 0;
            for (var i = 0; i < MipLevels.Count; i++)
            {
                var level = MipLevels[i];
                var alreadyCounted = false;
                for (var previous = 0; previous < i; previous++)
                {
                    if (ReferenceEquals(level.StorageIdentity, MipLevels[previous].StorageIdentity))
                    {
                        alreadyCounted = true;
                        break;
                    }
                }
                if (!alreadyCounted)
                {
                    bytes += level.RetainedByteSize;
                }
            }
            return bytes;
        }
    }

    public int BytesPerBlock => Format switch
    {
        GpuTexturePayloadFormat.BC1 or GpuTexturePayloadFormat.BC4 or GpuTexturePayloadFormat.BC4S => 8,
        GpuTexturePayloadFormat.BC2 or GpuTexturePayloadFormat.BC3 or GpuTexturePayloadFormat.BC5
            or GpuTexturePayloadFormat.BC5S or GpuTexturePayloadFormat.BC7 => 16,
        _ => 0
    };

    /// <summary>Builds an uncompressed RGBA8 payload (with its mip chain) from an already-decoded texture.</summary>
    public static GpuTexturePayload FromRgba(DecodedTexture decoded)
    {
        var levels = new List<GpuTextureMipPayload>(decoded.MipCount);
        for (var i = 0; i < decoded.MipCount; i++)
        {
            var level = decoded.GetMipLevel(i);
            levels.Add(new GpuTextureMipPayload(
                level.Width,
                level.Height,
                level.Pixels));
        }

        return new GpuTexturePayload(
            GpuTexturePayloadFormat.Rgba8,
            decoded.Width,
            decoded.Height,
            levels);
    }
}
