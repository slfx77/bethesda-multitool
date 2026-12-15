using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Audio.Wwise;

/// <summary>
///     Rebuilds the ordinary Ogg Vorbis stream a Wwise Vorbis sound (<see cref="WwiseSound" />) was cut down from, so
///     FFmpeg can decode it. No sample is touched: what Wwise left out is put back, by the Vorbis I specification.
///     <para>
///         <b>Setup header.</b> Wwise keeps an 8-bit codebook count, then a 10-bit number per codebook in place of the
///         book (<see cref="WwiseCodebookLibrary" />), and drops what Vorbis I fixes: the time domain transforms, the
///         floor type (1), the mapping type (0), a mode's window and transform types (0), and all but two bits of a
///         residue's type.
///     </para>
///     <para>
///         <b>Audio packets.</b> Wwise drops the packet type bit and, from a long block, the two bits that say whether
///         its neighbors are long. They are the mode of the packets before and after it.
///     </para>
///     <para>
///         Every one of Starfield's 362,085 Vorbis sounds walks to its last byte this way, with the frame count it
///         states (December 15, 2026). An independent rebuild of 324 of them in Python decoded in FFmpeg without a
///         message, each to exactly that count.
///     </para>
/// </summary>
internal static class WwiseVorbisStream
{
    private const int MaximumLacesPerPage = 255;
    private const byte ContinuedPage = 1;
    private const byte FirstPage = 2;
    private const byte LastPage = 4;

    /// <summary>Rebuilds the stream, one packet to a page.</summary>
    /// <param name="sound">The Vorbis sound.</param>
    /// <param name="codebooks">The codebooks of the program it belongs to.</param>
    /// <param name="cancellationToken">Observed between packets.</param>
    /// <exception cref="InvalidDataException">The headers or packets do not add up; the message says why.</exception>
    public static byte[] ToOgg(WwiseSound sound, WwiseCodebookLibrary codebooks,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sound);
        ArgumentNullException.ThrowIfNull(codebooks);
        if (!sound.IsVorbis)
        {
            throw new InvalidDataException($"'{sound.Name}' is PCM, not Vorbis.");
        }

        var setup = BuildSetup(sound, codebooks, out var modeIsLong);
        using var pages = new PageWriter(sound.Data.Length + sound.Data.Length / 4);
        pages.Write(BuildIdentification(sound), 0, FirstPage);
        pages.Write(BuildComment(), 0, 0);
        pages.Write(setup, 0, 0);
        WriteAudio(sound, modeIsLong, pages, cancellationToken);
        return pages.ToArray();
    }

    private static void WriteAudio(WwiseSound sound, bool[] modeIsLong, PageWriter pages,
        CancellationToken cancellationToken)
    {
        var modeBits = BitLength((uint)modeIsLong.Length - 1);
        long granule = 0;
        bool? previous = null;
        var end = sound.Data.Length;
        for (var offset = sound.FirstPacketOffset; offset < end;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = sound.PacketAt(offset, out var next);
            var mode = ModeOf(packet, modeBits);
            var isLong = IsLong(mode);
            var last = next == end;
            var writer = new WwiseBitWriter();
            writer.Write(0, 1);
            writer.Write((uint)mode, modeBits);
            if (isLong)
            {
                writer.Write(previous is true ? 1u : 0u, 1);
                writer.Write(!last && IsLong(ModeOf(sound.PacketAt(next, out _), modeBits)) ? 1u : 0u, 1);
            }

            writer.Write((uint)packet[0] >> modeBits, 8 - modeBits);
            foreach (var value in packet[1..])
            {
                writer.Write(value, 8);
            }

            // A packet completes a quarter of each of the two blocks that overlap; the first completes nothing.
            if (previous is { } before)
            {
                granule += (BlockLength(before) + BlockLength(isLong)) / 4;
            }

            if (last)
            {
                granule -= sound.FramesToDrop;
            }

            pages.Write(writer.ToArray(), granule, last ? LastPage : (byte)0);
            previous = isLong;
            offset = next;
        }

        if (granule != sound.FrameCount)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{sound.Name}' states {sound.FrameCount:N0} frames and its packets hold {granule:N0}."));
        }

        int BlockLength(bool isLong)
        {
            return 1 << (isLong ? sound.LongBlockPower : sound.ShortBlockPower);
        }

        bool IsLong(int mode)
        {
            return mode < modeIsLong.Length
                ? modeIsLong[mode]
                : throw new InvalidDataException($"'{sound.Name}' has a packet in a mode it does not define.");
        }
    }

    private static int ModeOf(ReadOnlySpan<byte> packet, int modeBits)
    {
        return packet[0] & ((1 << modeBits) - 1);
    }

    private static byte[] BuildIdentification(WwiseSound sound)
    {
        var header = new byte[30];
        header[0] = 1;
        "vorbis"u8.CopyTo(header.AsSpan(1));
        header[11] = (byte)sound.Channels;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), sound.SampleRate);
        header[28] = (byte)(sound.ShortBlockPower | (sound.LongBlockPower << 4));
        header[29] = 1;
        return header;
    }

    /// <summary>A comment header with no vendor and no comments, which the specification requires.</summary>
    private static byte[] BuildComment()
    {
        var header = new byte[16];
        header[0] = 3;
        "vorbis"u8.CopyTo(header.AsSpan(1));
        header[15] = 1;
        return header;
    }

    /// <summary>The standard setup header, field by field in the specification's order.</summary>
    private static byte[] BuildSetup(WwiseSound sound, WwiseCodebookLibrary codebooks, out bool[] modeIsLong)
    {
        var packet = sound.SetupPacket();
        var source = new WwiseBitReader(packet);
        var setup = new WwiseBitWriter();
        setup.Write(5, 8);
        foreach (var letter in "vorbis"u8)
        {
            setup.Write(letter, 8);
        }

        for (var left = setup.Copy(ref source, 8) + 1; left > 0; left--)
        {
            codebooks.WriteStandard((int)source.Read(10), setup);
        }

        // One time domain transform of type 0, a placeholder.
        setup.Write(0, 6);
        setup.Write(0, 16);
        for (var left = setup.Copy(ref source, 6) + 1; left > 0; left--)
        {
            setup.Write(1, 16);
            CopyFloor(ref source, setup);
        }

        for (var left = setup.Copy(ref source, 6) + 1; left > 0; left--)
        {
            setup.Write(source.Read(2), 16);
            CopyResidue(ref source, setup);
        }

        for (var left = setup.Copy(ref source, 6) + 1; left > 0; left--)
        {
            setup.Write(0, 16);
            CopyMapping(ref source, setup, sound);
        }

        modeIsLong = new bool[setup.Copy(ref source, 6) + 1];
        for (var mode = 0; mode < modeIsLong.Length; mode++)
        {
            modeIsLong[mode] = setup.Copy(ref source, 1) != 0;
            setup.Write(0, 16);
            setup.Write(0, 16);
            _ = setup.Copy(ref source, 8);
        }

        if (packet.Length * 8 - source.Position >= 8)
        {
            throw new InvalidDataException($"'{sound.Name}' has a setup packet with bytes no field takes.");
        }

        setup.Write(1, 1);
        return setup.ToArray();
    }

    /// <summary>Floor type 1.</summary>
    private static void CopyFloor(ref WwiseBitReader source, WwiseBitWriter setup)
    {
        var partitionClasses = new int[setup.Copy(ref source, 5)];
        for (var partition = 0; partition < partitionClasses.Length; partition++)
        {
            partitionClasses[partition] = (int)setup.Copy(ref source, 4);
        }

        var classDimensions = new int[partitionClasses.Length == 0 ? 0 : partitionClasses.Max() + 1];
        for (var index = 0; index < classDimensions.Length; index++)
        {
            classDimensions[index] = (int)setup.Copy(ref source, 3) + 1;
            var subclasses = (int)setup.Copy(ref source, 2);
            CopyFields(ref source, setup, (subclasses == 0 ? 0 : 1) + (1 << subclasses), 8);
        }

        _ = setup.Copy(ref source, 2);
        var rangeBits = (int)setup.Copy(ref source, 4);
        foreach (var partitionClass in partitionClasses)
        {
            CopyFields(ref source, setup, classDimensions[partitionClass], rangeBits);
        }
    }

    private static void CopyResidue(ref WwiseBitReader source, WwiseBitWriter setup)
    {
        // Where it begins and ends, and the partition size.
        CopyFields(ref source, setup, 3, 24);
        var cascades = new uint[setup.Copy(ref source, 6) + 1];
        _ = setup.Copy(ref source, 8);
        for (var index = 0; index < cascades.Length; index++)
        {
            cascades[index] = setup.Copy(ref source, 3);
            if (setup.Copy(ref source, 1) != 0)
            {
                cascades[index] |= setup.Copy(ref source, 5) << 3;
            }
        }

        foreach (var cascade in cascades)
        {
            CopyFields(ref source, setup, BitOperations.PopCount(cascade), 8);
        }
    }

    private static void CopyMapping(ref WwiseBitReader source, WwiseBitWriter setup, WwiseSound sound)
    {
        var submaps = setup.Copy(ref source, 1) != 0 ? (int)setup.Copy(ref source, 4) + 1 : 1;
        if (setup.Copy(ref source, 1) != 0)
        {
            // A magnitude and an angle channel per coupling step, each as wide as the last channel's number.
            var channelBits = BitLength((uint)sound.Channels - 1);
            CopyFields(ref source, setup, 2 * ((int)setup.Copy(ref source, 8) + 1), channelBits);
        }

        if (setup.Copy(ref source, 2) != 0)
        {
            throw new InvalidDataException($"'{sound.Name}' has a channel mapping with its reserved bits set.");
        }

        if (submaps > 1)
        {
            CopyFields(ref source, setup, sound.Channels, 4);
        }

        // Per submap: an unused time configuration, the floor, the residue.
        CopyFields(ref source, setup, 3 * submaps, 8);
    }

    /// <summary>The specification's ilog: how many bits a number takes.</summary>
    private static int BitLength(uint value)
    {
        return 32 - BitOperations.LeadingZeroCount(value);
    }

    private static void CopyFields(ref WwiseBitReader source, WwiseBitWriter setup, int count, int bits)
    {
        for (var field = 0; field < count; field++)
        {
            _ = setup.Copy(ref source, bits);
        }
    }

    /// <summary>Ogg pages of one logical stream.</summary>
    /// <param name="capacity">About how many bytes will be written.</param>
    private sealed class PageWriter(int capacity) : IDisposable
    {
        private const int HeaderLength = 27;
        private const int SerialNumber = 1;

        private readonly MemoryStream _stream = new(capacity);
        private int _sequence;

        /// <summary>Writes a packet, on as many pages as its length takes.</summary>
        /// <param name="packet">The packet.</param>
        /// <param name="granule">The frames complete at its end.</param>
        /// <param name="flags">Whether it is the stream's first or last.</param>
        public void Write(ReadOnlySpan<byte> packet, long granule, byte flags)
        {
            // Whole laces of 255, then the rest, which may be none.
            var laces = packet.Length / 255 + 1;
            for (var first = 0; first < laces; first += MaximumLacesPerPage)
            {
                var count = Math.Min(laces - first, MaximumLacesPerPage);
                var ends = first + count == laces;
                var body = packet[(first * 255)..(ends ? packet.Length : (first + count) * 255)];
                var page = new byte[HeaderLength + count + body.Length];
                "OggS"u8.CopyTo(page);
                page[5] = (byte)((flags & (ends ? LastPage | FirstPage : FirstPage)) | (first > 0 ? ContinuedPage : 0));
                BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(6), ends ? granule : -1);
                BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(14), SerialNumber);
                BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(18), _sequence++);
                page[26] = (byte)count;
                page.AsSpan(HeaderLength, count).Fill(255);
                if (ends)
                {
                    page[HeaderLength + count - 1] = (byte)(packet.Length % 255);
                }

                body.CopyTo(page.AsSpan(HeaderLength + count));
                BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(22),
                    OggVorbisContainerReader.ComputePageChecksum(page));
                _stream.Write(page);
            }
        }

        public byte[] ToArray()
        {
            return _stream.ToArray();
        }

        public void Dispose()
        {
            _stream.Dispose();
        }
    }
}
