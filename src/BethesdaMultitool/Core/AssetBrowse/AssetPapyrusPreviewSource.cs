using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Explore &gt; Assets' preview of a compiled Papyrus script (<c>.pex</c>, <see cref="AssetPreviewSurface.Papyrus" />):
///     the view the Data tab's script links and the Papyrus window show (<see cref="PapyrusScriptViewer.FromBytes" />:
///     the decompiled source and the VM listing, or the parser's stated refusal), from one bounded read of the selected
///     occurrence through the source's own mount. A read that fails, or finds no copy within
///     <see cref="MaximumSourceBytes" />, is <see cref="PapyrusScriptViewer.Unreadable" /> with its reason named inside
///     the opened source (<see cref="SourcePathDisplay" />); nothing here throws for a file's content. Everything but
///     <see cref="IsCandidate" /> reads the disk: call it off the window's thread.
/// </summary>
internal static class AssetPapyrusPreviewSource
{
    /// <summary>The most bytes one preview reads: the bound of the model preview (<see cref="AssetNifPreviewSource" />).</summary>
    internal const int MaximumSourceBytes = AssetNifPreviewSource.MaximumSourceBytes;

    /// <summary>The reason shown for a script no layer serves within <see cref="MaximumSourceBytes" />.</summary>
    internal const string UnreadKey = "AssetPreview_PapyrusUnread";

    /// <summary>The Papyrus extension.</summary>
    private const string Extension = ".pex";

    /// <summary>
    ///     Whether a node is a script the Papyrus surface takes: a file whose name ends in <c>.pex</c>, in any case, of any
    ///     source. Decided by name, without a read; a folder or an actor is never one.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>True for a <c>.pex</c> file.</returns>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal static bool IsCandidate(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind is not (AssetNodeKind.Folder or AssetNodeKind.Actor) &&
               node.Name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Reads the selected script once and returns its view: "Scripts\X.pex from Skyrim - Misc.bsa" with the source and
    ///     the listing, the parser's refusal, or the read's failure.
    /// </summary>
    /// <param name="session">The opened source, held by the caller's lease.</param>
    /// <param name="node">A <c>.pex</c> occurrence of that source (<see cref="IsCandidate" />).</param>
    /// <param name="strings">The catalog the view's line is written from.</param>
    /// <param name="cancellationToken">Selection and source retirement cancellation.</param>
    /// <returns>The view; its message names paths inside the opened source only.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The node is not a <c>.pex</c> file.</exception>
    /// <exception cref="OperationCanceledException">The selection or the source was retired.</exception>
    internal static PapyrusScriptView Load(AssetBrowseSession session, AssetNode node, IStringCatalog strings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(strings);
        if (!IsCandidate(node))
        {
            throw new ArgumentException("The node is not a compiled Papyrus script.", nameof(node));
        }

        cancellationToken.ThrowIfCancellationRequested();
        GameFileReadResult? read;
        try
        {
            read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, MaximumSourceBytes);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidDataException
                                            or NotSupportedException)
        {
            // An archive entry that fails to extract: stated with its reason, never a crash of the pane.
            return PapyrusScriptViewer.Unreadable(node.VirtualPath,
                SourcePathDisplay.Shorten(failure.Message, session.SourcePath), null, strings);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (read is null)
        {
            return PapyrusScriptViewer.Unreadable(node.VirtualPath, strings.Format(UnreadKey, MaximumSourceBytes), null,
                strings);
        }

        // The layer that served the bytes, named inside the opened source: the archive's name for an opened archive,
        // "Data\Skyrim - Misc.bsa" for an archive inside an opened folder.
        var source = SourcePathDisplay.Shorten(read.Entry.Source, session.SourcePath);
        return PapyrusScriptViewer.FromBytes(read.Data, node.VirtualPath, source, null, strings);
    }
}
