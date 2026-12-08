using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Reads the selected line's LIP companion for the speaker preview under explicit browser-source ownership. The
///     Inspect LIP dialog left Source details on 2026-12-08 (owner); the CLI <c>lip inspect</c> command still shows
///     the raw samples.
/// </summary>
internal static class DialogueLipInspector
{
    /// <summary>Checks the catalog identity and bounded bytes before decoding; the caller retains the source lease.</summary>
    internal static LipTimeline ReadTimeline(BethesdaBrowseSource source, GameFileEntry companion, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (companion.Size < 0 || companion.Size > LipDecoder.MaximumEncodedBytes)
            throw new InvalidDataException(Strings.Get("DialogueLip_SizeLimit"));
        var read = source.Session.FileSystem.TryReadAllBytesBounded(companion.Path, LipDecoder.MaximumEncodedBytes)
            ?? throw new InvalidDataException(Strings.Get("DialogueLip_Unreadable"));
        token.ThrowIfCancellationRequested();
        if (!string.Equals(read.Entry.Source, companion.Source, StringComparison.Ordinal) ||
            !string.Equals(read.Entry.Path.Replace('\\', '/'), companion.Path.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase) ||
            read.Entry.Size != companion.Size)
            throw new InvalidDataException(Strings.Get("DialogueLip_ProvenanceChanged"));
        // BSA catalog sizes can describe compressed storage. The bounded reader limits expanded bytes.
        return LipDecoder.Decode(read.Data, token);
    }
}
