using System.Text;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Why a Redguard voice line did not come out of a source.</summary>
internal enum RedguardVoiceRefusal
{
    /// <summary>The line was read.</summary>
    None,

    /// <summary>The source holds no loose text database of the name <c>SYSTEM.INI</c> gives.</summary>
    NoDatabase,

    /// <summary>The database holds no voiced record with the tag.</summary>
    NoVoicedLine
}

/// <summary>
///     One Redguard voice line read for the player, or the reason it was not: the tag, the text database it was read
///     from (the name <c>SYSTEM.INI</c> gives), the RIFF/WAV and its length in seconds.
/// </summary>
/// <param name="Tag">The record's 4-character tag.</param>
/// <param name="Database">The text database's file name, such as ENGLISH.RTX or ENGDEMO.RTX.</param>
/// <param name="Refusal">Why there is no audio, or <see cref="RedguardVoiceRefusal.None" />.</param>
/// <param name="Audio">The line as a mono PCM RIFF/WAV, or null when refused.</param>
/// <param name="DurationSeconds">The line's length, from its sound header; 0 when refused.</param>
internal sealed record RedguardVoiceLine(
    string Tag,
    string Database,
    RedguardVoiceRefusal Refusal,
    PlayableAudio? Audio,
    double DurationSeconds);

/// <summary>
///     Explore &gt; Data &gt; Records' Play for a Redguard voice line: an <c>RTXT</c> record
///     (<see cref="RedguardTextRecordSource" />) whose <c>Voiced</c> field is true names its 4-character tag, and the
///     line is read from Explore's source through the text database's index (<see cref="RedguardRtxFile.ReadLine" />)
///     and wrapped as a mono PCM WAV, the bytes <c>audio decode -e &lt;tag&gt;</c> writes. Before this route the voice
///     acting played only through that command: the Assets pane lists the database as one text file
///     (<see cref="AssetAudioSource" /> plays one file as one sound), and the record view showed only the line's
///     rate, depth and duration.
///     <para>
///         The database is the one <c>SYSTEM.INI</c>'s <c>[system] rtx_filename</c> names in the source, else
///         <c>ENGLISH.RTX</c>, the rule the record source follows (<see cref="RedguardSystemIni" />): ENGLISH.RTX on
///         Steam and the retail disc (184,687,877 bytes, 3,933 voiced lines), ENGDEMO.RTX in the 1998 demo (172
///         voiced). It is read where it lies on disk, a loose file of the source's winning layer; a source whose copy
///         sits in an archive is refused by name (<see cref="RedguardVoiceRefusal.NoDatabase" />), not read whole.
///     </para>
/// </summary>
internal static class RedguardVoiceSource
{
    /// <summary>The field <see cref="RedguardTextRecordSource.Build" /> stores the tag under.</summary>
    private const string TagField = "Tag";

    /// <summary>The field under which <see cref="RedguardTextRecordSource.Build" /> stores the voiced flag.</summary>
    private const string VoicedField = "Voiced";

    /// <summary>A bound on reading <c>SYSTEM.INI</c>: 5,230 bytes ship on Steam, 5,290 in the demo.</summary>
    private const long MaximumSystemIniBytes = 1024 * 1024;

    /// <summary>The tag of a voiced <c>RTXT</c> record, or null for a text-only line or any other object.</summary>
    /// <param name="record">A Data &gt; Records node's data object.</param>
    /// <returns>The 4-character tag, such as zbza.</returns>
    public static string? TagOf(object? record)
    {
        return record is GenericEsmRecord { RecordType: RedguardTextRecordSource.TextRecordType } text
               && text.Fields.TryGetValue(VoicedField, out var voiced) && voiced is true
               && text.Fields.TryGetValue(TagField, out var tag) && tag is string { Length: > 0 } name
            ? name
            : null;
    }

    /// <summary>
    ///     The text database's file name in <paramref name="fileSystem" />: <c>SYSTEM.INI</c>'s <c>[system]
    ///     rtx_filename</c>, else <c>ENGLISH.RTX</c> (<see cref="RedguardSystemIni.TextDatabaseNameOf" />).
    /// </summary>
    /// <param name="fileSystem">The source's file system, rooted at the game folder.</param>
    /// <returns>The file name.</returns>
    public static string DatabaseName(IGameFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        var ini = fileSystem.TryReadAllBytesBounded(RedguardSystemIni.FileName, MaximumSystemIniBytes);
        return ini is null
            ? RedguardRtxFile.FileName
            : RedguardSystemIni.TextDatabaseNameOf(Encoding.Latin1.GetString(ini.Data)) ?? RedguardRtxFile.FileName;
    }

    /// <summary>Reads the voice line tagged <paramref name="tag" /> from the source's text database.</summary>
    /// <param name="fileSystem">The source's file system, rooted at the game folder.</param>
    /// <param name="tag">The record's 4-character tag.</param>
    /// <param name="cancellationToken">Observed before each read.</param>
    /// <returns>The line, or the reason it was refused.</returns>
    /// <exception cref="InvalidDataException">The database is not what the format states.</exception>
    public static RedguardVoiceLine Read(IGameFileSystem fileSystem, string tag,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(tag);
        cancellationToken.ThrowIfCancellationRequested();

        return ReadDatabase(fileSystem, DatabaseName(fileSystem), tag, cancellationToken);
    }

    internal static RedguardVoiceLine ReadDatabase(IGameFileSystem fileSystem, string database, string tag,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (LoosePath(fileSystem, database) is not { } path)
        {
            return new RedguardVoiceLine(tag, database, RedguardVoiceRefusal.NoDatabase, null, 0);
        }

        cancellationToken.ThrowIfCancellationRequested();
        RedguardRtxLine? line;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            line = RedguardRtxFile.ReadLine(stream, database, tag);
        }

        if (line is not { Entry.Sound: { } sound } || line.Samples.Length == 0)
        {
            return new RedguardVoiceLine(tag, database, RedguardVoiceRefusal.NoVoicedLine, null, 0);
        }

        // Mono, and the samples already in WAV's own conventions (8-bit unsigned, 16-bit signed little-endian).
        var riff = WavWriter.BuildPcm(line.Samples, sound.SampleRate, sound.BitsPerSample, 1);
        return new RedguardVoiceLine(line.Entry.Tag, database, RedguardVoiceRefusal.None,
            new PlayableAudio(riff, sound.SampleRate, sound.BitsPerSample, 1), sound.DurationSeconds);
    }

    /// <summary>
    ///     The file's path on disk when the source's winning copy of <paramref name="name" /> is a loose file (its
    ///     layer's label is a directory), else null.
    /// </summary>
    private static string? LoosePath(IGameFileSystem fileSystem, string name)
    {
        if (fileSystem.TryStat(name) is not { } entry || !Directory.Exists(entry.Source))
        {
            return null;
        }

        var path = Path.Combine(entry.Source, entry.Path.Replace('\\', Path.DirectorySeparatorChar));
        return File.Exists(path) ? path : null;
    }
}
