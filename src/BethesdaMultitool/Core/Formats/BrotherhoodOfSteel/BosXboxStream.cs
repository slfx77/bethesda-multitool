using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     A streamed sound of Fallout: Brotherhood of Steel's <b>Xbox</b> disc: the <c>.va1</c> music, ambience and speech
///     in SFX.CLP (2,918 sections) and VA1.CLP (410), headerless Xbox IMA ADPCM. The short effects are RIFF WAVE
///     (<see cref="BosXboxSound" />). Measured over the disc's 21,905 sections on December 15, 2026.
///     <para>
///         <b>A stream carries no rate and no channel count; the program gives both.</b> <c>default.xbe</c> sets up
///         three stream slots at <c>0x81C20</c> in format 0x0069: slot 0 at 48,000 Hz in stereo, slot 1 at 22,050 Hz in
///         mono, slot 2 at 22,050 Hz in stereo. It then calls SetPitch with 0 for slot 0 and -4,096 for the other two.
///         That replaces the pitch their rate gave them, 4,096 x log2(rate / 48,000), so they play an octave below
///         48,000 Hz: <b>24,000 Hz, not 22,050</b>. The PS2 disc holds the same 406 mono streams at 23,976.5625 Hz, and
///         with trailing silence left out the two lengths agree at 24,000 (median difference 7 ms) and not at 22,050
///         (258 ms).
///     </para>
///     <para>
///         <b>Channels.</b> A block is 36 bytes a channel and opens with a 4-byte header a channel: a sample, a step
///         index of at most 88 and a zero byte. A mono stream's second header is at byte 36, a stereo one's at byte 4,
///         and every stream fits exactly one of the two readings (3,217 mono, 111 stereo). 107 other sections, runs of
///         zeros and small numbers, fit both and are refused.
///     </para>
///     <para>
///         <b>Length.</b> The game plays the whole section, rounded down to 72 bytes (<c>0x812F0</c>), and so does this
///         reader: most sections end in up to two seconds of silence. Nothing in the stream says whether it loops; the
///         level script's argument does. The left side comes first, as in every Xbox ADPCM block.
///     </para>
/// </summary>
internal sealed class BosXboxStream : BosClumpSound
{
    /// <summary>The rate of slot 0, where the stereo streams play.</summary>
    public const int StereoSampleRate = 48000;

    /// <summary>The rate of slot 1, where the mono streams play (see the type remarks).</summary>
    public const int MonoSampleRate = 24000;

    /// <summary>The stream reader works in whole units of this many bytes, whatever the channels.</summary>
    private const int PlayedUnitLength = 2 * XboxImaAdpcm.BlockAlignPerChannel;

    private const int MaximumStepIndex = 88;

    private readonly byte[] _data;
    private readonly int _length;

    private BosXboxStream(byte[] data, string name, int length, int channels)
        : base(name, "Xbox ADPCM stream, no header", channels, channels == 2 ? StereoSampleRate : MonoSampleRate,
            length / (XboxImaAdpcm.BlockAlignPerChannel * channels) * XboxImaAdpcm.SamplesPerBlock, null)
    {
        _data = data;
        _length = length;
    }

    /// <summary>Whether a clump section may be such a stream, judged from its first bytes.</summary>
    /// <param name="head">
    ///     The section's leading bytes: <see cref="BosClumpSound.HeadLength" />, or all of a shorter section.
    /// </param>
    /// <param name="sectionLength">The whole section's length.</param>
    /// <param name="name">The section's listed name.</param>
    public static new bool IsHead(ReadOnlySpan<byte> head, long sectionLength, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var needed = (int)Math.Min(sectionLength, HeadLength);
        return sectionLength >= StreamUnitLength && head.Length >= needed && !IsVoiceBankName(name) &&
               ChannelsOf(head[..needed]) != 0;
    }

    /// <summary>Reads a whole section as one stream.</summary>
    /// <param name="section">The section's bytes; kept, not copied.</param>
    /// <param name="name">The section's listed name.</param>
    /// <param name="stream">The stream, when the section is one.</param>
    /// <param name="error">Why it is not, else empty.</param>
    public static bool TryRead(byte[] section, string name, out BosXboxStream stream, out string error)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(name);
        stream = null!;
        if (!IsHead(section, section.Length, name))
        {
            error = $"{name}: not a headerless Xbox sound stream.";
            return false;
        }

        var channels = ChannelsOf(section.AsSpan(0, Math.Min(section.Length, HeadLength)));
        var length = section.Length / PlayedUnitLength * PlayedUnitLength;
        if (!HasHeaders(section.AsSpan(0, length), channels))
        {
            error = $"{name}: a block header no Xbox ADPCM encoder writes, so it is not one sound stream.";
            return false;
        }

        stream = new BosXboxStream(section, name, length, channels);
        error = string.Empty;
        return true;
    }

    /// <inheritdoc />
    public override short[] Decode(CancellationToken cancellationToken = default)
    {
        var samples = new short[FrameCount * Channels];
        XboxImaAdpcm.DecodeBlocks(_data.AsSpan(0, _length), Channels, samples, 0, cancellationToken);
        return samples;
    }

    /// <summary>The one channel count whose block headers hold throughout, or 0 when neither or both do.</summary>
    private static int ChannelsOf(ReadOnlySpan<byte> blocks)
    {
        var mono = HasHeaders(blocks, 1);
        if (mono == HasHeaders(blocks, 2))
        {
            return 0;
        }

        return mono ? 1 : 2;
    }

    /// <summary>
    ///     True when every whole block opens with a step index the codec has and a zero byte, in each channel.
    /// </summary>
    private static bool HasHeaders(ReadOnlySpan<byte> blocks, int channels)
    {
        var blockLength = XboxImaAdpcm.BlockAlignPerChannel * channels;
        for (var at = 0; at + blockLength <= blocks.Length; at += blockLength)
        {
            for (var header = at; header < at + channels * 4; header += 4)
            {
                if (blocks[header + 2] > MaximumStepIndex || blocks[header + 3] != 0)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
