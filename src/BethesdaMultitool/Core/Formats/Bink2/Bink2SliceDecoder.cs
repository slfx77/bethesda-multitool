// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 5.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Decodes the macroblocks of one slice, before the smoothing. A slice looks at nothing in the other
///     slices of its picture, so each has its own decoder and they can run at the same time.
/// </summary>
internal sealed class Bink2SliceDecoder
{
    private const int LumaBlocks = 4;
    private const int ChromaBlocks = 2;

    private readonly Bink2PictureLayout _layout;
    private readonly Bink2PictureState _state;
    private readonly Bink2SkipMasks _masks;
    private readonly Bink2IntraDecoder _intra = new();
    private readonly Bink2ResidueDecoder _residue = new();
    private readonly Bink2MotionCompensator _motion = new();
    private readonly Bink2BlockPattern[] _intraPatterns = new Bink2BlockPattern[Bink2Frame.PlaneCount];
    private readonly Bink2BlockPattern[] _residuePatterns = new Bink2BlockPattern[Bink2Frame.PlaneCount];
    private readonly Bink2MacroblockKind[] _kinds = new Bink2MacroblockKind[4];

    /// <summary>Makes a decoder for slices that write to the given state and masks.</summary>
    internal Bink2SliceDecoder(Bink2PictureLayout layout, Bink2PictureState state, Bink2SkipMasks masks)
    {
        _layout = layout;
        _state = state;
        _masks = masks;
    }

    /// <summary>Decodes a slice.</summary>
    /// <param name="picture">The picture's bytes, with the padding the bit reader needs after them.</param>
    /// <param name="header">The picture's header.</param>
    /// <param name="slice">Number of the slice.</param>
    /// <param name="current">The picture to write to.</param>
    /// <param name="reference">The previous picture, or null for a key frame.</param>
    /// <param name="cancellationToken">Stops the work between two rows of macroblocks.</param>
    /// <exception cref="InvalidDataException">The slice is damaged.</exception>
    internal void Decode(
        ReadOnlySpan<byte> picture,
        Bink2PictureHeader header,
        int slice,
        Bink2Frame current,
        Bink2Frame? reference,
        CancellationToken cancellationToken)
    {
        var bits = new Bink2BitReader(picture, header.GetSliceStart(slice), header.GetSliceEnd(slice));
        if (slice == 0 && header.HasSkipMasks)
        {
            _masks.Read(ref bits, header);
        }

        _intra.Start();
        _residue.Start();
        var firstRow = _layout.GetSliceStartRow(slice);
        var endRow = _layout.GetSliceEndRow(slice);
        for (var row = firstRow; row < endRow; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StartRow();
            for (var column = 0; column < _layout.MacroblockColumns; column++)
            {
                DecodeMacroblock(ref bits, header, row, column, row > firstRow, current, reference);
            }
        }

        bits.CheckEnd(slice);
    }

    private void StartRow()
    {
        _intraPatterns.AsSpan().Clear();
        _residuePatterns.AsSpan().Clear();
        _kinds[0] = Bink2MacroblockKind.Motion;
        _kinds[1] = Bink2MacroblockKind.MotionAndResidue;
        _kinds[2] = Bink2MacroblockKind.Copy;
        _kinds[3] = Bink2MacroblockKind.Intra;
    }

    private Bink2MacroblockKind ReadKind(ref Bink2BitReader bits)
    {
        if (bits.ReadFlag())
        {
            return _kinds[0];
        }

        var entry = 1;
        if (!bits.ReadFlag())
        {
            entry = 2 + bits.Read(1);
        }

        // The entry moves one place toward the front of the list.
        var kind = _kinds[entry];
        _kinds[entry] = _kinds[entry - 1];
        _kinds[entry - 1] = kind;
        return kind;
    }

    private void DecodeMacroblock(
        ref Bink2BitReader bits,
        Bink2PictureHeader header,
        int row,
        int column,
        bool hasAbove,
        Bink2Frame current,
        Bink2Frame? reference)
    {
        var stride = _layout.MacroblockColumns;
        var index = (row * stride) + column;
        var intraQuantizer = Bink2QuantizerReader.Predict(
            _state.IntraQuantizers, index, stride, column > 0, hasAbove);
        var residueQuantizer = Bink2QuantizerReader.Predict(
            _state.ResidueQuantizers, index, stride, column > 0, hasAbove);
        var kind = reference is null ? Bink2MacroblockKind.Intra : ReadKind(ref bits);
        if (reference is null || kind == Bink2MacroblockKind.Intra)
        {
            intraQuantizer = Bink2QuantizerReader.Read(ref bits, intraQuantizer);
            DecodeIntra(ref bits, header, row, column, hasAbove, intraQuantizer, current);
            if (reference is null)
            {
                Bink2VectorReader.StoreZero(_state, row, column);
            }
            else
            {
                Bink2VectorReader.StorePrediction(_state, row, column, hasAbove);
            }
        }
        else
        {
            ClearBlocks(row, column);
            if (kind == Bink2MacroblockKind.Copy)
            {
                Bink2VectorReader.StoreZero(_state, row, column);
                Bink2MotionCompensator.Copy(reference, current, row, column, _layout.IsHalfRow(row));
            }
            else
            {
                Bink2VectorReader.Read(ref bits, _state, row, column, hasAbove);
                _motion.Predict(reference, current, _state, row, column, header.UsesSignedVectorLimit);
            }

            if (kind == Bink2MacroblockKind.MotionAndResidue)
            {
                residueQuantizer = Bink2QuantizerReader.Read(ref bits, residueQuantizer);
                DecodeResidue(ref bits, header, row, column, residueQuantizer, current);
            }
        }

        _state.IntraQuantizers[index] = (byte)intraQuantizer;
        _state.ResidueQuantizers[index] = (byte)residueQuantizer;
    }

    private void DecodeIntra(
        ref Bink2BitReader bits,
        Bink2PictureHeader header,
        int row,
        int column,
        bool hasAbove,
        int quantizer,
        Bink2Frame current)
    {
        for (var plane = 0; plane < Bink2Frame.PlaneCount; plane++)
        {
            var pattern = plane == 0
                ? Bink2BlockPattern.ReadLuma(ref bits, _intraPatterns[plane], header.HasWideResidue)
                : Bink2BlockPattern.ReadChroma(ref bits, _intraPatterns[plane]);
            _intraPatterns[plane] = pattern;
            var blocks = plane == 0 ? LumaBlocks : ChromaBlocks;
            _intra.DecodePlane(
                ref bits,
                current[plane],
                _state.GetBlocks(plane),
                row * blocks,
                column * blocks,
                blocks,
                hasAbove,
                pattern,
                quantizer);
        }
    }

    private void DecodeResidue(
        ref Bink2BitReader bits,
        Bink2PictureHeader header,
        int row,
        int column,
        int quantizer,
        Bink2Frame current)
    {
        var luma = Bink2BlockPattern.ReadLuma(ref bits, _residuePatterns[0], header.HasWideResidue);
        _residuePatterns[0] = luma;
        _residue.DecodePlane(
            ref bits, header, current[0], row * LumaBlocks, column * LumaBlocks, LumaBlocks, luma, quantizer);
        if (!bits.ReadFlag())
        {
            _residuePatterns[1] = default;
            _residuePatterns[2] = default;
            return;
        }

        for (var plane = 1; plane < Bink2Frame.PlaneCount; plane++)
        {
            var pattern = Bink2BlockPattern.ReadChroma(ref bits, _residuePatterns[plane]);
            _residuePatterns[plane] = pattern;
            _residue.DecodePlane(
                ref bits,
                header,
                current[plane],
                row * ChromaBlocks,
                column * ChromaBlocks,
                ChromaBlocks,
                pattern,
                quantizer);
        }
    }

    private void ClearBlocks(int row, int column)
    {
        for (var plane = 0; plane < Bink2Frame.PlaneCount; plane++)
        {
            var blocks = plane == 0 ? LumaBlocks : ChromaBlocks;
            var stride = _layout.MacroblockColumns * blocks;
            var states = _state.GetBlocks(plane).AsSpan(((row * stride) + column) * blocks);
            for (var y = 0; y < blocks; y++)
            {
                states.Slice(y * stride, blocks).Clear();
            }
        }
    }
}
