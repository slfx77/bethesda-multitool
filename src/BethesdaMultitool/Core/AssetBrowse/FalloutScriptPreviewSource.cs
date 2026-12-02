using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Explore &gt; Assets' statement listing of a Fallout (1997) or Fallout 2 (1998) compiled script (<c>.INT</c>;
///     F12-TEXT, <see cref="AssetPreviewSurface.ScriptListing" />): the listing <c>export scripts</c> writes
///     (<see cref="FalloutScriptListing" />), message texts quoted by the list rule from the install's
///     <c>SCRIPTS.LST</c> and message files, cut at <see cref="FalloutRecordDetailBuilder.ListingLines" /> lines with a
///     last line saying how many more there are, as the script's record view cuts it.
///     <para>
///         THE GAME IS THE INSTALL'S, NEVER THE FILE'S: a <c>.INT</c> holds no magic and no version, and 7 opcode
///         values name another function in each game (fallout-classic.md). So the listing is written only with an
///         install's game (<see cref="Locate" />): the source's own profile when it was opened as a Fallout or
///         Fallout 2 install (its mount then gives the context), else the install found around the source's path
///         (<see cref="FalloutScriptInstall.TryLocate" />: an install root, its loose data folder, or a file inside it,
///         whose own mount, opened for the one listing and disposed after it, gives the context). Explore opens a DAT
///         that lies inside its install as that whole install (its planner places it), but opens a loose DATA folder as
///         a plain folder with no profile: there the second rule finds the install. A <c>.INT</c> with no Fallout
///         install around it is not listed: when its bytes have a Fallout script's shape (the tables locate and the
///         42-byte bootstrap is the standard one, both game-free) the pane says "This file does not say its game. Open
///         it inside its install." (<see cref="NoGameKey" />), as <c>export scripts</c> refuses a lone <c>.INT</c>;
///         any other file shows the no-preview line it showed before this surface.
///     </para>
///     <para>
///         The script is read through the source's mount, the copy the source holds, at most
///         <see cref="FalloutScriptFile.MaximumFileBytes" /> (the reader's own bound; the largest shipped, BHRNDDST on
///         the Fallout 2 CD, is 485,492 bytes); a script whose tables cannot be located gets the listing's own
///         "not read" header (<see cref="FalloutScriptListing.WriteUnread" />). Everything here but
///         <see cref="IsCandidate" /> reads the disk: call it off the window's thread.
///     </para>
/// </summary>
internal static class FalloutScriptPreviewSource
{
    /// <summary>The words shown for a Fallout script with no Fallout install around it.</summary>
    internal const string NoGameKey = "AssetPreview_ScriptListing_NoGame";

    /// <summary>The most bytes of <c>SCRIPTS.LST</c> the listing's context reads.</summary>
    private const long MaximumListBytes = 1 << 20;

    /// <summary>
    ///     Whether a node is a script the listing surface takes: a <c>.INT</c> leaf, in any case, of a Fallout or
    ///     Fallout 2 install or of a source opened without a classic profile
    ///     (<see cref="FalloutMessagePreviewSource.TakesSource" />). Decided byte-free.
    /// </summary>
    /// <param name="snapshot">The current source opening, or null when no source is attached.</param>
    /// <param name="node">The node.</param>
    /// <returns>True when the listing surface takes it.</returns>
    internal static bool IsCandidate(BrowserSnapshot? snapshot, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind is not (AssetNodeKind.Folder or AssetNodeKind.Actor) &&
               FalloutMessagePreviewSource.HasExtension(node, FalloutScriptInstall.ScriptExtension) &&
               FalloutMessagePreviewSource.TakesSource(snapshot);
    }

    /// <summary>
    ///     The game a source's scripts are listed with, and the install whose mount gives the listing its context: the
    ///     source's own profile when it is Fallout or Fallout 2 (no root: the source's mount is the install's), else the
    ///     Fallout install found around the source's path (<see cref="FalloutScriptInstall.TryLocate" />, which reads the
    ///     disk), else none.
    /// </summary>
    /// <param name="session">The opened source.</param>
    /// <returns>The game and, when it was found around the source, the install root; or null.</returns>
    internal static (BethesdaGame Game, string? InstallRoot)? Locate(AssetBrowseSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Profile is { Game: BethesdaGame.Fallout1 or BethesdaGame.Fallout2 } profile)
        {
            return (profile.Game, null);
        }

        return FalloutScriptInstall.TryLocate(session.SourcePath, out var game, out var root) ? (game, root) : null;
    }

    /// <summary>What the pane shows for a script (<see cref="FalloutScriptPreview" />).</summary>
    /// <param name="session">The opened source the node belongs to.</param>
    /// <param name="node">The script.</param>
    /// <param name="strings">The catalog of the cut line's words.</param>
    /// <param name="cancellationToken">Checked before the read, the lookup of the install and the listing.</param>
    /// <returns>The listing, or why there is none.</returns>
    internal static FalloutScriptPreview Prepare(AssetBrowseSession session, AssetNode node, IStringCatalog strings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(strings);
        cancellationToken.ThrowIfCancellationRequested();
        var files = session.FileSystem;
        var read = files.TryReadAllBytesBounded(node.VirtualPath, FalloutScriptFile.MaximumFileBytes);
        if (read is null)
        {
            return new FalloutScriptPreview(FalloutScriptPreviewOutcome.Unreadable, null);
        }

        var name = EnginePath.FileName(node.VirtualPath);
        cancellationToken.ThrowIfCancellationRequested();
        if (Locate(session) is not { } located)
        {
            var outcome = HasScriptShape(read.Data, name)
                ? FalloutScriptPreviewOutcome.NoGame
                : FalloutScriptPreviewOutcome.NotAScript;
            return new FalloutScriptPreview(outcome, null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (located.InstallRoot is { } root)
        {
            using var install = FalloutScriptInstall.Open(located.Game, root);
            return Write(read.Data, name, located.Game, install.ListingContext, strings);
        }

        return Write(read.Data, name, located.Game, ContextOf(files), strings);
    }

    /// <summary>
    ///     What the listing knows of a source opened as the install: its <c>SCRIPTS.LST</c> and, by the list rule, the
    ///     message file of a list number, each read once through the source's mount when the listing first asks for it.
    /// </summary>
    /// <param name="files">The source's mount.</param>
    /// <returns>The context.</returns>
    internal static FalloutScriptListingContext ContextOf(IGameFileSystem files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var listBytes = files.TryReadAllBytesBounded(FalloutScriptList.Path, MaximumListBytes)?.Data;
        var list = listBytes is null ? null : FalloutScriptList.Parse(listBytes);
        var messages = new Dictionary<int, FalloutMessageFile?>();
        return new FalloutScriptListingContext
        {
            List = list,
            Messages = listNumber =>
            {
                if (messages.TryGetValue(listNumber, out var cached))
                {
                    return cached;
                }

                var path = list?.MessageFileFor(listNumber);
                var bytes = path is null
                    ? null
                    : files.TryReadAllBytesBounded(path, FalloutMessagePreviewSource.MaximumBytes)?.Data;
                var file = bytes is null ? null : FalloutMessageFile.Parse(bytes, path!);
                messages[listNumber] = file;
                return file;
            }
        };
    }

    /// <summary>The listing of a script's bytes with a game and a context, cut as the pane shows it.</summary>
    private static FalloutScriptPreview Write(byte[] bytes, string name, BethesdaGame game,
        FalloutScriptListingContext context,
        IStringCatalog strings)
    {
        var highlights = new List<FalloutListingHighlight>();
        var listing = FalloutScriptFile.TryParse(bytes, name, game, out var file, out var error)
            ? FalloutScriptListing.Write(file, context, highlights)
            : FalloutScriptListing.WriteUnread(name, game, bytes.Length, error);
        var shown = FalloutRecordDetailBuilder.Cut(listing, FalloutRecordDetailBuilder.ListingLines, strings);
        if (!ReferenceEquals(shown, listing))
        {
            // Cut replaces everything after the last retained LF with a localized one-line footer and LF.
            var end = shown.LastIndexOf('\n', shown.Length - 2) + 1;
            highlights.RemoveAll(span => span.Start + span.Length > end);
        }

        return new FalloutScriptPreview(FalloutScriptPreviewOutcome.Listing, shown) { Highlights = highlights };
    }

    /// <summary>
    ///     Whether bytes have a Fallout script's shape, which no game decides: the tables locate and the 42-byte
    ///     bootstrap is the standard one (in every script of the six builds). The table passed only lets the reader run;
    ///     nothing it names is kept or shown.
    /// </summary>
    private static bool HasScriptShape(byte[] bytes, string name)
    {
        return FalloutScriptFile.TryParse(bytes, name, BethesdaGame.Fallout2, out var file, out _, walkStacks: false) &&
               file.HasStandardBootstrap;
    }
}

/// <summary>What <see cref="FalloutScriptPreviewSource.Prepare" /> found for a script.</summary>
internal enum FalloutScriptPreviewOutcome
{
    /// <summary>The statement listing, written with an install's game.</summary>
    Listing,

    /// <summary>A Fallout script with no Fallout install around it: the pane says it does not say its game.</summary>
    NoGame,

    /// <summary>No install around it and no Fallout script's shape: the pane's no-preview line, as before.</summary>
    NotAScript,

    /// <summary>No layer of the source holds a readable copy within the reader's bound.</summary>
    Unreadable
}

/// <summary>The pane's view of a script: an outcome and, for <see cref="FalloutScriptPreviewOutcome.Listing" />, the text.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="Listing">The listing as shown, or null for any other outcome.</param>
internal sealed record FalloutScriptPreview(FalloutScriptPreviewOutcome Outcome, string? Listing)
{
    /// <summary>Only spans inside the displayed part of the original listing, excluding its cut notice.</summary>
    public IReadOnlyList<FalloutListingHighlight> Highlights { get; init; } = [];
}
