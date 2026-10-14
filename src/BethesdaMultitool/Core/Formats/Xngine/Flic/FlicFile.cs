// Ported from OpenTESArena (MIT License), https://github.com/afritz1/OpenTESArena
//   OpenTESArena/src/Assets/FLCFile.cpp / FLCFile.h. License texts are collected centrally in
//   THIRD_PARTY_LICENSES.
//
// Divergence from the reference: every read here is bounds-checked and reports an
// InvalidDataException naming the file. The reference walks the chunk data with raw pointers and
// no length guards because it only ever opens shipped assets; this decoder is reachable from the
// CLI with arbitrary input.
//
// A second divergence: the reference reads every COLOR_256 chunk as one whole 256-entry palette and
// never looks at its packet fields. Here the packets are walked as the format defines them (skip,
// count, colors) over the palette in force, because the Arena CD's NCAA and Delta-V demos write
// partial updates that the whole-palette reading cannot decode (see ApplyPalettePackets).

using System.Buffers.Binary;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Xngine.Flic;

/// <summary>
///     An Autodesk Animator FLIC animation — the <c>.FLC</c> and <c>.CEL</c> cutscenes and
///     animated menus used by the XnGine-era games (Arena's intro, endings and class portraits;
///     Daggerfall and Battlespire reuse the format).
///     <para>
///         A 128-byte header is followed by frame blocks, each holding typed chunks. Only three
///         chunk types carry picture data in these games: a palette update (all 256 entries, or
///         runs of them), a whole-frame RLE image, and a delta against the previous frame. Because
///         delta frames mutate a running image and palette updates a running palette, a FLIC must
///         be decoded from the start; there is no random access to frame N.
///     </para>
/// </summary>
internal sealed class FlicFile
{
    /// <summary>Bytes in the FLIC file header.</summary>
    public const int HeaderLength = 128;

    /// <summary>Magic for the 8-bit FLC variant, the only one these games ship.</summary>
    public const ushort FlcMagic = 0xAF12;

    /// <summary>Magic for the older, smaller FLI variant — recognized so it can be rejected clearly.</summary>
    public const ushort FliMagic = 0xAF11;

    private const ushort FrameTypeChunk = 0xF1FA;
    private const ushort PrefixChunk = 0xF100;

    private const ushort ChunkColor256 = 4;
    private const ushort ChunkDeltaFlc = 7;
    private const ushort ChunkByteRun = 15;

    private const int FrameHeaderLength = 16;
    private const int ChunkHeaderLength = 6;

    private FlicFile(
        string name,
        int width,
        int height,
        uint millisecondsPerFrame,
        int declaredFrameCount,
        int frameCount,
        IReadOnlyList<FlicFrame> frames)
    {
        Name = name;
        Width = width;
        Height = height;
        MillisecondsPerFrame = millisecondsPerFrame;
        DeclaredFrameCount = declaredFrameCount;
        FrameCount = frameCount;
        Frames = frames;
    }

    /// <summary>
    ///     Frame count as stated in the header. <see cref="Frames" /> should match it: the file
    ///     stores one extra block for the loop-back frame, which is dropped.
    /// </summary>
    public int DeclaredFrameCount { get; }

    /// <summary>Logical file name this animation was parsed from.</summary>
    public string Name { get; }

    /// <summary>Frame width in pixels — 320 for every Arena animation.</summary>
    public int Width { get; }

    /// <summary>Frame height in pixels — 200 for every Arena animation.</summary>
    public int Height { get; }

    /// <summary>Frame duration, from the header's millisecond delay.</summary>
    public double SecondsPerFrame => MillisecondsPerFrame / 1000.0;

    /// <summary>The original unsigned millisecond delay, without floating-point conversion.</summary>
    public uint MillisecondsPerFrame { get; }

    /// <summary>Every decoded display frame, each already paired with the palette in force when it was drawn.</summary>
    public IReadOnlyList<FlicFrame> Frames { get; }

    /// <summary>Display frames in the whole animation, the loop-back block excluded: <see cref="Frames" />' count.</summary>
    public int FrameCount { get; }

    /// <summary>Total running time.</summary>
    public double DurationSeconds => FrameCount * SecondsPerFrame;

    /// <summary>True when the header carries a recognized FLIC magic.</summary>
    public static bool IsFlic(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 6)
        {
            return false;
        }

        var magic = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        return magic is FlcMagic or FliMagic;
    }

    /// <summary>Decodes every frame of a FLIC.</summary>
    public static FlicFile Parse(ReadOnlySpan<byte> bytes, string name) => ParseCore(bytes, name, null, default);

    /// <summary>Decodes only the explicitly supported media profile within preallocation limits.</summary>
    /// <param name="bytes">Borrowed encoded bytes, stable until this synchronous call returns.</param>
    /// <param name="name">Source label used in diagnostics.</param>
    /// <param name="limits">Encoded, canvas, actual frame-block and decoded allocation admission limits.</param>
    /// <param name="cancellationToken">Cancels frame, chunk, row and packet work before return.</param>
    /// <returns>Detached indexed frames; no encoded input is retained.</returns>
    internal static FlicFile ParseBounded(ReadOnlySpan<byte> bytes, string name, FlicDecodeLimits limits,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        return ParseCore(bytes, name, limits, cancellationToken);
    }

    /// <summary>Shares the existing codec while optional admission checks protect the media adapter.</summary>
    /// <remarks>Every frame block is decoded, so strict limits always see every block.</remarks>
    private static FlicFile ParseCore(ReadOnlySpan<byte> bytes, string name, FlicDecodeLimits? limits,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (limits is not null && bytes.Length > limits.MaximumEncodedBytes)
        {
            throw new NotSupportedException($"'{name}' exceeds its encoded FLC byte limit.");
        }
        if (bytes.Length < HeaderLength)
        {
            throw new InvalidDataException($"'{name}' is too small to be a FLIC ({bytes.Length} bytes).");
        }

        var magic = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        if (magic == FliMagic)
        {
            throw new NotSupportedException(
                $"'{name}' is an FLI (0x{FliMagic:X4}); only the FLC variant (0x{FlcMagic:X4}) is supported. " +
                "No XnGine-era game ships FLI.");
        }

        if (magic != FlcMagic)
        {
            throw new InvalidDataException(
                $"'{name}' is not a FLIC: magic 0x{magic:X4}, expected 0x{FlcMagic:X4}.");
        }

        var declaredFrames = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[10..]);
        var depth = BinaryPrimitives.ReadUInt16LittleEndian(bytes[12..]);
        var speed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);

        if (width <= 0 || height <= 0)
        {
            throw new InvalidDataException($"'{name}' declares an empty frame ({width}x{height}).");
        }

        if (depth != 8)
        {
            throw new NotSupportedException($"'{name}' is {depth}-bit; FLIC picture data is 8-bit indexed.");
        }

        long admittedBytes = 0;
        if (limits is not null)
        {
            if (speed == 0)
            {
                throw new NotSupportedException($"'{name}' has no positive FLC millisecond delay.");
            }
            if (declaredFrames == 0 || declaredFrames >= limits.MaximumFrameBlocks ||
                (long)width * height > limits.MaximumCanvasPixels)
            {
                throw new NotSupportedException($"'{name}' exceeds its FLC frame or canvas limit.");
            }
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != bytes.Length)
            {
                throw new InvalidDataException($"'{name}' has a mismatched FLC encoded length.");
            }
            // Reserve the working index canvas and the adapter's one RGBA conversion buffer.
            AdmitBytes(ref admittedBytes, (long)width * height * 5, limits, name);
        }

        // The running frame: whole-frame chunks replace it, delta chunks patch it in place.
        var canvas = new byte[width * height];
        var frames = new List<FlicFrame>();
        var blocks = 0;
        Palette? palette = null;

        // The colors in force. A palette chunk rewrites runs of entries in place, so like the canvas
        // they carry over from block to block; the flags record which entries some chunk has written.
        var paletteRgb = new byte[Palette.RgbByteCount];
        var paletteWritten = new bool[Palette.EntryCount];

        var offset = HeaderLength;
        while (offset + FrameHeaderLength <= bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var frameSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
            var frameType = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 4)..]);
            var chunkCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 6)..]);

            if (frameSize < FrameHeaderLength || frameSize > bytes.Length - offset)
            {
                throw new InvalidDataException(
                    $"'{name}' has a frame at {offset} claiming {frameSize} bytes, which does not fit the file.");
            }

            switch (frameType)
            {
                case FrameTypeChunk:
                {
                    if (limits is not null)
                    {
                        if (frames.Count >= limits.MaximumFrameBlocks)
                        {
                            throw new NotSupportedException($"'{name}' exceeds its actual FLC frame-block limit.");
                        }
                        if (BinaryPrimitives.ReadUInt64LittleEndian(bytes[(offset + 8)..]) != 0)
                        {
                            throw new NotSupportedException($"'{name}' uses unsupported frame-header extension metadata.");
                        }
                        AdmitBytes(ref admittedBytes, canvas.Length, limits, name);
                    }
                    var chunkOffset = offset + FrameHeaderLength;
                    for (var i = 0; i < chunkCount; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (chunkOffset + ChunkHeaderLength > offset + frameSize)
                        {
                            throw new InvalidDataException($"'{name}' has a frame whose chunks overrun it.");
                        }

                        var chunkSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[chunkOffset..]);
                        var chunkType = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(chunkOffset + 4)..]);
                        if (chunkSize < ChunkHeaderLength || chunkSize > bytes.Length - chunkOffset ||
                            (limits is not null && chunkSize > offset + frameSize - chunkOffset))
                        {
                            throw new InvalidDataException(
                                $"'{name}' has a chunk of type {chunkType} claiming {chunkSize} bytes, past end of file.");
                        }

                        var data = bytes.Slice(chunkOffset + ChunkHeaderLength, chunkSize - ChunkHeaderLength);
                        switch (chunkType)
                        {
                            case ChunkColor256:
                                if (limits is not null)
                                {
                                    AdmitBytes(ref admittedBytes, Palette.EntryCount * 4, limits, name);
                                }
                                ApplyPalettePackets(data, paletteRgb, paletteWritten, name, limits is not null);
                                palette = Palette.FromRgb8(paletteRgb);
                                break;
                            case ChunkByteRun:
                                DecodeFullFrame(data, canvas, width, height, name, limits is not null, cancellationToken);
                                break;
                            case ChunkDeltaFlc:
                                DecodeDeltaFrame(data, canvas, width, height, name, limits is not null, cancellationToken);
                                break;
                            case 18: // Known non-display postage-stamp thumbnail, not a picture update.
                                break;
                            default:
                                if (limits is not null)
                                {
                                    throw new NotSupportedException($"'{name}' has unsupported FLC picture chunk {chunkType}.");
                                }
                                break;
                        }

                        chunkOffset += chunkSize;
                    }

                    // One frame block is one displayed frame, whether or not it changed the
                    // picture. Blocks that carry only a palette (or nothing at all) hold the
                    // previous image and still occupy their slot in time — 8 of KING.FLC's 90
                    // frames are like this, and skipping them would shorten the animation.
                    frames.Add(NewFrame(canvas, width, height, palette, name));
                    blocks++;
                    break;
                }

                case PrefixChunk:
                    // A .CEL prefix block holds authoring metadata, never picture data.
                    break;

                default:
                    throw new InvalidDataException($"'{name}' has an unrecognized frame type 0x{frameType:X4}.");
            }

            offset += frameSize;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (limits is not null && (offset != bytes.Length || frames.Count != declaredFrames + 1))
        {
            throw new InvalidDataException($"'{name}' needs its declared display blocks and one loop-back block.");
        }

        if (blocks == 0)
        {
            throw new InvalidDataException($"'{name}' contains no picture chunks.");
        }

        // A FLIC always stores one more frame block than its header declares: the extra one is a
        // delta back to frame 0 so playback can loop seamlessly. Dropping it makes the decoded
        // count equal the declared count — verified across all 20 retail animations, where the
        // block count is exactly header + 1 every time. Every block was decoded, so this drops the
        // last one.
        var frameCount = blocks > 1 ? blocks - 1 : blocks;
        if (frames.Count > frameCount)
        {
            if (limits is not null &&
                (!frames[0].Image.Indices.AsSpan().SequenceEqual(frames[^1].Image.Indices) ||
                 !frames[0].Palette.Rgba.SequenceEqual(frames[^1].Palette.Rgba)))
            {
                throw new NotSupportedException($"'{name}' has no verified palette-and-index loop-back block.");
            }
            frames.RemoveAt(frames.Count - 1);
        }

        return new FlicFile(name, width, height, speed, declaredFrames, frameCount, frames);
    }

    /// <summary>Charges actual allocations, including discarded ring frames and superseded palettes, before allocation.</summary>
    private static void AdmitBytes(ref long admittedBytes, long bytes, FlicDecodeLimits limits, string name)
    {
        if (bytes > limits.MaximumDecodedBytes - admittedBytes)
        {
            throw new NotSupportedException($"'{name}' exceeds its decoded FLC allocation limit.");
        }
        admittedBytes += bytes;
    }

    private static FlicFrame NewFrame(byte[] canvas, int width, int height, Palette? palette, string name)
    {
        if (palette is null)
        {
            throw new InvalidDataException($"'{name}' has a picture chunk before any palette chunk.");
        }

        return new FlicFrame(new IndexedBitmap(width, height, (byte[])canvas.Clone()), palette);
    }

    /// <summary>
    ///     A COLOR_256 chunk: a u16 packet count, then per packet a skip count (entries left as they
    ///     are), a color count (0 means 256) and that many full-range RGB triplets, written over the
    ///     palette in force starting at the entry after the skip. Most chunks are one packet that
    ///     rewrites all 256 entries; the Arena CD's NCAA and Delta-V demos also write partial ones
    ///     (NCAA's LOGO1.FLC: skip 1, count 1) and runs of up to 31 packets.
    ///     <para>
    ///         A chunk's size is rounded up to an even length, so packets that end on an odd byte
    ///         are followed by one pad byte they do not account for. Measured 2026-10-13 over the 515
    ///         FLICs in the corpus (the Arena CD's 91, the Steam Arena's 20, 19 in each of four
    ///         Daggerfall installs, 164 in each of two Battlespire installs): every palette, byte-run
    ///         and delta chunk (18,028) is exactly its 6-byte header plus what its packets consume,
    ///         rounded up to even. 9 palette chunks (all in the CD's demos) and 191 byte-run chunks
    ///         carry the pad byte, no delta chunk does (its packets are whole words), and the byte is
    ///         not zero (6 of the 9 palette pads read 01, 03, 08, 1E or FF), so whatever follows the
    ///         last packet is skipped, never checked, as the byte-run and delta decoders already
    ///         skip it. Packets that need more bytes than the chunk declares are refused: what
    ///         follows belongs to the next chunk.
    ///     </para>
    ///     <para>
    ///         An entry no chunk has written yet is black. That is an assumption, since the file
    ///         does not say: every shipped FLIC opens with a whole palette. The strict profile
    ///         declines such a file instead of assuming.
    ///     </para>
    /// </summary>
    private static void ApplyPalettePackets(
        ReadOnlySpan<byte> data,
        Span<byte> rgb,
        Span<bool> written,
        string name,
        bool strict)
    {
        if (data.Length < 2)
        {
            throw new InvalidDataException($"'{name}' has a truncated palette chunk with no packet count.");
        }

        var packetCount = BinaryPrimitives.ReadUInt16LittleEndian(data);
        var offset = 2;
        var entry = 0;
        for (var packet = 0; packet < packetCount; packet++)
        {
            if (offset + 2 > data.Length)
            {
                throw new InvalidDataException(
                    $"'{name}' has a truncated palette chunk: packet {packet + 1} of {packetCount} starts past its end.");
            }

            entry += data[offset];
            var count = data[offset + 1] == 0 ? Palette.EntryCount : data[offset + 1];
            offset += 2;
            if (entry + count > Palette.EntryCount)
            {
                throw new InvalidDataException(
                    $"'{name}' has a palette packet writing entries {entry} to {entry + count - 1}, past entry 255.");
            }

            if (offset + count * 3 > data.Length)
            {
                throw new InvalidDataException(
                    $"'{name}' has a truncated palette chunk: packet {packet + 1} of {packetCount} needs " +
                    $"{count * 3} color bytes and {data.Length - offset} remain.");
            }

            data.Slice(offset, count * 3).CopyTo(rgb[(entry * 3)..]);
            written.Slice(entry, count).Fill(true);
            entry += count;
            offset += count * 3;
        }

        if (strict && written.Contains(false))
        {
            throw new NotSupportedException(
                $"'{name}' has a palette chunk that leaves entries no palette chunk has written; the file does not say their color.");
        }
    }

    /// <summary>
    ///     A BYTE_RUN chunk: one whole frame, row by row. Each row opens with a packet count that
    ///     is ignored (the row ends when the frame's width is filled), then packets whose signed
    ///     lead byte selects the mode — positive repeats the next byte that many times, negative
    ///     copies that many literal bytes.
    /// </summary>
    private static void DecodeFullFrame(
        ReadOnlySpan<byte> data,
        byte[] canvas,
        int width,
        int height,
        string name,
        bool strict,
        CancellationToken cancellationToken)
    {
        var offset = 0;
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (offset >= data.Length)
            {
                throw new InvalidDataException($"'{name}' has a whole-frame chunk that ends at row {row}.");
            }

            // The stored packet count is unreliable in FLC files; the row width is authoritative.
            offset++;

            var column = 0;
            while (column < width)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (offset >= data.Length)
                {
                    throw new InvalidDataException($"'{name}' has a whole-frame chunk that ends mid-row.");
                }

                var type = (sbyte)data[offset];
                if (strict && Math.Abs((int)type) > width - column)
                {
                    throw new InvalidDataException($"'{name}' has a byte-run packet outside its row.");
                }
                if (type > 0)
                {
                    if (offset + 2 > data.Length)
                    {
                        throw new InvalidDataException($"'{name}' has a truncated run packet.");
                    }

                    var pixel = data[offset + 1];
                    var run = Math.Min(type, width - column);
                    canvas.AsSpan(row * width + column, run).Fill(pixel);
                    column += type;
                    offset += 2;
                }
                else if (type < 0)
                {
                    var count = -type;
                    if (offset + 1 + count > data.Length)
                    {
                        throw new InvalidDataException($"'{name}' has a truncated literal packet.");
                    }

                    var copy = Math.Min(count, width - column);
                    data.Slice(offset + 1, copy).CopyTo(canvas.AsSpan(row * width + column));
                    column += count;
                    offset += 1 + count;
                }
                else
                {
                    throw new InvalidDataException($"'{name}' has a zero-length byte-run packet.");
                }
            }
        }
    }

    /// <summary>
    ///     A DELTA_FLC chunk: a count of encoded rows, then per row a sequence of u16 control
    ///     words. A word with either high bit set is an instruction rather than a count: both set
    ///     skips rows, bit 15 alone writes the row's last pixel and leaves the row where it is. The
    ///     first word with both clear is the packet count for that row. Packets then carry a column
    ///     skip and a signed count of PIXEL PAIRS, positive for literals and negative for a repeated
    ///     pair.
    ///     <para>
    ///         The last-pixel word does not advance the row: the packet count after it, and every
    ///         later line of the chunk, land where they would without it. Read 2026-10-13 off the
    ///         player of the Arena CD's Delta-V demo (DEMOS\DELTAV\D.EXE, PKLITE-packed: its DELTA_FLC
    ///         decoder 18D1:092E stores the byte at 18D1:0989 to 18D1:09A3 and goes back to its word
    ///         loop with its row and line counters untouched), and confirmed by running those bytes
    ///         on the demo's QT-BOTN.CEL: the cel the player builds equals this reading on every
    ///         frame block but for the pixel noted below. QT-BOTN.CEL is the only one of 515 corpus
    ///         FLICs that uses the word (6 words, blocks 17 to 22). This decoder used to advance the
    ///         row, which put every later line of those blocks one row low (15 to 328 pixels a frame)
    ///         and the last line of blocks 17, 18 and 20 on row 111 of the 111-row canvas, which the
    ///         strict profile refused. Read as the player reads it, those lines are on row 110 and
    ///         nothing leaves the canvas.
    ///     </para>
    ///     <para>
    ///         The pixel itself goes to the row's last column, where the format puts it. D.EXE
    ///         computes its address as screen[(y + 1) * width - 1] without the cel's screen offset:
    ///         the same place for a 320-wide FLIC drawn at the screen origin, but outside a cel drawn
    ///         elsewhere. In the demo, 4 of QT-BOTN.CEL's last-pixel words change a pixel (blocks 17,
    ///         18, 20 and 21, one pixel each) and the player puts each outside the button; that
    ///         misplacement is not reproduced here.
    ///     </para>
    /// </summary>
    private static void DecodeDeltaFrame(
        ReadOnlySpan<byte> data,
        byte[] canvas,
        int width,
        int height,
        string name,
        bool strict,
        CancellationToken cancellationToken)
    {
        if (data.Length < 2)
        {
            throw new InvalidDataException($"'{name}' has a truncated delta chunk.");
        }

        var lineCount = BinaryPrimitives.ReadUInt16LittleEndian(data);
        var offset = 2;
        var y = 0;

        for (var line = 0; line < lineCount; line++, y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packetCount = 0;
            var hasPacketCount = false;
            if (strict && (uint)y >= (uint)height)
            {
                throw new InvalidDataException($"'{name}' starts a delta row outside its canvas.");
            }
            while (offset + 2 <= data.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var packet = BinaryPrimitives.ReadInt16LittleEndian(data[offset..]);
                offset += 2;

                var bit15 = (packet & unchecked((short)0x8000)) != 0;
                var bit14 = (packet & 0x4000) != 0;

                if (!bit15)
                {
                    if (strict && bit14)
                    {
                        throw new NotSupportedException($"'{name}' uses an unsupported delta control word.");
                    }
                    packetCount = packet;
                    hasPacketCount = true;
                    break;
                }

                if (bit14)
                {
                    // Both high bits set: a negative row skip.
                    if (strict && -packet >= height - y)
                    {
                        throw new InvalidDataException($"'{name}' has a delta row skip outside its canvas.");
                    }
                    y += -packet;
                }
                else
                {
                    // Bit 15 alone: the low byte is the row's last pixel. The row stays: the packet
                    // count still to come is for this same row.
                    if (strict && (uint)y >= (uint)height)
                    {
                        throw new InvalidDataException($"'{name}' has a delta last-pixel write outside its canvas.");
                    }
                    if ((uint)y < (uint)height)
                    {
                        canvas[y * width + width - 1] = (byte)(packet & 0xFF);
                    }
                }
            }

            if (strict && (!hasPacketCount || (uint)y >= (uint)height))
            {
                throw new InvalidDataException($"'{name}' has an incomplete or out-of-canvas delta row.");
            }
            var x = 0;
            for (var i = 0; i < packetCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (offset + 2 > data.Length)
                {
                    throw new InvalidDataException($"'{name}' has a truncated delta packet.");
                }

                x += data[offset];
                var count = (sbyte)data[offset + 1];
                offset += 2;
                if (strict && (count == 0 || Math.Abs((int)count) * 2 > width - x))
                {
                    throw new InvalidDataException($"'{name}' has a delta packet outside its row or with zero length.");
                }

                if (count > 0)
                {
                    if (offset + count * 2 > data.Length)
                    {
                        throw new InvalidDataException($"'{name}' has a truncated delta literal run.");
                    }

                    for (var j = 0; j < count && x < width; j++)
                    {
                        WritePair(canvas, width, height, y, ref x, data[offset], data[offset + 1]);
                        offset += 2;
                    }
                }
                else if (count < 0)
                {
                    if (offset + 2 > data.Length)
                    {
                        throw new InvalidDataException($"'{name}' has a truncated delta repeat run.");
                    }

                    var first = data[offset];
                    var second = data[offset + 1];
                    for (var j = 0; j < -count && x < width; j++)
                    {
                        WritePair(canvas, width, height, y, ref x, first, second);
                    }

                    offset += 2;
                }
            }
        }
    }

    /// <summary>Writes a pixel pair, advancing the column and clipping at the row's end.</summary>
    private static void WritePair(
        byte[] canvas,
        int width,
        int height,
        int y,
        ref int x,
        byte first,
        byte second)
    {
        if ((uint)y >= (uint)height)
        {
            x += 2;
            return;
        }

        if (x < width)
        {
            canvas[y * width + x] = first;
            x++;
        }

        if (x < width)
        {
            canvas[y * width + x] = second;
            x++;
        }
    }
}

/// <summary>One decoded FLIC frame: its indexed pixels and the palette in force when it was drawn.</summary>
internal sealed record FlicFrame(IndexedBitmap Image, Palette Palette);
