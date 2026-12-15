using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One sound of a Fallout: Brotherhood of Steel clump that is no RIFF WAVE: a Sony ADPCM sound of the PS2 disc
///     (<see cref="BosPs2Sound" />), an ADPCM stream of the Xbox disc (<see cref="BosXboxStream" />), or a spoken line
///     of either disc's voice banks (<see cref="BosVoiceLineSound" />). None of them names itself, and a clump lists
///     most sections by a hash, so the section's first bytes decide.
/// </summary>
internal abstract class BosClumpSound
{
    /// <summary>The bytes <see cref="IsHead" /> needs to tell a headerless stream from anything else.</summary>
    /// <remarks>
    ///     Measured over both discs' 42,997 sections on December 15, 2026: this much accepts all 10,187 sounds and,
    ///     names left out, six other sections, the voice banks refused by their <c>.vat</c> name. Heads of 64 to 1,024
    ///     bytes accept up to 2,239 sections of the Xbox disc as PS2 streams, and 4,096 bytes miss three of its own,
    ///     whose quiet openings fit both a mono and a stereo reading (one for 12,168 bytes).
    /// </remarks>
    public const int HeadLength = 16384;

    /// <summary>A headerless stream is never shorter: one read of the disc.</summary>
    public const int StreamUnitLength = 2048;

    private protected BosClumpSound(string name, string form, int channels, double exactSampleRate, int frameCount,
        bool? loops)
    {
        Name = name;
        Form = form;
        Channels = channels;
        ExactSampleRate = exactSampleRate;
        FrameCount = frameCount;
        Loops = loops;
    }

    /// <summary>The section's listed name, for messages and the output file's stem.</summary>
    public string Name { get; }

    /// <summary>What the sound is stored as, for reports.</summary>
    public string Form { get; }

    /// <summary>One, or two for a stereo stream.</summary>
    public int Channels { get; }

    /// <summary>The rate the console plays at.</summary>
    public double ExactSampleRate { get; }

    /// <summary><see cref="ExactSampleRate" /> as a WAV header holds it: 23,976.5625 Hz becomes 23,977.</summary>
    public int SampleRate => (int)Math.Round(ExactSampleRate);

    /// <summary>Samples in each channel.</summary>
    public int FrameCount { get; }

    /// <summary>Whether the encoder closed the sound as a loop; null where the form does not say.</summary>
    public bool? Loops { get; }

    /// <summary>Playing time on the console, a loop read once.</summary>
    public double DurationSeconds => FrameCount / ExactSampleRate;

    /// <summary>Whether a clump section may be such a sound, judged from its first bytes.</summary>
    /// <param name="head">The section's leading bytes: <see cref="HeadLength" />, or all of a shorter section.</param>
    /// <param name="sectionLength">The whole section's length.</param>
    /// <param name="name">The section's listed name.</param>
    public static bool IsHead(ReadOnlySpan<byte> head, long sectionLength, string name)
    {
        return BosVoiceLineSound.IsHead(head, sectionLength, name) || BosPs2Sound.IsHead(head, sectionLength, name) ||
               BosXboxStream.IsHead(head, sectionLength, name);
    }

    /// <summary>Reads a whole section as one sound, or returns null when it is none.</summary>
    /// <param name="section">The section's bytes; kept, not copied.</param>
    /// <param name="name">The section's listed name.</param>
    public static BosClumpSound? TryRead(byte[] section, string name)
    {
        if (BosVoiceLineSound.TryRead(section, name, out var line, out _))
        {
            return line;
        }

        if (BosPs2Sound.TryRead(section, name, out var ps2, out _))
        {
            return ps2;
        }

        return BosXboxStream.TryRead(section, name, out var xbox, out _) ? xbox : null;
    }

    /// <summary>Decodes the sound to signed 16-bit samples, left before right in a stereo one.</summary>
    /// <param name="cancellationToken">Observed while decoding.</param>
    public abstract short[] Decode(CancellationToken cancellationToken = default);

    /// <summary>The sound as a canonical PCM WAV at <see cref="SampleRate" />.</summary>
    /// <param name="cancellationToken">Observed while decoding.</param>
    public byte[] ToWave(CancellationToken cancellationToken = default)
    {
        return WavWriter.BuildPcm(MemoryMarshal.AsBytes(Decode(cancellationToken).AsSpan()), SampleRate, 16, Channels);
    }

    /// <summary>
    ///     True for a voice bank's name. A bank opens as a stream does, and its lines need their directory
    ///     (<see cref="BosVoiceBank" />).
    /// </summary>
    private protected static bool IsVoiceBankName(string name)
    {
        return Path.GetExtension(name.AsSpan()).Equals(".vat", StringComparison.OrdinalIgnoreCase);
    }
}
