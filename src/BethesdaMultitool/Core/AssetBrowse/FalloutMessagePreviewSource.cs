using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Explore &gt; Assets' table of a Fallout (1997) or Fallout 2 (1998) <c>.MSG</c> message file (F12-TEXT,
///     <see cref="AssetPreviewSurface.Messages" />): one row per entry in file order, its label, speech field and text
///     (<see cref="FalloutMessageLine" />), every copy of a repeated number included; the pane's "Filter lines" box keeps
///     the rows whose label, speech field or text holds what is typed (<see cref="FalloutMessageLine.Filter" />).
///     <para>
///         Routed by name, without a read (<see cref="IsCandidate" />): a <c>.MSG</c> leaf of a Fallout or Fallout 2
///         install, or of ANY source opened without a classic profile (a plain folder, an archive opened by itself, a
///         modern game's Data folder: <c>AssetBrowseSession.OpenFolder</c>, <c>OpenArchive</c> and
///         <c>BethesdaBrowseSource</c>'s Data folders give none), since the format does not depend on the game and a
///         Fallout install's loose DATA folder opens that way. Whether such a source is inside a Fallout install is a
///         disk question that routing, on the window's thread and byte-free, does not ask. So the table decides after
///         its read instead (<see cref="ShowsTable" />): in a source without a profile a file of which no entry reads
///         (an Outlook <c>.msg</c>, for one) shows the no-preview line it showed before this surface. A <c>.MSG</c> of
///         another game's install keeps the Text fallback (no other build of the corpus ships one loose). The file is
///         read through the source's own mount, the copy it holds, at most <see cref="MaximumBytes" /> (1 MiB; the
///         largest shipped is COMBATAI.MSG, 172,423 bytes on the Fallout 2 CD).
///     </para>
/// </summary>
internal static class FalloutMessagePreviewSource
{
    /// <summary>The most bytes of a message file the table reads.</summary>
    internal const long MaximumBytes = 1 << 20;

    /// <summary>
    ///     Whether a node is a message file the table shows: a <c>.MSG</c> leaf, in any case, of a source
    ///     <see cref="TakesSource" /> takes. Decided byte-free.
    /// </summary>
    /// <param name="snapshot">The current source opening, or null when no source is attached.</param>
    /// <param name="node">The node.</param>
    /// <returns>True for a message file of a Fallout install or of a source without a classic profile.</returns>
    internal static bool IsCandidate(BrowserSnapshot? snapshot, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind is not (AssetNodeKind.Folder or AssetNodeKind.Actor) &&
               HasExtension(node, FalloutMessageRecordSource.Extension) && TakesSource(snapshot);
    }

    /// <summary>
    ///     Whether a source opening is one whose Fallout text files the pane routes to its two surfaces: a Fallout or
    ///     Fallout 2 install, or any source opened without a classic profile (a plain folder, an archive opened by
    ///     itself, a modern Data folder). Null, another kind of source or another game's install is not. Byte-free: the
    ///     surfaces decide after their read whether a file of a source without a profile is one of theirs.
    /// </summary>
    /// <param name="snapshot">The current source opening, or null.</param>
    /// <returns>True when the pane reads them.</returns>
    internal static bool TakesSource(BrowserSnapshot? snapshot)
    {
        if (snapshot?.Source is not BethesdaBrowseSource source)
        {
            return false;
        }

        return source.Session.Profile is null or { Game: BethesdaGame.Fallout1 or BethesdaGame.Fallout2 };
    }

    /// <summary>Whether a node's file name ends in an extension (with its dot), ignoring case, and has a stem.</summary>
    /// <param name="node">The node.</param>
    /// <param name="extension">The extension, dot included (<c>.MSG</c>).</param>
    /// <returns>True when it does.</returns>
    internal static bool HasExtension(AssetNode node, string extension)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(extension);
        var name = EnginePath.FileName(node.VirtualPath);
        return name.Length > extension.Length && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Reads a message file's lines through the source's mount (the winning copy), as
    ///     <see cref="FalloutMessageFile.ReadEntries" /> reads them.
    /// </summary>
    /// <param name="session">The opened source the node belongs to.</param>
    /// <param name="node">The message file.</param>
    /// <param name="cancellationToken">Checked before the read.</param>
    /// <returns>The lines, or null when no layer holds a readable copy within <see cref="MaximumBytes" />.</returns>
    internal static IReadOnlyList<FalloutMessageLine>? TryLoad(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        cancellationToken.ThrowIfCancellationRequested();
        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, MaximumBytes);
        if (read is null)
        {
            return null;
        }

        var lines = FalloutMessageLine.Of(FalloutMessageFile.ReadEntries(read.Data));
        if (!lines.Any(static line => line.Speech.Length > 0))
        {
            return lines;
        }

        var sound = Folder(session.Root, "sound");
        if (sound is null || Folder(sound, "speech") is not { } speech)
        {
            return lines;
        }

        // The field names a stem. Two different head folders may carry it in a custom install.
        var audio = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var head in speech.Children.Where(static child => child.Kind == AssetNodeKind.Folder))
        {
            foreach (var leaf in head.Children)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (leaf.Kind != AssetNodeKind.Audio || leaf.Name.Length <= 4 ||
                    !leaf.Name.EndsWith(".acm", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var stem = Path.GetFileNameWithoutExtension(leaf.Name);
                if (!audio.TryAdd(stem, leaf.VirtualPath))
                {
                    audio[stem] = null;
                }
            }
        }

        return lines.Select(line => line with { AudioVirtualPath = audio.GetValueOrDefault(line.Speech) }).ToArray();
    }

    private static AssetNode? Folder(AssetNode parent, string name) =>
        parent.Children.FirstOrDefault(child => child.Kind == AssetNodeKind.Folder &&
            string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Whether the lines read are shown as the table: always in a source opened with a profile (a Fallout install,
    ///     where an empty message file is an empty table), and in a source without one only when an entry read, so a
    ///     file of another kind under the name (an Outlook <c>.msg</c>) keeps the no-preview line.
    /// </summary>
    /// <param name="session">The opened source.</param>
    /// <param name="lines">The lines <see cref="TryLoad" /> read.</param>
    /// <returns>True when the table shows them.</returns>
    internal static bool ShowsTable(AssetBrowseSession session, IReadOnlyList<FalloutMessageLine> lines)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(lines);
        return session.Profile is not null || lines.Count > 0;
    }
}
