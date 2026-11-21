using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>Which of Morrowind's two layouts held a voice line's file.</summary>
internal enum MorrowindVoiceLayout
{
    /// <summary>The PC layout: <c>Sound\</c> and the stored path, read through the Explore mount.</summary>
    DataFilesSound,

    /// <summary>The Xbox discs' layout: the stored path less <c>Vo\</c>, as .wav, above Data Files.</summary>
    XboxDiscRoot
}

/// <summary>Where a voiced INFO's file was found: its path in its layout, and the layout.</summary>
/// <param name="Path">The path relative to Data Files (PC) or to the folder above it (Xbox).</param>
/// <param name="Layout">The layout that held it.</param>
internal sealed record MorrowindVoiceLocation(string Path, MorrowindVoiceLayout Layout);

/// <summary>A voice line ready for the player.</summary>
/// <param name="Location">Where the file was found.</param>
/// <param name="Audio">
///     The bytes to play: Shared's decode of an Xbox IMA ADPCM .wav as a 16-bit PCM RIFF, or the file as it is (the
///     PC's MP3, which the platform player opens).
/// </param>
/// <param name="ConvertedPcm">Whether <paramref name="Audio" /> is the PCM this route wrote.</param>
/// <param name="SampleRate">The decoded rate in Hz, or 0 for a file passed through.</param>
/// <param name="Channels">The decoded channel count, or 0 for a file passed through.</param>
/// <param name="DurationSeconds">The decoded length in seconds, or 0 for a file passed through.</param>
internal sealed record MorrowindVoiceAudio(MorrowindVoiceLocation Location, byte[] Audio, bool ConvertedPcm,
    int SampleRate, int Channels, double DurationSeconds);

/// <summary>
///     A Morrowind INFO's voice line (MW-XBOX-VOICE). The INFO names its file in SNAM
///     (<see cref="BethesdaMultitool.Core.Formats.Tes3.Tes3InfoDetail.SoundFile" />), a path under the sound
///     folder such as <c>Vo\a\f\Hlo_AF000e.mp3</c>, the same text in the PC master and both Xbox masters (4,513
///     voiced INFOs in the 2002 Xbox and the Steam Morrowind.esm, 6,075 in the Game of the Year Xbox master, every
///     one of DIAL type Voice, every path beginning <c>Vo\</c> and ending <c>.mp3</c>; measured November 20, 2026).
///     <para>
///         Two layouts hold the files. The PC: <c>Data Files\Sound\</c> and the stored path, an MP3 (4,508 of the
///         4,513 in the Steam build; measured on the layout, not read in Morrowind.exe), read here through the
///         Explore mount of Data Files. The Xbox discs: no Sound folder and nothing in the nameless Morrowind.bsa (no
///         stored hash matches any spelling of the path); the file lies in the folder above Data Files, the disc root,
///         under the stored path less its leading <c>Vo\</c>, as a .wav in Xbox IMA ADPCM (2002: 4,494 of 4,513;
///         Game of the Year: 6,053 of 6,075; the rest are absent at the stored path). Inferred from the disc layout:
///         the disc root holds the PC's Sound\Cr, Sound\Fx and Sound\Vo with the first folder dropped (inter\,
///         guar\, a\f\ ...). Morrowind.xbe's loader strings are unread hints only ("regn\ ... vo\" at 0x34E284 to
///         0x34E2B0, "unable to open WAV file %s" at 0x34E2F8, ".mp3" at 0x34E348); the executable is not read.
///         Near misses on the 2002 disc, each finding 0: the PC rule, the .mp3 kept, the <c>Vo\</c> kept. The Game
///         of the Year disc also holds 15 MP3 files at its root, 13 beside a .wav of the same stem; this route asks
///         for the .wav, as for every other line; which file the engine takes when both share a stem is unread.
///     </para>
///     <para>
///         <see cref="Locate" /> asks the PC layout first, then the Xbox layout, so each build finds its own: no
///         Xbox disc has a Sound folder, and no PC install holds the Xbox tree above Data Files. The Xbox layout is
///         asked only when the mounted folder is named Data Files and the stored path has the Xbox shape. An Xbox
///         file is decoded by Shared through <see cref="XboxAdpcmWave" />, as the Assets pane and
///         <c>audio decode</c> decode it; BMT holds no ADPCM rule.
///     </para>
/// </summary>
internal static class MorrowindVoiceLine
{
    /// <summary>The folder inside Data Files the PC reads a stored sound path under.</summary>
    internal const string SoundFolder = "Sound";

    /// <summary>The folder Explore mounts for Morrowind, on the PC and on both Xbox discs.</summary>
    internal const string DataFilesFolder = "Data Files";

    /// <summary>The voice folder every stored path begins with; the Xbox discs drop it.</summary>
    private const string VoiceFolder = "Vo\\";

    /// <summary>The extension every stored path ends with.</summary>
    private const string StoredExtension = ".mp3";

    /// <summary>The extension of the Xbox discs' files.</summary>
    private const string XboxExtension = ".wav";

    /// <summary>The line's stored path (SNAM), or null when the INFO is not a voiced Morrowind INFO.</summary>
    internal static string? StoredPath(DialogueRecord info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.Tes3?.SoundFile is { Length: > 0 } stored ? stored : null;
    }

    /// <summary>
    ///     Whether a Dialogue row of <paramref name="info" /> may offer its Play button as far as Morrowind decides:
    ///     a Morrowind INFO only when it names a voice file (4,513 of the 2002 Xbox master's INFOs, all of DIAL type
    ///     Voice), every other game's INFO as before (its own route resolves it).
    /// </summary>
    internal static bool OffersPlay(DialogueRecord info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.Tes3 is null || StoredPath(info) is not null;
    }

    /// <summary>The PC layout's path, relative to Data Files: <c>Sound\</c> and the stored path.</summary>
    internal static string DataFilesPath(string stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        return SoundFolder + "\\" + VfsPath.Normalize(stored);
    }

    /// <summary>
    ///     The Xbox layout's path, relative to the folder above Data Files: the stored path less its leading
    ///     <c>Vo\</c>, its <c>.mp3</c> made <c>.wav</c>; null for a path of another shape.
    /// </summary>
    internal static string? XboxDiscPath(string stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var path = VfsPath.Normalize(stored);
        var stemLength = path.Length - VoiceFolder.Length - StoredExtension.Length;
        if (stemLength <= 0 || !path.StartsWith(VoiceFolder, StringComparison.OrdinalIgnoreCase) ||
            !path.EndsWith(StoredExtension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return string.Concat(path.AsSpan(VoiceFolder.Length, stemLength), XboxExtension);
    }

    /// <summary>
    ///     The folder above <paramref name="dataDirectory" /> when that folder is named Data Files (the Xbox disc
    ///     root), else null.
    /// </summary>
    internal static string? DiscRootOf(string? dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            return null;
        }

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        return Path.GetFileName(full).Equals(DataFilesFolder, StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(full)
            : null;
    }

    /// <summary>
    ///     Finds the file: the PC layout in <paramref name="dataFiles" /> (Explore's mount), then the Xbox layout in
    ///     the folder above <paramref name="dataDirectory" />. Null when neither holds it.
    /// </summary>
    internal static MorrowindVoiceLocation? Locate(IGameFileSystem dataFiles, string? dataDirectory, string stored)
    {
        ArgumentNullException.ThrowIfNull(dataFiles);
        ArgumentNullException.ThrowIfNull(stored);
        var pc = DataFilesPath(stored);
        if (dataFiles.Exists(pc))
        {
            return new MorrowindVoiceLocation(pc, MorrowindVoiceLayout.DataFilesSound);
        }

        if (XboxDiscPath(stored) is not { } disc || DiscRootOf(dataDirectory) is not { } root)
        {
            return null;
        }

        using var discRoot = new LooseFileSystem(root);
        return discRoot.Exists(disc) ? new MorrowindVoiceLocation(disc, MorrowindVoiceLayout.XboxDiscRoot) : null;
    }

    /// <summary>
    ///     Reads a located file, at most the dialogue player's 64 MiB, and prepares it for the player: an Xbox IMA
    ///     ADPCM .wav (found by its bytes) is decoded by Shared to 16-bit PCM; anything else passes through as it
    ///     is. Null when the file cannot be read.
    /// </summary>
    /// <exception cref="InvalidDataException">An Xbox ADPCM file is malformed (Shared's refusal, named).</exception>
    /// <exception cref="NotSupportedException">The file does not declare Xbox ADPCM before its data.</exception>
    internal static MorrowindVoiceAudio? Read(IGameFileSystem dataFiles, string? dataDirectory,
        MorrowindVoiceLocation location, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataFiles);
        ArgumentNullException.ThrowIfNull(location);
        cancellationToken.ThrowIfCancellationRequested();
        var limit = DialogueAudioPayload.ReadLimit(location.Path);
        var read = location.Layout == MorrowindVoiceLayout.DataFilesSound
            ? dataFiles.TryReadAllBytesBounded(location.Path, limit)
            : ReadFromDiscRoot(dataDirectory, location.Path, limit);
        if (read is null)
        {
            return null;
        }

        var bytes = read.Data;
        if (!RiffWaveFile.IsXboxAdpcm(bytes))
        {
            return new MorrowindVoiceAudio(location, bytes, false, 0, 0, 0);
        }

        var wave = XboxAdpcmWave.Read(bytes, location.Path, cancellationToken);
        return new MorrowindVoiceAudio(location, wave.DecodeToPcmWave(cancellationToken), true, wave.SampleRate,
            wave.Channels, wave.DurationSeconds);
    }

    /// <summary>Reads a file of the Xbox layout above Data Files; null when there is no such folder or file.</summary>
    private static GameFileReadResult? ReadFromDiscRoot(string? dataDirectory, string path, long limit)
    {
        if (DiscRootOf(dataDirectory) is not { } root)
        {
            return null;
        }

        using var discRoot = new LooseFileSystem(root);
        return discRoot.TryReadAllBytesBounded(path, limit);
    }
}
