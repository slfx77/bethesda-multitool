// The sample format is taken from daggerfall-unity's DaggerfallConnect API (MIT License),
//   https://github.com/Interkarma/daggerfall-unity — Assets/Scripts/API/SndFile.cs, whose reader
//   wraps each record's bytes in a PCM WAVE header at 11,025 Hz. License texts are collected
//   centrally in THIRD_PARTY_LICENSES.

using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Daggerfall's sound archive, <c>DAGGER.SND</c>: a number-record XnGine BSA whose records are
///     raw, headerless 8-bit unsigned PCM at 11,025 Hz, mono. Records are addressed by INDEX, since
///     retail repeats one id.
///     <para>
///         Measured on retail (2026-09-03): 459 records, ids 0-11,462 with id 220 used twice, one
///         zero-length record, and the longest 93,717 bytes (8.5 seconds). Sample means cluster on
///         128, the silence level for unsigned 8-bit audio.
///     </para>
///     <para>
///         The 1995 demos ship it in Arena's container instead (<see cref="DaggerfallArenaFormArchive" />), each
///         record NAMED by its id in decimal. Measured 2026-10-14: 103 records named <c>001</c> to <c>103</c> (no
///         gap, no repeat, <c>019</c> stored last), identical in both demos; 13 of their payloads are byte-identical to
///         retail records, and all 13 sit at the same numeric id there (none at another).
///     </para>
/// </summary>
internal sealed class DaggerfallSoundFile
{
    /// <summary>The archive's file name.</summary>
    public const string FileName = "DAGGER.SND";

    /// <summary>Sample rate of every record.</summary>
    public const int SampleRate = 11025;

    /// <summary>Bit depth of every record.</summary>
    public const int BitsPerSample = 8;

    /// <summary>Channel count of every record.</summary>
    public const int Channels = 1;

    private readonly byte[] _bytes;
    private readonly IReadOnlyList<XnGineBsaEntry> _entries;

    private DaggerfallSoundFile(byte[] bytes, IReadOnlyList<XnGineBsaEntry> entries)
    {
        _bytes = bytes;
        _entries = entries;
    }

    /// <summary>Records in the archive.</summary>
    public int Count => _entries.Count;

    /// <summary>Opens a DAGGER.SND from disk: the retail XnGine form, or the 1995 demos' Arena form.</summary>
    public static DaggerfallSoundFile Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var arenaForm = DaggerfallArenaFormArchive.TryRead(path, SoundIdOf, "a decimal number (001)");
        if (arenaForm is not null)
        {
            return new DaggerfallSoundFile(File.ReadAllBytes(path), arenaForm);
        }

        var archive = XnGineBsaParser.Parse(path);
        if (!archive.IsNumbered)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(path)}' is a name-record BSA; DAGGER.SND is number-record.");
        }

        return new DaggerfallSoundFile(File.ReadAllBytes(path), archive.Entries);
    }

    /// <summary>
    ///     The DAGGER.SND of a data directory: the loose file, else the one its PACKED.DAT holds (the 1.0 CD,
    ///     <see cref="ClassicPackedArchive" />), decoded in memory; null when the directory holds neither.
    /// </summary>
    /// <param name="directory">The data directory (ARENA2).</param>
    /// <returns>The archive, or null.</returns>
    public static DaggerfallSoundFile? OpenInDirectory(string directory)
    {
        return OpenInDirectory(directory, out _);
    }

    /// <summary>
    ///     <see cref="OpenInDirectory(string)" />, with what went wrong when the directory's PACKED.DAT was tried and
    ///     served no DAGGER.SND (<see cref="ClassicPackedArchive.Describe" />); null when the loose file or the packed
    ///     one was read, or neither exists.
    /// </summary>
    /// <param name="directory">The data directory (ARENA2).</param>
    /// <param name="packedFailure">The container and the cause, or null.</param>
    /// <returns>The archive, or null.</returns>
    internal static DaggerfallSoundFile? OpenInDirectory(string directory, out string? packedFailure)
    {
        ArgumentNullException.ThrowIfNull(directory);
        packedFailure = null;
        var path = Path.Combine(directory, FileName);
        if (File.Exists(path))
        {
            return Open(path);
        }

        return ClassicPackedArchive.Find(directory, FileName) is { } source
            ? OpenPacked(source, out packedFailure)
            : null;
    }

    /// <summary>
    ///     The packed DAGGER.SND <paramref name="source" /> names, or null when its container holds none.
    /// </summary>
    /// <param name="source">The packed source (<see cref="ClassicPackedArchive.Find" />).</param>
    /// <param name="failure">When null is returned, the container and the cause; else null.</param>
    /// <returns>The archive, or null.</returns>
    internal static DaggerfallSoundFile? OpenPacked(ClassicPackedSource source, out string? failure)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ClassicPackedArchive.TryRead(source, out var reason) is not { } bytes)
        {
            failure = ClassicPackedArchive.Describe(source, reason ?? ClassicPackedArchive.ContainerUnreadReason);
            return null;
        }

        failure = null;
        return FromBytes(bytes, source.Label);
    }

    /// <summary>A DAGGER.SND held in memory: the retail XnGine number-record form only.</summary>
    /// <param name="bytes">The whole archive.</param>
    /// <param name="name">What the archive is called in messages.</param>
    /// <returns>The archive.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a number-record XnGine BSA.</exception>
    internal static DaggerfallSoundFile FromBytes(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        var archive = XnGineBsaParser.TryParse(bytes, name) ?? throw new InvalidDataException(
            $"'{name}' is not an XnGine BSA: the trailing directory does not tile it.");
        return archive.IsNumbered
            ? new DaggerfallSoundFile(bytes, archive.Entries)
            : throw new InvalidDataException($"'{name}' is a name-record BSA; DAGGER.SND is number-record.");
    }

    /// <summary>The sound id at an index.</summary>
    public uint SoundId(int index)
    {
        return _entries[index].Id ?? throw new InvalidDataException($"DAGGER.SND record {index} has no id.");
    }

    /// <summary>The first index carrying a sound id, or -1.</summary>
    public int IndexOf(uint soundId)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Id == soundId)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The raw PCM samples of one record.</summary>
    public ReadOnlyMemory<byte> Samples(int index)
    {
        var entry = _entries[index];
        if (entry.Offset < 0 || entry.Size < 0 || entry.Offset + entry.Size > _bytes.Length)
        {
            throw new InvalidDataException(
                $"DAGGER.SND record {index} ({entry.Offset}+{entry.Size}) lies outside the {_bytes.Length}-byte archive.");
        }

        return new ReadOnlyMemory<byte>(_bytes, (int)entry.Offset, entry.Size);
    }

    /// <summary>The playing time of one record.</summary>
    public double DurationSeconds(int index)
    {
        return Samples(index).Length / (double)SampleRate;
    }

    /// <summary>One record as a complete PCM WAVE file.</summary>
    public byte[] ToWav(int index)
    {
        return WavWriter.BuildPcm(Samples(index).Span, SampleRate, BitsPerSample, Channels);
    }

    /// <summary>
    ///     The sound id an Arena-form entry name spells: the whole name in decimal digits, else null. Explore's record
    ///     player reads the 1995 demos' archive by the same rule (<c>DaggerfallSoundSource</c>).
    /// </summary>
    internal static uint? SoundIdOf(string name)
    {
        foreach (var c in name)
        {
            if (!char.IsAsciiDigit(c))
            {
                return null;
            }
        }

        return uint.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
    }
}
