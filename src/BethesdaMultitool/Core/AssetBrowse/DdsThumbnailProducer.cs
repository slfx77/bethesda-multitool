using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Persists only self-contained DDS/DDX thumbnails using exact readable-source provenance.</summary>
/// <remarks>The caller retains its source lease and runs this synchronous producer on a worker. A hit still
/// reads and hashes original bytes; only decoding and scaling are avoided. No source payload is persisted.
/// The identity is <see cref="PersistentThumbnailKey" />'s, under this producer's own recipe: <see cref="Recipe" /> for
/// a DDS, <see cref="DdxRecipe" /> for an Xbox 360 DDX, <see cref="Ps3Recipe" /> for a PlayStation 3 3PZO container and
/// <see cref="OblivionXboxRecipe" /> for an Oblivion Xbox 360 XDDO or XDDC. The decode is
/// <see cref="AssetTextureDecoding" />'s, the
/// preview pane's too, so a tile and the pane draw the same pixels; a DDX picture whose base level is approximate is
/// drawn with its label and never stored, so a later hit cannot lose the label.</remarks>
internal sealed class DdsThumbnailProducer
{
    /// <summary>The versioned decode-and-scale recipe in every DDS thumbnail identity.</summary>
    /// <remarks>
    ///     v3 uses Foundation BC2 colors and block-edge selectors. Original DDS and converted DDX tiles share the recipe.
    ///     v2 (2026-10-21): the decode is <see cref="AssetTextureDecoding" />: the decoder's new arms (32-bit RGB without an
    ///     alpha mask drawn opaque, 16-bit RGB by bit mask rounded to the nearest eight-bit value, luminance, signed RGBA8,
    ///     RGBA16 and a volume's first slice) and an Xbox 360 DDX relaid out by DDXConv before it. Only exact pictures are
    ///     stored. Every picture v1 stored decodes to the same pixels under v2 (v1 stored only what decoded then, and a
    ///     volume's base level is unchanged), so the bump costs one decode per stored tile and keeps the recipe naming
    ///     the route.
    /// </remarks>
    internal const string Recipe =
        "bmt-dds-thumbnail/v3;shared-bc2;AssetTextureDecoding(DdsTextureDecoder,DDXConv-relayout-then-DdsTextureDecoder);" +
        "exact-only-stored;first-surface;base-mip;frame-0;rgba8;whole-nearest-up;alpha-weighted-box-down";

    /// <summary>Gallery pictures retain native small pixels; fitted legacy callers keep their original recipe.</summary>
    internal const string NativePictureRecipe =
        "bmt-dds-thumbnail/v4;shared-bc2;AssetTextureDecoding(DdsTextureDecoder,DDXConv-relayout-then-DdsTextureDecoder);" +
        "exact-only-stored;first-surface;base-mip;frame-0;rgba8;native-small-no-upscale;alpha-weighted-box-down";

    private readonly ApplicationThumbnailCache? _cache;
    internal static DdsThumbnailProducer Uncached { get; } = new();

    private DdsThumbnailProducer() { }

    /// <summary>
    ///     The recipe of a tile decoded from an Xbox 360 DDX: <see cref="Recipe" />, the DDXConv build that relaid it out
    ///     (<see cref="NifModelTextureSource.DdxConvVersion" />, whose informational version carries the submodule's
    ///     commit, for example <c>1.0.0+ef1ca649...</c>), and the version of the DDX gate's checks
    ///     (<see cref="NifDdxGate.RulesVersion" />) with the base-level reading this gallery applies to them, which decide
    ///     that a picture is exact enough to store. A converter or gate change therefore decodes every stored DDX tile
    ///     again instead of serving pixels the new build would draw, or label, differently.
    /// </summary>
    internal static string DdxRecipe { get; } =
        DdxRecipeFor(NifModelTextureSource.DdxConvVersion, NifDdxGate.RulesVersion);

    /// <summary>Thumbnail identity for Skyrim's version-five stream layout and mip reconstruction.</summary>
    internal static string SkyrimXboxRecipe { get; } = DdxRecipe + ";skyrim-xbox-ddx-v5/2";

    /// <summary>
    ///     The recipe of a tile decoded from a PlayStation 3 3PZO container: <see cref="Recipe" /> and the rebuild
    ///     rule's version (<see cref="Ps3TextureContainer.RebuildVersion" />). Before this recipe a 3PZO tile was keyed
    ///     under <see cref="Recipe" /> and decoded to nothing, so nothing was stored for it; under its own identity no
    ///     entry keyed the old way, and none a later rebuild rule leaves behind, is ever served for a 3PZO. DDS and DDX
    ///     keys are unchanged, so no stored DDS or DDX tile is decoded again.
    /// </summary>
    internal static string Ps3Recipe { get; } = Recipe + ";ps3-3pzo(" + Ps3TextureContainer.RebuildVersion + ")";

    /// <summary>
    ///     The recipe of a tile decoded from an Oblivion Xbox 360 XDDO or XDDC: <see cref="Recipe" /> and the rebuild
    ///     rule's version (<see cref="OblivionXboxTextureContainer.RebuildVersion" />). Before this recipe such a tile
    ///     was declined and nothing was stored for it; under its own identity no entry a later rebuild rule leaves
    ///     behind is ever served. DDS, DDX and 3PZO keys are unchanged.
    /// </summary>
    internal static string OblivionXboxRecipe { get; } =
        Recipe + ";oblivion-xbox-xddo-xddc(" + OblivionXboxTextureContainer.RebuildVersion + ")";

    /// <summary>Retains optional shared storage without opening, creating or reading a directory.</summary>
    /// <param name="cache">The application's shared 512 MiB default owner, or an explicitly configured test owner.</param>
    internal DdsThumbnailProducer(ApplicationThumbnailCache cache) =>
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));

    /// <summary>The DDX recipe for a given converter build and gate rules (<see cref="DdxRecipe" /> is the live one).</summary>
    /// <param name="converter">The DDXConv build, as <see cref="NifModelTextureSource.DdxConvVersion" /> names it.</param>
    /// <param name="gateRules">The DDX gate's rule version, as <see cref="NifDdxGate.RulesVersion" /> names it.</param>
    /// <returns>The recipe.</returns>
    internal static string DdxRecipeFor(string converter, string gateRules)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(converter);
        ArgumentException.ThrowIfNullOrWhiteSpace(gateRules);
        return Recipe + ";ddx(" + converter + ";" + gateRules + ";base-level-verdict)";
    }

    /// <summary>Reads the actual winning bytes once, then loads or produces their exact thumbnail.</summary>
    /// <param name="session">The exact session retained by the browser until this worker drains.</param>
    /// <param name="node">A real merged-VFS DDS/DDX path occurrence from that session.</param>
    /// <param name="cellPixels">The existing maximum pixel edge passed to ThumbnailScaler.</param>
    /// <param name="deviceScale">Captured finite positive presentation scale, included in the recipe identity.</param>
    /// <param name="cancellationToken">The caller/source lifetime; cancellation never becomes a cache miss.</param>
    /// <param name="cacheHit">True only when fresh pixels came from persistent storage, for scoped diagnostics.</param>
    /// <returns>The existing decoded/scaled result, or null for an unavailable/unsupported primary.</returns>
    internal RgbaThumbnail? TryRender(AssetBrowseSession session, AssetNode node, int cellPixels,
        double deviceScale, CancellationToken cancellationToken, out bool cacheHit) =>
        TryRender(session, node, cellPixels, deviceScale, cancellationToken, out cacheHit, out _);

    /// <summary>
    ///     Renders exactly as the shorter overload does and also describes the texture from the bytes it
    ///     read: a plain <c>DDS </c> header states the full size at its fixed offsets, and a DDX header in its
    ///     fetch constant, so a cache hit can be described without decoding. An unreadable header leaves the
    ///     description null.
    /// </summary>
    /// <param name="imageInfo">The texture's full stored size with one frame, or null when unknown.</param>
    internal RgbaThumbnail? TryRender(AssetBrowseSession session, AssetNode node, int cellPixels,
        double deviceScale, CancellationToken cancellationToken, out bool cacheHit, out AssetImageInfo? imageInfo)
    {
        var result = Render(session, node, cellPixels, deviceScale, cancellationToken);
        cacheHit = result.CacheHit;
        imageInfo = result.ImageInfo;
        return result.Thumbnail;
    }

    /// <summary>
    ///     Reads the actual winning bytes once, then loads or produces their thumbnail, and reports everything its tile
    ///     shows: the picture, the texture's stored size, the label of an approximate DDX picture, or the stated reason a
    ///     texture has no picture (a decline, which keeps the tile's glyph, or a failed conversion).
    /// </summary>
    /// <param name="session">The exact session retained by the browser until this worker drains.</param>
    /// <param name="node">
    ///     A real merged-VFS texture occurrence from that session that takes the texture decode
    ///     (<see cref="AssetImageDecoding.TakesTextureDecode" />).
    /// </param>
    /// <param name="cellPixels">The existing maximum pixel edge passed to ThumbnailScaler.</param>
    /// <param name="deviceScale">Captured finite positive presentation scale, included in the recipe identity.</param>
    /// <param name="cancellationToken">The caller/source lifetime; cancellation never becomes a cache miss.</param>
    /// <param name="preserveNativePicturePixels">Leaves a small decoded picture at its original dimensions.</param>
    /// <returns>The tile's result; <see cref="AssetThumbnailResult.None" /> when the bytes cannot be read.</returns>
    internal AssetThumbnailResult Render(AssetBrowseSession session, AssetNode node, int cellPixels,
        double deviceScale, CancellationToken cancellationToken, bool preserveNativePicturePixels = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellPixels);
        if (!double.IsFinite(deviceScale) || deviceScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deviceScale));
        }
        cancellationToken.ThrowIfCancellationRequested();
        var root = node;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }
        if (!ReferenceEquals(root, session.Root) || !AssetImageDecoding.TakesTextureDecode(node))
        {
            throw new ArgumentException("The thumbnail is not a texture occurrence from this source tree.", nameof(node));
        }
        var read = TryRead(session.FileSystem, node.VirtualPath);
        cancellationToken.ThrowIfCancellationRequested();
        if (read is null)
        {
            return AssetThumbnailResult.None;
        }
        var imageInfo = Describe(read.Data);
        // A DDX tile's pixels come from DDXConv and whether it is stored at all from the DDX gate, so its identity names
        // both; a PS3 3PZO tile's identity names the rebuild rule; a DDS keeps the plain recipe.
        var recipe = RecipeFor(read.Data);
        if (preserveNativePicturePixels)
        {
            // Keep every format-specific decoder/converter/gate suffix, but never reuse pre-enlarged pixels.
            recipe = NativePictureRecipe + recipe[Recipe.Length..];
        }
        var key = _cache is null ? null : PersistentThumbnailKey.TryCreate(recipe, session.SourcePath, node.VirtualPath, read, cellPixels,
            deviceScale);
        cancellationToken.ThrowIfCancellationRequested();
        var storage = key is null ? null : _cache?.TryOpen(cancellationToken);
        if (storage is not null && key is not null && storage.TryRead(key, cancellationToken) is { } cached)
        {
            var result = new RgbaThumbnail(cached.Width, cached.Height, cached.Pixels.ToArray());
            cancellationToken.ThrowIfCancellationRequested();
            return new AssetThumbnailResult(result, imageInfo, null, null, true);
        }
        var decoded = TryDecode(read.Data, cellPixels, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (decoded.Declined)
        {
            return new AssetThumbnailResult(null, imageInfo, null, decoded.Diagnostic, false) { Declined = true };
        }
        if (decoded.Texture is not { Width: > 0, Height: > 0 } texture)
        {
            return new AssetThumbnailResult(null, imageInfo, null, decoded.Diagnostic, false);
        }
        var thumbnail = ThumbnailScaler.Fit(
            new RgbaThumbnail(texture.Width, texture.Height, texture.Pixels), cellPixels,
            allowUpscale: !preserveNativePicturePixels);
        cancellationToken.ThrowIfCancellationRequested();
        if (storage is not null && key is not null && decoded.ApproximationReason is null)
        {
            storage.TryStore(key, new DecodedImage(thumbnail.Width, thumbnail.Height, thumbnail.Rgba),
                cancellationToken);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new AssetThumbnailResult(thumbnail, imageInfo, null, decoded.Diagnostic, false);
    }

    /// <summary>
    ///     The recipe a texture's bytes are keyed under: a DDX's, a PS3 3PZO's, an Oblivion Xbox 360 container's, else
    ///     the DDS recipe.
    /// </summary>
    private static string RecipeFor(ReadOnlySpan<byte> bytes)
    {
        if (AssetTextureDecoding.IsDdx(bytes))
        {
            return DdxConverter.IsXboxVersionFive(bytes) ? SkyrimXboxRecipe : DdxRecipe;
        }

        if (AssetTextureDecoding.IsPs3Container(bytes))
        {
            return Ps3Recipe;
        }

        return AssetTextureDecoding.IsOblivionXboxContainer(bytes) ? OblivionXboxRecipe : Recipe;
    }

    /// <summary>Preserves first-readable VFS resolution without substituting stat metadata or a second payload read.</summary>
    /// <param name="fileSystem">The retained source filesystem.</param>
    /// <param name="path">The original requested occurrence path.</param>
    /// <returns>Detached bytes with actual winning-layer metadata, or null under the existing read-failure policy.</returns>
    private static GameFileReadResult? TryRead(IGameFileSystem fileSystem, string path)
    {
        try
        {
            // This is the existing representable byte-array ceiling, not a thumbnail memory budget.
            // A smaller read cap could incorrectly fall through a large upper override to another layer.
            return fileSystem.TryReadAllBytesBounded(path, int.MaxValue);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Uses the shared texture decode, the preview pane's; a DDS, a DDX (or one it declines), a rebuilt PlayStation
    ///     3 or Oblivion Xbox 360 container.
    /// </summary>
    /// <param name="bytes">The same exact bytes represented by the optional storage key.</param>
    /// <param name="cellPixels">Maximum thumbnail edge for the first surface.</param>
    /// <param name="cancellationToken">The tile's token, which the DDX conversion's judgement observes.</param>
    /// <returns>The decode, or nothing under the gallery's existing failure policy.</returns>
    private static AssetTextureDecode TryDecode(byte[] bytes, int cellPixels, CancellationToken cancellationToken)
    {
        try
        {
            return AssetTextureDecoding.Decode(bytes, cancellationToken,
                new DdsThumbnailSurface(cellPixels, cancellationToken).Decode);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException or ArgumentException)
        {
            return AssetTextureDecode.None;
        }
    }

    /// <summary>
    ///     The full size a texture's header states without decoding: a plain DDS header (height at +12, width at +16,
    ///     little-endian), else a PlayStation 3 3PZO header (the same fields big-endian, at +20 and +24), else an
    ///     Oblivion Xbox 360 container's first texture's fetch constant (<see cref="OblivionXboxTextureContainer" />),
    ///     else an Xbox 360 DDX header's fetch constant (<see cref="NifDdxHeader" />); null for anything else.
    /// </summary>
    private static AssetImageInfo? Describe(byte[] data)
    {
        if (DescribeDdsHeader(data) is { } dds)
        {
            return dds;
        }

        if (Ps3TextureContainer.TryReadSize(data, out var width, out var height))
        {
            return AssetImageInfo.Single(width, height);
        }

        if (OblivionXboxTextureContainer.TryReadSize(data, out width, out height))
        {
            return AssetImageInfo.Single(width, height);
        }

        return NifDdxHeader.TryRead(data, out var header, out _) ? AssetImageInfo.Single(header.Width, header.Height) : null;
    }

    /// <summary>
    ///     The full size a plain DDS header states (height at +12, width at +16, little-endian), or null
    ///     when the bytes do not open with the DDS magic or are too short to hold those fields.
    /// </summary>
    private static AssetImageInfo? DescribeDdsHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length < 20 || data[0] != (byte)'D' || data[1] != (byte)'D' || data[2] != (byte)'S' || data[3] != (byte)' ')
        {
            return null;
        }
        var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        return width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue
            ? null
            : AssetImageInfo.Single((int)width, (int)height);
    }
}
