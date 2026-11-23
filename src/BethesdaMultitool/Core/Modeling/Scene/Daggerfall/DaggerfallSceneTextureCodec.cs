using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Bounds pixel preparation for one distinct placed mesh or flat sprite of a Daggerfall scene before the production
///     codec allocates (the Battlespire scene's <c>Bs6SceneTextureCodec</c> rule, applied to TEXTURE records): a record is
///     charged from its headers alone, 16 bytes per pixel over every frame (the decoder decodes all of a record's frames),
///     128 bytes per frame and 4 KiB per record, against <see cref="DaggerfallSceneMemory.TextureWorkingAllowance" />, and
///     a PNG is encoded only for indices the budget admitted. Inspection never calls this codec.
/// </summary>
/// <remarks>
///     Measured (receipt <c>bounds_retail.json</c>): the largest charge of one RDB-placed mesh is 868,864 bytes and of one
///     flat sprite 1,201,216, so the 4 MiB allowance refuses nothing on retail. Daggerfall has no BSI images; a BSI request
///     is refused.
/// </remarks>
internal sealed class DaggerfallSceneTextureCodec : IXnGineTextureCodec
{
    private readonly CancellationToken _cancellationToken;
    private readonly IXnGineTextureCodec _inner;
    private long _chargedBytes;

    /// <summary>Creates one codec budget for one distinct placed source document.</summary>
    /// <param name="inner">The actual pixel codec.</param>
    /// <param name="cancellationToken">Cancels before header admission or pixel operations.</param>
    public DaggerfallSceneTextureCodec(IXnGineTextureCodec inner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The pixel-preparation charge of one record (see the type remarks).</summary>
    /// <param name="width">The record's width.</param>
    /// <param name="height">The record's height.</param>
    /// <param name="frames">The record's frame count.</param>
    /// <returns>The charge in bytes.</returns>
    public static long Charge(int width, int height, int frames)
    {
        return checked((long)width * height * frames * 16 + (long)frames * 128 + 4096);
    }

    /// <inheritdoc />
    public byte[] DecodeTextureRecordFrame0(ReadOnlySpan<byte> file, string name, int record, BethesdaGame game)
        => DecodeTextureRecordFrame0(file, name, record, game, out _);

    internal byte[] DecodeTextureRecordFrame0(ReadOnlySpan<byte> file, string name, int record, BethesdaGame game,
        out DaggerfallTextureRecordHeader header)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var headers = DaggerfallTextureFile.ReadHeaders(file, name);
        if (record < 0 || record >= headers.Records.Count)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' holds {headers.Records.Count} records; record {record} does not exist."));
        }

        header = headers.Records[record];
        if (header.Width <= 0 || header.Height <= 0 || header.FrameCount <= 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' record {record} declares no drawable frame ({header.Width}x{header.Height}, {header.FrameCount} frames)."));
        }

        var charge = Charge(header.Width, header.Height, header.FrameCount);
        if (charge > DaggerfallSceneMemory.TextureWorkingAllowance - _chargedBytes)
        {
            throw new NotSupportedException("TEXTURE pixel preparation exceeds the scene texture allocation budget.");
        }

        _chargedBytes += charge;
        var decoded = _inner.DecodeTextureRecordFrame0(file, name, record, game);
        _cancellationToken.ThrowIfCancellationRequested();
        return decoded;
    }

    /// <inheritdoc />
    public byte[] DecodeBsiImageFrame0(byte[] entry, string name, int image)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException("Daggerfall scene textures are TEXTURE records; a BSI image is never decoded.");
    }

    /// <inheritdoc />
    public byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
        ReadOnlySpan<byte> transparency)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (width <= 0 || height <= 0 || (long)width * height != indices.Length ||
            (long)indices.Length * 16 > _chargedBytes)
        {
            throw new NotSupportedException("The PNG dimensions have no matching admitted TEXTURE pixel budget.");
        }

        var encoded = _inner.EncodeIndexedPng(width, height, indices, paletteRgb, transparency);
        _cancellationToken.ThrowIfCancellationRequested();
        return encoded;
    }
}
