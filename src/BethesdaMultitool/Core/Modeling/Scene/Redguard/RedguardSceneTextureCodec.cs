using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Bounds pixel preparation for one whole Redguard map scene before the production codec allocates (cut-2 SCENE-3D
///     plan, slice S2): every TEXTURE record a placed mesh, flat or the terrain decodes is charged from its headers
///     before the decode, at the S1 rule (<c>Bs6SceneTextureCodec</c>): 16 bytes a pixel of every
///     frame (the decoder decodes all of a record's frames to return frame 0), 128 bytes a frame and 4 KiB a record,
///     against one scene-wide allowance (<see cref="RedguardSceneMemory.TextureWorkingAllowance" />). A charge past the
///     allowance is refused (<see cref="NotSupportedException" />), which the texture resolution reports as an
///     undecodable record on that one key, never silently. Inspection never calls this codec.
/// </summary>
internal sealed class RedguardSceneTextureCodec : IXnGineTextureCodec
{
    private readonly long _allowance;
    private readonly CancellationToken _cancellationToken;
    private readonly IXnGineTextureCodec _inner;

    /// <summary>Creates one scene-wide budget.</summary>
    /// <param name="inner">The actual pixel codec.</param>
    /// <param name="allowance">The scene-wide allowance in bytes.</param>
    /// <param name="cancellationToken">Cancels before header admission and around pixel operations.</param>
    public RedguardSceneTextureCodec(IXnGineTextureCodec inner, long allowance, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(allowance);
        _inner = inner;
        _allowance = allowance;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The bytes charged so far.</summary>
    public long ChargedBytes { get; private set; }

    /// <summary>The records admitted so far.</summary>
    public int Records { get; private set; }

    /// <summary>The charge of one record of the given size (see the type remarks).</summary>
    /// <param name="width">The record's width.</param>
    /// <param name="height">The record's height.</param>
    /// <param name="frames">The record's frame count.</param>
    /// <returns>The charge in bytes.</returns>
    /// <exception cref="InvalidDataException">The size or frame count is not positive.</exception>
    public static long Charge(int width, int height, int frames)
    {
        if (width <= 0 || height <= 0 || frames <= 0)
        {
            throw new InvalidDataException("A TEXTURE record has invalid dimensions or frame count.");
        }

        var pixels = checked((long)width * height * frames);
        return checked(pixels * 16 + frames * 128L + 4096);
    }

    /// <inheritdoc />
    public byte[] DecodeTextureRecordFrame0(ReadOnlySpan<byte> file, string name, int record, BethesdaGame game)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var headers = DaggerfallTextureFile.ReadHeaders(file, name);
        if (record < 0 || record >= headers.Records.Count)
        {
            throw new InvalidDataException("The TEXTURE record index is outside the file.");
        }

        var header = headers.Records[record];
        var charge = Charge(header.Width, header.Height, header.FrameCount);
        if (charge > _allowance - ChargedBytes)
        {
            throw new NotSupportedException(
                "TEXTURE pixel preparation exceeds the Redguard scene's texture allocation budget.");
        }

        ChargedBytes += charge;
        Records++;
        var decoded = _inner.DecodeTextureRecordFrame0(file, name, record, game);
        _cancellationToken.ThrowIfCancellationRequested();
        return decoded;
    }

    /// <inheritdoc />
    public byte[] DecodeBsiImageFrame0(byte[] entry, string name, int image)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException("Redguard scene textures are TEXTURE records; a BSI image is Battlespire's.");
    }

    /// <inheritdoc />
    public byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
        ReadOnlySpan<byte> transparency)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (width <= 0 || height <= 0 || (long)width * height != indices.Length ||
            (long)indices.Length * 16 > ChargedBytes)
        {
            throw new NotSupportedException("The PNG dimensions have no matching admitted TEXTURE pixel budget.");
        }

        var encoded = _inner.EncodeIndexedPng(width, height, indices, paletteRgb, transparency);
        _cancellationToken.ThrowIfCancellationRequested();
        return encoded;
    }
}
