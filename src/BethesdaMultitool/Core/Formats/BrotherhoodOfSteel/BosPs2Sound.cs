using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One sound section of a Fallout: Brotherhood of Steel clump on the <b>PS2</b> disc: either a Sony <c>VAGp</c>
///     file (3,521 sections, 3,430 of them in the <c>_S</c> banks <see cref="BosSoundBank" /> reads whole) or a
///     headerless stream, the <c>.va1</c> music, ambience, speech and movie sound (3,338 sections: SFX.CLP 2,925,
///     VA1.CLP 407, MOVIES.CLP 6). Measured over the disc's 21,092 sections on December 15, 2026.
///     <para>
///         <b>A stream carries no rate and no channel count; the program gives both.</b> Its sound module
///         (<c>0MOD/HELLO.IRX</c>, whose symbols are kept) plays a stream in one of three slots with the SPU2 pitches
///         0x1000, 0x7FE and 0x7FE, so 48,000 and 23,976.5625 Hz, and its slots 0 and 2 are stereo, slot 1 mono. The
///         level scripts name 463 streams (<c>startStream(name, slot, loop)</c>) and put every stereo one in slot 0 and
///         every mono one in slot 1, so a stereo stream plays at 48,000 Hz and a mono one at 23,976.5625 Hz.
///     </para>
///     <para>
///         <b>Channels.</b> A stereo stream alternates 1,024 bytes of each side, and the FIRST 1,024 bytes are the
///         RIGHT side (the module copies them to the buffer it pans right). Its layout shows in where the encoder
///         closed it: each side ends on its own mark (flag 7, or flag 3 for a loop), so a stereo stream holds two marks
///         exactly 1,024 bytes apart (124 streams) and a mono stream one (3,214). Nothing else occurs, and a section
///         that fits neither is refused.
///     </para>
///     <para>
///         <b>Length.</b> Flag 7 marks a block that is not audio, so the sound stops before it
///         (<see cref="BosSoundBank.EndOfStreamFlag" />); flag 3 closes a loop whose last block is audio, and the loop
///         is read once. Everything after the mark is zero fill to the next 2,048 bytes on every stream. The module
///         overwrites the flags as it streams, so on the console they neither end nor loop anything: the script's
///         argument does.
///     </para>
/// </summary>
internal sealed class BosPs2Sound : BosClumpSound
{
    /// <summary>Bytes of one side before the other begins in a stereo stream.</summary>
    public const int InterleaveLength = 1024;

    /// <summary>The flag on the last block of a looping stream, which is audio.</summary>
    public const byte LoopRepeatFlag = 3;

    private const int BlocksPerSide = InterleaveLength / BosSoundBank.BlockLength;
    private const int MaximumFilter = 4;
    private const int MaximumShift = 12;
    private const int MaximumFlag = 7;

    private readonly byte[] _data;
    private readonly int _start;
    private readonly int _blocksPerChannel;

    private BosPs2Sound(byte[] data, string name, int start, int blocksPerChannel, int channels, double exactSampleRate,
        bool isStream, bool loops)
        : base(name, isStream ? "PS2 ADPCM stream, no header" : "Sony VAG", channels, exactSampleRate,
            blocksPerChannel * BosSoundBank.SamplesPerBlock, loops)
    {
        _data = data;
        _start = start;
        _blocksPerChannel = blocksPerChannel;
        IsStream = isStream;
    }

    /// <summary>True for a headerless stream, false for a <c>VAGp</c> file.</summary>
    public bool IsStream { get; }

    /// <summary>
    ///     Whether a clump section may be a PS2 sound, judged from its first bytes: a <c>VAGp</c> header whose data
    ///     length fills the section, or a headerless stream's opening (<see cref="BosClumpSound.HeadLength" /> bytes of
    ///     well-formed blocks after an all-zero one). A voice bank opens as a stream does, so a <c>.vat</c> name is
    ///     refused; its lines need their directory (<see cref="BosVoiceBank" />).
    /// </summary>
    /// <param name="head">
    ///     The section's leading bytes: <see cref="BosClumpSound.HeadLength" />, or all of a shorter section.
    /// </param>
    /// <param name="sectionLength">The whole section's length.</param>
    /// <param name="name">The section's listed name.</param>
    public static new bool IsHead(ReadOnlySpan<byte> head, long sectionLength, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return TryReadHeader(head, sectionLength, out _, out _) || IsStreamHead(head, sectionLength, name);
    }

    /// <summary>Reads a whole section as one sound.</summary>
    /// <param name="section">The section's bytes; kept, not copied.</param>
    /// <param name="name">The section's listed name.</param>
    /// <param name="sound">The sound, when the section is one.</param>
    /// <param name="error">Why it is not, else empty.</param>
    public static bool TryRead(byte[] section, string name, out BosPs2Sound sound, out string error)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(name);
        sound = null!;
        error = string.Empty;
        if (TryReadHeader(section, section.Length, out var blocks, out var rate))
        {
            var last = BosSoundBank.VagHeaderLength + (blocks - 1) * BosSoundBank.BlockLength;
            var flag = blocks > 0 ? section[last + 1] : (byte)0;
            sound = new BosPs2Sound(section, name, BosSoundBank.VagHeaderLength,
                blocks - (flag == BosSoundBank.EndOfStreamFlag ? 1 : 0), 1, rate, false, flag == LoopRepeatFlag);
            return true;
        }

        if (!IsStreamHead(section, section.Length, name))
        {
            error = $"{name}: neither a VAGp file nor a headerless PS2 sound stream.";
            return false;
        }

        return TryReadStream(section, name, out sound, out error);
    }

    /// <inheritdoc />
    public override short[] Decode(CancellationToken cancellationToken = default)
    {
        var samples = new short[FrameCount * Channels];
        for (var channel = 0; channel < Channels; channel++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The first unit of a stereo stream is the right side, so the left one starts a unit later.
            var blocks = Channels == 1
                ? _data.AsSpan(_start, _blocksPerChannel * BosSoundBank.BlockLength)
                : Side(1 - channel);
            var decoded = BosSoundBank.Decode(blocks,
                new BosSound(0, 0, Name, SampleRate, 0, -1, 0, _blocksPerChannel, false));
            for (var frame = 0; frame < decoded.Length; frame++)
            {
                samples[frame * Channels + channel] = decoded[frame];
            }
        }

        return samples;
    }

    /// <summary>One side's blocks of a stereo stream, gathered from every second unit.</summary>
    /// <param name="unit">0 for the side the stream opens with, 1 for the other.</param>
    private byte[] Side(int unit)
    {
        var blocks = new byte[_blocksPerChannel * BosSoundBank.BlockLength];
        for (int from = unit * InterleaveLength, to = 0; to < blocks.Length; from += 2 * InterleaveLength)
        {
            var length = Math.Min(InterleaveLength, blocks.Length - to);
            _data.AsSpan(from, length).CopyTo(blocks.AsSpan(to));
            to += length;
        }

        return blocks;
    }

    /// <summary>Reads a headerless stream's channels and length from its marks (see the type remarks).</summary>
    private static bool TryReadStream(byte[] section, string name, out BosPs2Sound sound, out string error)
    {
        sound = null!;
        if (!AreBlocks(section))
        {
            error = $"{name}: the section holds blocks no PS2 encoder writes, so it is not one sound stream.";
            return false;
        }

        var flag = BosSoundBank.EndOfStreamFlag;
        var marks = Marks(section, flag);
        if (marks.Count == 0)
        {
            flag = LoopRepeatFlag;
            marks = Marks(section, flag);
        }

        var loops = flag == LoopRepeatFlag;
        var audible = loops ? 1 : 0;
        if (marks.Count == 1)
        {
            sound = new BosPs2Sound(section, name, 0, marks[0] + audible, 1, BosVoiceBank.SampleRate, true, loops);
            error = string.Empty;
            return true;
        }

        // Both sides stop at the same place of their own unit, so the marks lie one unit apart, the first in an even
        // unit.
        if (marks.Count == 2 && marks[1] - marks[0] == BlocksPerSide && marks[0] / BlocksPerSide % 2 == 0)
        {
            var perSide = marks[0] / (2 * BlocksPerSide) * BlocksPerSide + marks[0] % BlocksPerSide;
            sound = new BosPs2Sound(section, name, 0, perSide + audible, 2, BosSoundBank.SpuClockHz, true, loops);
            error = string.Empty;
            return true;
        }

        error = string.Create(CultureInfo.InvariantCulture,
            $"{name}: {marks.Count} end marks, where a mono stream has one and a stereo stream two, a unit apart.");
        return false;
    }

    /// <summary>The first three blocks at most that carry <paramref name="flag" />.</summary>
    private static List<int> Marks(ReadOnlySpan<byte> section, byte flag)
    {
        var marks = new List<int>(2);
        for (var at = 0; at < section.Length && marks.Count < 3; at += BosSoundBank.BlockLength)
        {
            if (section[at + 1] == flag)
            {
                marks.Add(at / BosSoundBank.BlockLength);
            }
        }

        return marks;
    }

    private static bool IsStreamHead(ReadOnlySpan<byte> head, long sectionLength, string name)
    {
        if (sectionLength < StreamUnitLength || sectionLength % StreamUnitLength != 0 ||
            head.Length < Math.Min(sectionLength, HeadLength) ||
            IsVoiceBankName(name))
        {
            return false;
        }

        head = head[..(int)Math.Min(sectionLength, HeadLength)];
        return !head[..BosSoundBank.BlockLength].ContainsAnyExcept((byte)0) && head.ContainsAnyExcept((byte)0) &&
               AreBlocks(head);
    }

    /// <summary>True when every 16-byte block names a filter, a shift and a flag the SPU2 has.</summary>
    private static bool AreBlocks(ReadOnlySpan<byte> blocks)
    {
        for (var at = 0; at < blocks.Length; at += BosSoundBank.BlockLength)
        {
            if (blocks[at] >> 4 > MaximumFilter || (blocks[at] & 0x0F) > MaximumShift || blocks[at + 1] > MaximumFlag)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A <c>VAGp</c> header whose big-endian data length fills the section, at a positive rate.</summary>
    private static bool TryReadHeader(ReadOnlySpan<byte> head, long sectionLength, out int blocks, out int sampleRate)
    {
        blocks = 0;
        sampleRate = 0;
        if (head.Length < BosSoundBank.VagHeaderLength ||
            BinaryPrimitives.ReadUInt32BigEndian(head) != BosSoundBank.VagMagic)
        {
            return false;
        }

        var dataLength = BinaryPrimitives.ReadInt32BigEndian(head[0xC..]);
        sampleRate = BinaryPrimitives.ReadInt32BigEndian(head[0x10..]);
        blocks = dataLength / BosSoundBank.BlockLength;
        return dataLength > 0 && dataLength % BosSoundBank.BlockLength == 0 && sampleRate > 0 &&
               dataLength + (long)BosSoundBank.VagHeaderLength == sectionLength;
    }
}
