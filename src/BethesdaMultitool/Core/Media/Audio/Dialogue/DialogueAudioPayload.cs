using BethesdaMultitool.Core.Media.Audio.Fuz;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>Prepares one selected voice payload without decoding its codec or changing its original container.</summary>
internal sealed class DialogueAudioPayload
{
    private DialogueAudioPayload(ReadOnlyMemory<byte> audio, FuzDocument? container)
    {
        Audio = audio;
        Container = container;
    }

    /// <summary>The original audio bytes, or the strictly delimited RIFF inside a FUZ.</summary>
    internal ReadOnlyMemory<byte> Audio { get; }

    /// <summary>The original container identity and undecoded embedded LIP, when the selected entry is a FUZ.</summary>
    internal FuzDocument? Container { get; }

    /// <summary>Decodes the LIP belonging to this exact prepared FUZ without rereading a companion or replacing audio.</summary>
    /// <remarks>An absent or unsupported grid leaves the original audio usable; cancellation is never normalized.</remarks>
    internal (LipTimeline? Timeline, string? Error) ReadEmbeddedLip(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Container is not { HasLip: true } container)
        {
            return (null, null);
        }
        try
        {
            return (LipDecoder.Decode(container.Lip.Span, cancellationToken), null);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return (null, exception.Message);
        }
    }

    /// <summary>Recognizes the container by the selected catalog path, never by a coincidental embedded RIFF.</summary>
    internal static bool IsFuz(string path) =>
        Path.GetExtension(path).Equals(".fuz", StringComparison.OrdinalIgnoreCase);

    /// <summary>Preserves the existing 64 MiB voice limit; FUZ has its reader's smaller bound.</summary>
    internal static long ReadLimit(string path) => IsFuz(path) ? FuzReader.MaximumEncodedBytes : 64L * 1024 * 1024;

    /// <summary>Checks the exact selected source/response metadata before any container preparation.</summary>
    /// <remarks>BSA sizes describe stored bytes. They are compared to the returned catalog identity, not expanded data.</remarks>
    internal static bool MatchesSource(GameFileEntry selected, GameFileReadResult read) =>
        string.Equals(read.Entry.Source, selected.Source, StringComparison.Ordinal) &&
        string.Equals(read.Entry.Path.Replace('\\', '/'), selected.Path.Replace('\\', '/'),
            StringComparison.OrdinalIgnoreCase) && read.Entry.Size == selected.Size;

    /// <summary>Splits only a declared FUZ; malformed containers fail before a native codec can be offered bytes.</summary>
    /// <remarks>The caller retains its browser lease and checks the response generation before publication.</remarks>
    internal static DialogueAudioPayload Create(GameFileEntry selected, GameFileReadResult read,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(read);
        cancellationToken.ThrowIfCancellationRequested();
        if (!MatchesSource(selected, read))
        {
            throw new InvalidDataException("The cataloged source did not supply these voice bytes.");
        }
        if (read.Data.LongLength > ReadLimit(selected.Path))
        {
            throw new NotSupportedException("The voice payload exceeds its preview size limit.");
        }

        var container = IsFuz(selected.Path) ? FuzReader.Read(read.Data, cancellationToken) : null;
        cancellationToken.ThrowIfCancellationRequested();
        return new DialogueAudioPayload(container?.Audio ?? read.Data, container);
    }
}
