namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The record files an actor service was built from, in the order it read them, as they were when it was attached:
///     one plugin, a selected load order, or a memory dump followed by its companion master. Stated once on the UI
///     thread with one stat per file; <see cref="ActorSourceContent" /> reads them in full later, on a background
///     thread, and refuses the open when any of them has changed since.
/// </summary>
internal sealed class ActorRecordSources
{
    private ActorRecordSources(ActorThumbnailSourceKind kind, IReadOnlyList<ActorRecordFile> files)
    {
        Kind = kind;
        Files = files;
    }

    /// <summary>What the service was built from.</summary>
    internal ActorThumbnailSourceKind Kind { get; }

    /// <summary>The stated files in order; empty when any of them could not be stated.</summary>
    internal IReadOnlyList<ActorRecordFile> Files { get; }

    /// <summary>Whether every record file was stated; an unstated source never reaches the disk cache.</summary>
    internal bool IsStated => Files.Count > 0;

    /// <summary>States every record file by full path, length and write time.</summary>
    /// <param name="kind">What the service was built from.</param>
    /// <param name="paths">The record files in the order the service read them; for a dump, the dump first.</param>
    /// <returns>
    ///     The stated sources, or an unstated one (no files) when the list is empty or a path is null, blank, not fully
    ///     qualified or not an existing file.
    /// </returns>
    internal static ActorRecordSources Capture(ActorThumbnailSourceKind kind, IReadOnlyList<string?> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var files = new ActorRecordFile[paths.Count];
        for (var index = 0; index < files.Length; index++)
        {
            var path = paths[index];
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            {
                return new ActorRecordSources(kind, []);
            }

            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return new ActorRecordSources(kind, []);
            }

            files[index] = new ActorRecordFile(file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
        }

        return new ActorRecordSources(kind, files);
    }
}
