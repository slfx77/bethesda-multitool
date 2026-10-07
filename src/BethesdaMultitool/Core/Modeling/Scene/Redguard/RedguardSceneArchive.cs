using System.Globalization;
using BethesdaMultitool.Core.Modeling.Xngine;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The map's own ROB as the scene read found it (cut-2 SCENE-3D plan, slice S2): the companion that answered, its
///     validated directory with the selected segments (<see cref="RedguardSceneRob.ReadDirectory" />), or why it is
///     unavailable. One map reads exactly one ROB, its own: a segment name is unique only inside its archive.
/// </summary>
/// <param name="ArchiveName">The ROB name the companion plan asked for (<c>&lt;stem&gt;.ROB</c>).</param>
/// <param name="File">The companion that answered, or null.</param>
/// <param name="Directory">The validated directory, or null.</param>
/// <param name="Reason">Why the ROB is unavailable, or null.</param>
internal sealed record RedguardSceneArchive(string ArchiveName, XnGineCompanionFile? File,
    RedguardSceneRobDirectory? Directory, string? Reason)
{
    /// <summary>Resolves, reads and validates the ROB through the scene's companion store.</summary>
    /// <param name="store">The scene read's companion store (its resolver and allowance).</param>
    /// <param name="archiveName">The ROB name.</param>
    /// <param name="requested">The safe segment names the map requests.</param>
    /// <param name="token">Cancels resolution and every bounded read.</param>
    /// <returns>The outcome; a missing or malformed ROB is an outcome with its reason, never an exception.</returns>
    public static RedguardSceneArchive Read(XnGineCompanionFiles store, string archiveName,
        IReadOnlyList<string> requested, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(archiveName);
        ArgumentNullException.ThrowIfNull(requested);
        var file = store.TryRead(archiveName, out var reason);
        token.ThrowIfCancellationRequested();
        if (file is null)
        {
            return new RedguardSceneArchive(archiveName, null, null, reason);
        }

        try
        {
            using var stream = new MemoryStream(file.Bytes, false);
            return new RedguardSceneArchive(archiveName, file, RedguardSceneRob.ReadDirectory(stream, requested, token),
                null);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return new RedguardSceneArchive(archiveName, file, null,
                file.FileName + " is not a readable ROB: " + error.Message);
        }
    }

    /// <summary>The container facts a selected segment's record is read under (<see cref="ClassicContainerFacts.ForRobSegment" />).</summary>
    /// <param name="segment">A segment of this ROB's directory.</param>
    /// <returns>The facts.</returns>
    /// <exception cref="InvalidOperationException">The ROB is unavailable.</exception>
    public ClassicContainerFacts SegmentFacts(RedguardSceneMeshBytes segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var file = File ?? throw new InvalidOperationException("The map's ROB is unavailable.");
        return ClassicContainerFacts.ForRobSegment(file.Item.Reference.Path, segment.Name, segment.Index,
            segment.EntryCount, segment.PayloadOffset, segment.Payload.Length, segment.TypeWord, segment.Header);
    }

    /// <summary>
    ///     The facts that name the map's ROB for the texture requests that belong to no segment (flats and terrain): the
    ///     directory's first entry, whose ROB stem is all the Redguard palette rule reads; null when the ROB is unavailable
    ///     (those requests then take the loose-mesh default palette, which the texture rows record).
    /// </summary>
    /// <returns>The facts, or null.</returns>
    public ClassicContainerFacts? PaletteFacts()
    {
        if (File is not { } file || Directory is not { } directory)
        {
            return null;
        }

        var first = directory.First;
        return ClassicContainerFacts.ForRobSegment(file.Item.Reference.Path, first.Name, first.Index,
            directory.EntryCount, first.PayloadOffset, first.Size, first.TypeWord, first.Header);
    }

    /// <summary>The provenance text of a segment's served record: the ROB occurrence, the segment and its header offset.</summary>
    /// <param name="segment">A segment of this ROB's directory.</param>
    /// <returns>The text.</returns>
    public string Provenance(RedguardSceneMeshBytes segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return string.Create(CultureInfo.InvariantCulture,
            $"{File?.Item.Reference.Path ?? ArchiveName}#{segment.Name}@{segment.HeaderOffset}");
    }
}
