using BethesdaMultitool.Core.Formats.Audio;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One spoken line of a level's voice bank (<see cref="BosVoiceBank" />), by itself: a mono stream with no header,
///     Sony ADPCM on the PS2 disc and Xbox ADPCM on the Xbox one. Measured over both discs' 52 banks on December 15,
///     2026.
///     <para>
///         <b>Which of the two</b> the bytes decide, the Sony reading first. A PS2 line is a run of well-formed 16-byte
///         blocks up to an end mark (flag 7) and zeros after it: 611 of that disc's 614 lines that hold bytes, and no
///         Xbox line. 14 of them would also pass as Xbox blocks, which is why that reading comes second. An Xbox line
///         opens every 36-byte block with a sample, a step index of at most 88 and a zero byte: 583 of 602.
///     </para>
///     <para>
///         <b>Rates.</b> 23,976.5625 Hz on the PS2 (<see cref="BosVoiceBank.SampleRate" />, the module's fixed pitch)
///         and 24,000 Hz on the Xbox (<see cref="BosXboxStream.MonoSampleRate" />). The 311 lines both discs hold end
///         within 9 ms of each other at those rates (median, silence left out); at the 22,050 Hz the Xbox program first
///         states they would be 905 ms apart.
///     </para>
///     <para>
///         <b>Two exceptions.</b> 19 Xbox entries, two recordings of one speaker (<c>gpsycho_idle_04b.vag</c>,
///         <c>gpsycho_death_05xd.vag</c>), are RIFF WAVE files in the same codec at 22,050 Hz; they are read by their
///         own header (<see cref="XboxAdpcmWave" />), and how the game plays them was not read. One PS2 recording,
///         <c>Ruby_24a.vag</c>, stored three times, holds neither form and is refused.
///     </para>
/// </summary>
internal sealed class BosVoiceLineSound : BosClumpSound
{
    private const int MaximumFilter = 4;
    private const int MaximumShift = 12;
    private const int MaximumStepIndex = 88;

    /// <summary>
    ///     The game plays an Xbox stream in whole units of this many bytes (<see cref="BosXboxStream" />).
    /// </summary>
    private const int XboxUnitLength = 2 * XboxImaAdpcm.BlockAlignPerChannel;

    private readonly byte[] _line;
    private readonly int _blocks;
    private readonly bool _isXbox;
    private readonly XboxAdpcmWave? _wave;

    private BosVoiceLineSound(byte[] line, string name, int blocks, bool isXbox)
        : base(name, isXbox ? "Xbox ADPCM voice line, no header" : "PS2 ADPCM voice line, no header", 1,
            isXbox ? BosXboxStream.MonoSampleRate : BosVoiceBank.SampleRate,
            blocks * (isXbox ? XboxImaAdpcm.SamplesPerBlock : BosSoundBank.SamplesPerBlock), isXbox ? null : false)
    {
        _line = line;
        _blocks = blocks;
        _isXbox = isXbox;
    }

    private BosVoiceLineSound(byte[] line, string name, XboxAdpcmWave wave)
        : base(name, "Xbox ADPCM voice line, RIFF WAVE", wave.Channels, wave.SampleRate, checked((int)wave.FrameCount),
            null)
    {
        _line = line;
        _wave = wave;
    }

    /// <summary>Whether a <c>.vag</c> entry may be such a line, judged from its first bytes.</summary>
    /// <param name="head">The entry's leading bytes: 4,096, or all of a shorter line.</param>
    /// <param name="length">The whole entry's length.</param>
    /// <param name="name">The entry's listed name.</param>
    public static new bool IsHead(ReadOnlySpan<byte> head, long length, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (IsLineName(name) && RiffWaveFile.IsXboxAdpcm(head))
        {
            return true;
        }

        var needed = (int)Math.Min(length, HeadLength);
        if (length < StreamUnitLength || length % StreamUnitLength != 0 || head.Length < needed || !IsLineName(name))
        {
            return false;
        }

        head = head[..needed];
        return AreSonyBlocks(head, out _) || AreXboxBlocks(head);
    }

    /// <summary>Reads a whole <c>.vag</c> entry as one line.</summary>
    /// <param name="line">The entry's bytes; kept, not copied.</param>
    /// <param name="name">The entry's listed name.</param>
    /// <param name="sound">The line, when the entry is one.</param>
    /// <param name="error">Why it is not, else empty.</param>
    public static bool TryRead(byte[] line, string name, out BosVoiceLineSound sound, out string error)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(name);
        sound = null!;
        error = string.Empty;
        if (IsLineName(name) && RiffWaveFile.IsXboxAdpcm(line))
        {
            return TryReadWave(line, name, out sound, out error);
        }

        if (line.Length >= StreamUnitLength && line.Length % StreamUnitLength == 0 && IsLineName(name))
        {
            if (AreSonyBlocks(line, out var end) && end >= 0)
            {
                sound = new BosVoiceLineSound(line, name, end, false);
                return true;
            }

            var played = line.AsSpan(0, line.Length / XboxUnitLength * XboxUnitLength);
            if (AreXboxBlocks(played))
            {
                sound = new BosVoiceLineSound(line, name, played.Length / XboxImaAdpcm.BlockAlignPerChannel, true);
                return true;
            }
        }

        error = $"{name}: neither a PS2 nor an Xbox voice line.";
        return false;
    }

    /// <inheritdoc />
    public override short[] Decode(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_wave is not null)
        {
            return _wave.Decode(cancellationToken);
        }

        if (!_isXbox)
        {
            return BosSoundBank.Decode(_line, new BosSound(0, 0, Name, SampleRate, 0, -1, 0, _blocks, false));
        }

        var samples = new short[FrameCount];
        XboxImaAdpcm.DecodeBlocks(_line.AsSpan(0, _blocks * XboxImaAdpcm.BlockAlignPerChannel), 1, samples, 0,
            cancellationToken);
        return samples;
    }

    private static bool TryReadWave(byte[] line, string name, out BosVoiceLineSound sound, out string error)
    {
        sound = null!;
        error = string.Empty;
        try
        {
            sound = new BosVoiceLineSound(line, name, XboxAdpcmWave.Read(line, name));
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            error = e.Message;
            return false;
        }
    }

    private static bool IsLineName(string name)
    {
        return Path.GetExtension(name.AsSpan()).Equals(".vag", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     True when every block names a filter, a shift and a flag the SPU2 has, up to the end mark.
    /// </summary>
    /// <param name="blocks">Whole 16-byte blocks.</param>
    /// <param name="end">The block that carries the end mark, or -1 when none does.</param>
    private static bool AreSonyBlocks(ReadOnlySpan<byte> blocks, out int end)
    {
        end = -1;
        for (var at = 0; at < blocks.Length; at += BosSoundBank.BlockLength)
        {
            if (blocks[at + 1] == BosSoundBank.EndOfStreamFlag)
            {
                end = at / BosSoundBank.BlockLength;
                return true;
            }

            if (blocks[at] >> 4 > MaximumFilter || (blocks[at] & 0x0F) > MaximumShift ||
                blocks[at + 1] > BosSoundBank.EndOfStreamFlag)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when every whole block opens with a step index the codec has and a zero byte.</summary>
    private static bool AreXboxBlocks(ReadOnlySpan<byte> blocks)
    {
        const int blockLength = XboxImaAdpcm.BlockAlignPerChannel;
        for (var at = 0; at + blockLength <= blocks.Length; at += blockLength)
        {
            if (blocks[at + 2] > MaximumStepIndex || blocks[at + 3] != 0)
            {
                return false;
            }
        }

        return true;
    }
}
