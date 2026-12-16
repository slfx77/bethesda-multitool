// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 2, 3 and 13.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Decodes the pictures of a Bink 2 movie in their order. Two pictures are kept: the last decoded one,
///     which the next is predicted from, and the one being written. After a damaged picture only a key
///     frame can be decoded. An object serves one caller at a time; inside, the slices of a picture and the
///     bands of its smoothing run on several threads.
/// </summary>
internal sealed class Bink2PictureDecoder
{
    private const int RowsPerBand = 2;

    private readonly Bink2PictureLayout _layout;
    private readonly Bink2PictureHeader _header;
    private readonly Bink2SkipMasks _masks;
    private readonly Bink2SliceDecoder[] _slices;
    private readonly Bink2PictureSmoother _smoother;
    private readonly Bink2ParallelRunner _runner = new();
    private readonly Action<int> _decodeSlice;
    private readonly Action<int> _smoothBand;

    private byte[] _input = [];
    private Bink2Frame _shown;
    private Bink2Frame _next;
    private bool _isKeyFrame;
    private CancellationToken _cancellationToken;

    /// <summary>Makes a decoder for a movie.</summary>
    /// <exception cref="NotSupportedException">The movie uses a feature that is not supported.</exception>
    /// <exception cref="InvalidDataException">The picture size cannot be decoded.</exception>
    internal Bink2PictureDecoder(Bink2VideoFormat format)
    {
        Format = format;
        _layout = new Bink2PictureLayout(format);
        _header = new Bink2PictureHeader(_layout.SliceCount);
        _masks = new Bink2SkipMasks(_layout);
        State = new Bink2PictureState(_layout);
        _slices = new Bink2SliceDecoder[_layout.SliceCount];
        for (var i = 0; i < _slices.Length; i++)
        {
            _slices[i] = new Bink2SliceDecoder(_layout, State, _masks);
        }

        _smoother = new Bink2PictureSmoother(State, _masks);
        _shown = new Bink2Frame(_layout);
        _next = new Bink2Frame(_layout);
        _decodeSlice = DecodeSlice;
        _smoothBand = SmoothBand;
    }

    /// <summary>The header facts the decoder was made for.</summary>
    internal Bink2VideoFormat Format { get; }

    /// <summary>Width of the picture in pixels.</summary>
    internal int Width => _layout.Width;

    /// <summary>Height of the picture in pixels.</summary>
    internal int Height => _layout.Height;

    /// <summary>Samples of each chroma plane in a row of the picture.</summary>
    internal int ChromaWidth => (_layout.Width + 1) / 2;

    /// <summary>Rows of each chroma plane in the picture.</summary>
    internal int ChromaHeight => (_layout.Height + 1) / 2;

    /// <summary>Distance between two rows of the luma plane.</summary>
    internal int LumaStride => _shown[0].Stride;

    /// <summary>Distance between two rows of a chroma plane.</summary>
    internal int ChromaStride => _shown[1].Stride;

    /// <summary>
    ///     True when the planes hold the last decoded picture, which the next one can refer to. False before
    ///     the first picture, after <see cref="Reset" /> and after a picture that failed.
    /// </summary>
    internal bool HasPicture { get; private set; }

    /// <summary>The luma plane of the last decoded picture. It is valid until the next call.</summary>
    internal ReadOnlySpan<byte> Luma => GetPlane(0);

    /// <summary>The Cr plane of the last decoded picture.</summary>
    internal ReadOnlySpan<byte> Cr => GetPlane(1);

    /// <summary>The Cb plane of the last decoded picture.</summary>
    internal ReadOnlySpan<byte> Cb => GetPlane(2);

    /// <summary>What the macroblocks of the last picture left behind, for checks against traces.</summary>
    internal Bink2PictureState State { get; }

    /// <summary>Forgets the last picture, before a jump to another place of the movie.</summary>
    internal void Reset()
    {
        HasPicture = false;
    }

    /// <summary>Decodes a picture.</summary>
    /// <param name="picture">The picture's bytes: a frame without its sound packets.</param>
    /// <param name="keyFrame">True when the offset table marks the frame as a key frame.</param>
    /// <param name="cancellationToken">
    ///     Stops the work. A picture that was begun then counts as failed; one that was not changes nothing.
    /// </param>
    /// <exception cref="InvalidDataException">
    ///     The picture is damaged, or it needs the previous picture and there is none.
    /// </exception>
    internal void Decode(ReadOnlyMemory<byte> picture, bool keyFrame, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!keyFrame && !HasPicture)
        {
            throw new InvalidDataException(
                "The picture refers to the one before it, which is missing or damaged. Decode a key frame first.");
        }

        HasPicture = false;
        _header.Read(picture.Span);
        CopyInput(picture.Span);
        _masks.Clear();
        _isKeyFrame = keyFrame;
        _cancellationToken = cancellationToken;
        _runner.Run(_layout.SliceCount, _decodeSlice);
        Smooth();
        (_shown, _next) = (_next, _shown);
        HasPicture = true;
    }

    private ReadOnlySpan<byte> GetPlane(int plane)
    {
        if (!HasPicture)
        {
            throw new InvalidOperationException("The decoder has no picture.");
        }

        return _shown[plane].Samples;
    }

    private void CopyInput(ReadOnlySpan<byte> picture)
    {
        var length = picture.Length + Bink2BitReader.Padding;
        if (_input.Length < length)
        {
            _input = new byte[length + (length / 2)];
        }

        picture.CopyTo(_input);
        _input.AsSpan(picture.Length, Bink2BitReader.Padding).Clear();
    }

    private void DecodeSlice(int slice) =>
        _slices[slice].Decode(_input, _header, slice, _next, _isKeyFrame ? null : _shown, _cancellationToken);

    private void Smooth()
    {
        var rows = _layout.MacroblockRows;
        _runner.Run((rows + RowsPerBand - 1) / RowsPerBand, _smoothBand);
        for (var row = RowsPerBand; row < rows; row += RowsPerBand)
        {
            _smoother.SmoothBandBorder(_next, _header, row);
        }
    }

    private void SmoothBand(int band)
    {
        var first = band * RowsPerBand;
        _smoother.SmoothBand(_next, _header, first, Math.Min(first + RowsPerBand, _layout.MacroblockRows));
    }
}
