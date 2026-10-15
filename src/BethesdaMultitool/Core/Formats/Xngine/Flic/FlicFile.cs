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
//
// A third divergence: the reference decodes COLOR_256, DELTA_FLC and BYTE_RUN and passes over every
// other chunk. Here the format's four other picture chunks (COLOR_64, DELTA_FLI, BLACK and FLI_COPY)
// are decoded too, and a chunk type the format defines no picture for is counted in
// SkippedChunkTypes, so a caller can report what was passed over.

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
///     <para>
///         The format defines four more picture chunks, which no shipped file uses (0 of the 515 corpus FLICs) but
///         every player read so far handles: a 6-bit palette update (COLOR_64), the FLI line delta (DELTA_FLI), a
///         clear to index 0 (BLACK) and an uncompressed frame (FLI_COPY). They are decoded as the format defines
///         them on both routes. Any other chunk type is passed over, as the format says to and as Daggerfall's,
///         Battlespire's and the Delta-V demo's players do, and counted in <see cref="SkippedChunkTypes" />; the
///         strict profile refuses it.
///     </para>
///     <para>
///         A decode draws as the format defines unless the caller names a game's player
///         (<see cref="FlicPlayback" />): Arena's ACD.EXE fills repeated pixel pairs its own way,
///         and its FLICs show that (see <see cref="DecodeDeltaFrame" />).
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
    private const ushort ChunkColor64 = 11;
    private const ushort ChunkDeltaFli = 12;
    private const ushort ChunkBlack = 13;
    private const ushort ChunkByteRun = 15;
    private const ushort ChunkFliCopy = 16;
    private const ushort ChunkPostageStamp = 18;

    /// <summary>The largest component a COLOR_64 packet may carry: its colors are 6-bit.</summary>
    private const byte MaximumSixBitComponent = 63;

    private const int FrameHeaderLength = 16;
    private const int ChunkHeaderLength = 6;

    private FlicFile(
        string name,
        int width,
        int height,
        uint millisecondsPerFrame,
        int declaredFrameCount,
        IReadOnlyList<FlicFrame> frames,
        IReadOnlyDictionary<int, int> skippedChunkTypes)
    {
        Name = name;
        Width = width;
        Height = height;
        MillisecondsPerFrame = millisecondsPerFrame;
        DeclaredFrameCount = declaredFrameCount;
        FrameCount = frames.Count;
        Frames = frames;
        SkippedChunkTypes = skippedChunkTypes;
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

    /// <summary>
    ///     The chunk types the decode passed over because the FLC format defines no picture data for them, each with how
    ///     many times it occurred, in type order. The postage stamp (type 18), a known thumbnail, is not counted. Empty on
    ///     all 515 corpus FLICs; only <see cref="Parse" /> can fill it, since the strict route refuses such a chunk.
    /// </summary>
    public IReadOnlyDictionary<int, int> SkippedChunkTypes { get; }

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
    /// <param name="bytes">The whole file.</param>
    /// <param name="name">Source label used in diagnostics.</param>
    /// <param name="playback">
    ///     Whose drawing the frames reproduce: the format (the default) or a game's player, chosen by the game the
    ///     source declares (<see cref="FlicPlaybackRouting" />).
    /// </param>
    public static FlicFile Parse(ReadOnlySpan<byte> bytes, string name, FlicPlayback playback = FlicPlayback.Format) =>
        ParseCore(bytes, name, null, playback, default);

    /// <summary>Decodes only the explicitly supported media profile within preallocation limits.</summary>
    /// <param name="bytes">Borrowed encoded bytes, stable until this synchronous call returns.</param>
    /// <param name="name">Source label used in diagnostics.</param>
    /// <param name="limits">Encoded, canvas, actual frame-block and decoded allocation admission limits.</param>
    /// <param name="playback">
    ///     Whose drawing the frames reproduce, as for <see cref="Parse" />. Every strict check is the same for each
    ///     playback; the loop-back block is verified on the format's reading (see <see cref="ParseCore" />).
    /// </param>
    /// <param name="cancellationToken">Cancels frame, chunk, row and packet work before return.</param>
    /// <returns>Detached indexed frames; no encoded input is retained.</returns>
    internal static FlicFile ParseBounded(ReadOnlySpan<byte> bytes, string name, FlicDecodeLimits limits,
        FlicPlayback playback = FlicPlayback.Format, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        return ParseCore(bytes, name, limits, playback, cancellationToken);
    }

    /// <summary>Shares the existing codec while optional admission checks protect the media adapter.</summary>
    /// <remarks>
    ///     <para>Every frame block is decoded, so strict limits always see every block.</para>
    ///     <para>
    ///         The strict profile drops the extra block only once it has shown that the block restores frame 0. That is a
    ///         fact of the file, so under a player's playback it is checked on a second canvas decoded alongside as the
    ///         format reads it, while the frames keep the player's pixels. Arena's player leaves some of its wrongly
    ///         filled pixels standing through the loop-back block (in 8 of its 20 root FLICs: CHAOSVSN.FLC keeps 28,
    ///         NUJAGDTH.FLC 9, MAGE.CEL and VISION.FLC 4, AFLC2.FLC 3, ROGUE.CEL and WARRIOR.CEL 2, STAFF.FLC 1), because
    ///         the file's encoder wrote that block against the format's frames; checked on the player's canvas, the
    ///         strict profile would refuse those files.
    ///     </para>
    /// </remarks>
    private static FlicFile ParseCore(ReadOnlySpan<byte> bytes, string name, FlicDecodeLimits? limits,
        FlicPlayback playback, CancellationToken cancellationToken)
    {
        if (playback is not (FlicPlayback.Format or FlicPlayback.ArenaAcd))
        {
            throw new ArgumentOutOfRangeException(nameof(playback), playback, "Unknown FLIC playback.");
        }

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
            if (playback != FlicPlayback.Format)
            {
                // And the loop-back check's format canvas with its copy of frame 0.
                AdmitBytes(ref admittedBytes, (long)width * height * 2, limits, name);
            }
        }

        // The running frame: whole-frame chunks replace it, delta chunks patch it in place.
        var canvas = new byte[width * height];

        // Under a player's playback the strict profile also keeps the format's running frame and its frame 0, to
        // verify the loop-back block as the file defines it.
        var ringCanvas = limits is not null && playback != FlicPlayback.Format ? new byte[canvas.Length] : null;
        byte[]? ringFirst = null;
        var frames = new List<FlicFrame>();
        var blocks = 0;
        var skipped = new SortedDictionary<int, int>();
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
                            case ChunkColor64:
                                if (limits is not null)
                                {
                                    AdmitBytes(ref admittedBytes, Palette.EntryCount * 4, limits, name);
                                }
                                ApplyPalettePackets(data, paletteRgb, paletteWritten, name, limits is not null,
                                    chunkType == ChunkColor64);
                                palette = Palette.FromRgb8(paletteRgb);
                                break;
                            case ChunkByteRun:
                                DecodeFullFrame(data, canvas, width, height, name, limits is not null, cancellationToken);
                                if (ringCanvas is not null)
                                {
                                    DecodeFullFrame(data, ringCanvas, width, height, name, true, cancellationToken);
                                }
                                break;
                            case ChunkDeltaFlc:
                                DecodeDeltaFrame(data, canvas, width, height, name, limits is not null, playback,
                                    cancellationToken);
                                if (ringCanvas is not null)
                                {
                                    DecodeDeltaFrame(data, ringCanvas, width, height, name, true, FlicPlayback.Format,
                                        cancellationToken);
                                }
                                break;
                            case ChunkDeltaFli:
                                DecodeLineDeltaFrame(data, canvas, width, height, name, limits is not null,
                                    cancellationToken);
                                if (ringCanvas is not null)
                                {
                                    DecodeLineDeltaFrame(data, ringCanvas, width, height, name, true, cancellationToken);
                                }
                                break;
                            case ChunkBlack:
                                ClearFrame(data, canvas, name, limits is not null);
                                if (ringCanvas is not null)
                                {
                                    ClearFrame(data, ringCanvas, name, true);
                                }
                                break;
                            case ChunkFliCopy:
                                CopyFrame(data, canvas, name, limits is not null);
                                if (ringCanvas is not null)
                                {
                                    CopyFrame(data, ringCanvas, name, true);
                                }
                                break;
                            case ChunkPostageStamp: // Known non-display postage-stamp thumbnail, not a picture update.
                                break;
                            default:
                                if (limits is not null)
                                {
                                    throw new NotSupportedException($"'{name}' has unsupported FLC picture chunk {chunkType}.");
                                }

                                // The format says to pass over a chunk a reader does not know, and FALL.EXE, GAME.EXE
                                // and the Delta-V demo's D.EXE seek past it (Arena's ACD.EXE ends the frame step
                                // instead, 0000:64AC). It is counted, so the caller can say what was passed over.
                                skipped[chunkType] = skipped.GetValueOrDefault(chunkType) + 1;
                                break;
                        }

                        chunkOffset += chunkSize;
                    }

                    // One frame block is one displayed frame, whether or not it changed the
                    // picture. Blocks that carry only a palette (or nothing at all) hold the
                    // previous image and still occupy their slot in time — 8 of KING.FLC's 90
                    // frames are like this, and skipping them would shorten the animation.
                    frames.Add(NewFrame(canvas, width, height, palette, name));
                    if (ringCanvas is not null && ringFirst is null)
                    {
                        ringFirst = (byte[])ringCanvas.Clone();
                    }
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
            // The format's frame 0 and loop-back result; the frames themselves when they are the format's.
            var ringStart = ringFirst ?? frames[0].Image.Indices;
            var ringEnd = ringCanvas ?? frames[^1].Image.Indices;
            if (limits is not null &&
                (!ringStart.AsSpan().SequenceEqual(ringEnd) ||
                 !frames[0].Palette.Rgba.SequenceEqual(frames[^1].Palette.Rgba)))
            {
                throw new NotSupportedException($"'{name}' has no verified palette-and-index loop-back block.");
            }
            frames.RemoveAt(frames.Count - 1);
        }

        return new FlicFile(name, width, height, speed, declaredFrames, frames, skipped);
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
    ///     <para>
    ///         A COLOR_64 chunk (<paramref name="sixBit" />) has the same packets with 6-bit components, 0 to 63, as the
    ///         VGA DAC takes them; each is promoted to full range as <see cref="Palette.FromVga6Bit" /> promotes, so the
    ///         two chunk types share one running palette. A component above 63 is refused. Read 2026-10-14: Arena's
    ///         ACD.EXE (0000:62F0, one routine for types 4 and 11) stores a COLOR_64 component as given in its 6-bit
    ///         palette and shifts a COLOR_256 one right by two (0000:6334 to 0000:634B), and the Delta-V demo's D.EXE
    ///         calls its packet routine 18D1:0658 with a shift of 2 for type 4 (18D1:03E6) and 0 for type 11
    ///         (18D1:043A): both read the format. Daggerfall's FALL.EXE (linear 0x52623) and Battlespire's GAME.EXE
    ///         (0x5BF9E) hand type 11 to their type-4 routine (0x527D6, 0x5C2D6) with the same arguments, storing its
    ///         components as given; how they then load that palette into the display was not read. No shipped FLIC
    ///         carries the chunk.
    ///     </para>
    /// </summary>
    private static void ApplyPalettePackets(
        ReadOnlySpan<byte> data,
        Span<byte> rgb,
        Span<bool> written,
        string name,
        bool strict,
        bool sixBit)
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

            if (sixBit)
            {
                for (var i = 0; i < count * 3; i++)
                {
                    var component = data[offset + i];
                    if (component > MaximumSixBitComponent)
                    {
                        throw new InvalidDataException(
                            $"'{name}' has a COLOR_64 component of {component}; the chunk's colors are 6-bit, 0 to {MaximumSixBitComponent}.");
                    }

                    rgb[entry * 3 + i] = Palette.PromoteVga6Bit(component);
                }
            }
            else
            {
                data.Slice(offset, count * 3).CopyTo(rgb[(entry * 3)..]);
            }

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
    ///     A DELTA_FLI chunk, the FLI format's line delta: a u16 count of lines to leave as they are from the top, a u16
    ///     count of lines to update, then per line a packet count byte and per packet a column skip byte (counted from
    ///     where the previous packet ended) and a signed size byte. A positive size copies that many literal bytes, a
    ///     negative one repeats the next byte that many times, the reverse of BYTE_RUN's sign. Rows past the canvas and
    ///     columns past a row's end are dropped; the strict profile refuses them, and a packet of size 0.
    ///     <para>
    ///         No shipped FLIC carries one. Read 2026-10-14: Arena's ACD.EXE (0000:6354) and the Delta-V demo's D.EXE
    ///         (18D1:0817) read a skip before every packet, as the format does. Daggerfall's FALL.EXE (linear 0x529FA)
    ///         and Battlespire's GAME.EXE (0x5C3EF) read one skip per line, before its first packet, and none between
    ///         packets, so a line of two or more packets plays differently there. That departure is not reproduced
    ///         here, as no Daggerfall or Battlespire FLIC reaches it.
    ///     </para>
    /// </summary>
    private static void DecodeLineDeltaFrame(
        ReadOnlySpan<byte> data,
        byte[] canvas,
        int width,
        int height,
        string name,
        bool strict,
        CancellationToken cancellationToken)
    {
        if (data.Length < 4)
        {
            throw new InvalidDataException($"'{name}' has a truncated line-delta chunk.");
        }

        var firstLine = BinaryPrimitives.ReadUInt16LittleEndian(data);
        var lineCount = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
        if (strict && firstLine + lineCount > height)
        {
            throw new InvalidDataException($"'{name}' has a line-delta chunk whose lines leave its canvas.");
        }

        var offset = 4;
        for (var line = 0; line < lineCount; line++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (offset >= data.Length)
            {
                throw new InvalidDataException($"'{name}' has a line-delta chunk that ends at line {line}.");
            }

            var y = firstLine + line;
            var packetCount = data[offset++];
            var x = 0;
            for (var i = 0; i < packetCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (offset + 2 > data.Length)
                {
                    throw new InvalidDataException($"'{name}' has a truncated line-delta packet.");
                }

                x += data[offset];
                var size = (sbyte)data[offset + 1];
                offset += 2;
                var length = Math.Abs((int)size);
                if (strict && (size == 0 || length > width - x))
                {
                    throw new InvalidDataException($"'{name}' has a line-delta packet outside its row or with zero length.");
                }

                // A literal run carries its bytes, a repeat its one byte, a packet of size 0 nothing.
                var needed = size switch
                {
                    > 0 => length,
                    < 0 => 1,
                    _ => 0
                };
                if (offset + needed > data.Length)
                {
                    throw new InvalidDataException($"'{name}' has a truncated line-delta run.");
                }

                // What lands inside the canvas; the rest of the run is dropped.
                var visible = y < height && x < width ? Math.Min(length, width - x) : 0;
                var target = visible == 0 ? Span<byte>.Empty : canvas.AsSpan(y * width + x, visible);
                if (size > 0)
                {
                    data.Slice(offset, visible).CopyTo(target);
                }
                else if (size < 0)
                {
                    target.Fill(data[offset]);
                }

                offset += needed;
                x += length;
            }
        }
    }

    /// <summary>
    ///     A BLACK chunk: every pixel of the frame becomes index 0. The chunk carries no data; the strict profile refuses
    ///     one that does.
    ///     <para>
    ///         No shipped FLIC carries one. Read 2026-10-14: Daggerfall's FALL.EXE (linear 0x526A0) and Battlespire's
    ///         GAME.EXE (0x5BFDC) clear the FLIC's own canvas, width x height bytes, as the format does, and the Delta-V
    ///         demo's D.EXE (18D1:045B) clears the 64,000-byte screen buffer a 320 x 200 FLIC draws on (0000:648A) and
    ///         hands a smaller FLIC's rectangle to 0000:F318 (not read further). Arena's ACD.EXE (0000:6430) clears
    ///         64,000 bytes at 3BA0:[A8FE] instead, a buffer other than the canvas its open allocates (0000:60DD), so
    ///         the FLIC's own frame keeps its pixels there; that is not reproduced, as no Arena FLIC carries the chunk.
    ///     </para>
    /// </summary>
    private static void ClearFrame(ReadOnlySpan<byte> data, byte[] canvas, string name, bool strict)
    {
        if (strict && !data.IsEmpty)
        {
            throw new InvalidDataException($"'{name}' has a BLACK chunk carrying {data.Length} byte(s); the chunk has no data.");
        }

        Array.Clear(canvas);
    }

    /// <summary>
    ///     A FLI_COPY chunk: the whole frame uncompressed, row by row, width x height bytes, which an odd count follows
    ///     with the pad byte that rounds the chunk to an even size. A chunk short of the frame is refused; the strict
    ///     profile also refuses anything past the pad.
    ///     <para>
    ///         No shipped FLIC carries one. Read 2026-10-14: Battlespire's GAME.EXE (0x5C003) reads the chunk's declared
    ///         bytes into the FLIC's canvas; Daggerfall's FALL.EXE (linear 0x526CF) does too when the FLIC's flag 0x80 is
    ///         set, and reads them into the buffer at [0x143550] otherwise (not read further); the Delta-V demo's D.EXE
    ///         (18D1:0499) reads them and copies the FLIC's rectangle of its screen from them; Arena's ACD.EXE (0000:648F,
    ///         the read at 0000:62A2) reads width x height bytes whatever the chunk declares.
    ///     </para>
    /// </summary>
    private static void CopyFrame(ReadOnlySpan<byte> data, byte[] canvas, string name, bool strict)
    {
        if (data.Length < canvas.Length)
        {
            throw new InvalidDataException(
                $"'{name}' has a FLI_COPY chunk of {data.Length} byte(s) for a frame of {canvas.Length} pixel(s).");
        }

        if (strict && data.Length > canvas.Length + (canvas.Length & 1))
        {
            throw new InvalidDataException(
                $"'{name}' has a FLI_COPY chunk carrying {data.Length - canvas.Length} byte(s) past its frame.");
        }

        data[..canvas.Length].CopyTo(canvas);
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
    ///     <para>
    ///         A repeat packet's pair is written as the <paramref name="playback" />'s player writes it. The format
    ///         repeats the pair, and so do Daggerfall's FALL.EXE (<c>rep stosw</c> of the pair) and Battlespire's
    ///         GAME.EXE (pair by pair). Arena's ACD.EXE does not: its DELTA_FLC decoder (0000:63B4) hands the pair in
    ///         AX, twice the count in CX and the canvas offset y * width + x in DI to the runtime's fill at 0000:77CE
    ///         (the call at 0000:6405). The fill doubles AX into EAX, stores one byte of AL when DI is odd, then CX / 4
    ///         doublewords (the pair twice, first byte lowest) and the CX mod 4 bytes left as AL again. Arena's canvas
    ///         starts at offset 0 of the segment its allocator returns, so DI's parity is the canvas offset's, and a
    ///         pair (a, b) repeated n times from canvas offset o comes out as follows. From an odd o: a, then
    ///         (2n - 1) / 4 doublewords of a b a b, then (2n - 1) mod 4 bytes of a. From an even o: n / 2 doublewords
    ///         of a b a b, then 2n mod 4 bytes of a. That is the pair only when a equals b or when o and n are both
    ///         even. From an even o an odd count ends the run with a where b belongs; from an odd o every doubleword
    ///         byte holds the other value of the pair, and so does every tail byte at an odd position in the run.
    ///     </para>
    ///     <para>
    ///         Read and emulated 2026-10-13 (the routine is byte-identical to the Delta-V demo's D.EXE 0000:F268;
    ///         ACD.EXE's BYTE_RUN decoder, 0000:644A, enters it at 0000:77CC, which first copies AL into AH, so a run's
    ///         bytes all agree and come out right; A.EXE v1.06 and v1.04 carry the same decoder and fill bytes). Over
    ///         Arena's 20 root FLICs it changes 1,272 of 434,195 repeat packets, 1,274 pixels: 1,270 runs of 1, 3 or 5
    ///         pairs from an even offset, one pixel each, and 2 runs of 2 pairs from an odd offset, in ROGUE.CEL and
    ///         WARRIOR.CEL, whose widths of 175 and 183 start every other row at an odd offset. A wrong pixel stands
    ///         until a later chunk rewrites it, so 609 of the 1,061 display frames change, in 13 of the 20 files
    ///         (KING.FLC 77 of 90, WALK.FLC 278 of 390, MAGE.CEL 10 of 15). <see cref="FlicPlayback.ArenaAcd" />
    ///         reproduces this fill. ACD.EXE's other departures from the format are not reproduced, because no Arena
    ///         FLIC reaches them: it writes a last-pixel word's byte one row up (0000:63DA), takes a zero packet count
    ///         as a no-op that does not count a line, and bounds the rows by the line count alone.
    ///     </para>
    /// </summary>
    private static void DecodeDeltaFrame(
        ReadOnlySpan<byte> data,
        byte[] canvas,
        int width,
        int height,
        string name,
        bool strict,
        FlicPlayback playback,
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
                    if (playback == FlicPlayback.ArenaAcd && first != second)
                    {
                        WriteArenaRepeat(canvas, width, height, y, ref x, first, second, -count);
                    }
                    else
                    {
                        for (var j = 0; j < -count && x < width; j++)
                        {
                            WritePair(canvas, width, height, y, ref x, first, second);
                        }
                    }

                    offset += 2;
                }
            }
        }
    }

    /// <summary>
    ///     Writes a repeat packet of two different bytes as Arena's fill writes it (see <see cref="DecodeDeltaFrame" />),
    ///     pair by pair through <see cref="WritePair" />, so the column advances and clips exactly as the format's does
    ///     and only the bytes differ.
    /// </summary>
    /// <param name="canvas">The running frame.</param>
    /// <param name="width">Canvas width.</param>
    /// <param name="height">Canvas height.</param>
    /// <param name="y">The packet's row.</param>
    /// <param name="x">The packet's first column; advanced past the run.</param>
    /// <param name="first">The pair's first byte, the fill's AL.</param>
    /// <param name="second">The pair's second byte, the fill's AH.</param>
    /// <param name="pairs">The pair count, 1 to 128.</param>
    private static void WriteArenaRepeat(
        byte[] canvas,
        int width,
        int height,
        int y,
        ref int x,
        byte first,
        byte second,
        int pairs)
    {
        // The run starts at canvas offset y * width + x, and the canvas at an even address, so that offset's parity
        // is the destination's. An odd one takes a lead byte of AL; the doublewords end where fewer than four bytes
        // remain, and the tail after them is AL again.
        var length = pairs * 2;
        var lead = (int)(((long)y * width + x) & 1);
        var doublewordEnd = lead + ((length - lead) & ~3);
        for (var j = 0; j < pairs && x < width; j++)
        {
            WritePair(canvas, width, height, y, ref x,
                ArenaFillByte(2 * j, lead, doublewordEnd, first, second),
                ArenaFillByte(2 * j + 1, lead, doublewordEnd, first, second));
        }
    }

    /// <summary>
    ///     The byte Arena's fill stores at position <paramref name="index" /> of a run: AL in the lead byte and the tail,
    ///     and inside the doublewords AL at an even distance from their start and AH at an odd one.
    /// </summary>
    private static byte ArenaFillByte(int index, int lead, int doublewordEnd, byte first, byte second) =>
        index >= lead && index < doublewordEnd && ((index - lead) & 1) != 0 ? second : first;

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
