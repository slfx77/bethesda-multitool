using System.Globalization;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the Explore &gt; Assets preview says about where the game places a Daggerfall model: the short line beside
///     the model's name and node count, and the detail behind the Info button beside it (tooltip, flyout), from the
///     <c>BLOCKS.BSA</c> beside the archive the model came from (<see cref="DaggerfallModelPlacementIndex" />).
///     <para>
///         Only a Daggerfall ARCH3D record listed under its own id has a note: a later record of a repeated id
///         (<c>id~k</c>) is not the record the game's lookup takes, and a mesh of another game has no block archive. No
///         note at all (null) when BLOCKS.BSA is missing or does not read completely: the pane then says nothing about
///         placement, never "never placed".
///     </para>
/// </summary>
/// <param name="Placement">The model's counts.</param>
internal sealed record ClassicMeshPlacementNote(DaggerfallModelPlacement Placement)
{
    /// <summary>
    ///     The status line of a model with a note; {0} its name, {1} its node count, {2} the placement line.
    /// </summary>
    internal const string StatusKey = "AssetPreview_MeshFormatPlacement";

    /// <summary>
    ///     The note for <paramref name="node" />, or null. Reads BLOCKS.BSA the first time an install's model is asked
    ///     for, so it runs where the preview's mesh is prepared, off the window's thread, and never for a gallery tile.
    ///     The preview loads the mesh first and asks for the note after it; a read or parse failure here
    ///     (<see cref="DaggerfallModelPlacementIndex.IsArchiveReadFailure" />) answers null, so the model is still
    ///     shown and only the placement line is absent.
    /// </summary>
    /// <param name="session">The browse session.</param>
    /// <param name="node">A mesh node the preview admitted.</param>
    /// <returns>The note, or null.</returns>
    internal static ClassicMeshPlacementNote? TryDescribe(AssetBrowseSession session, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        try
        {
            return TryModelId(node.Name, out var modelId) && IsDaggerfall(session, node)
                   && ClassicCompanionDirectory.ArchiveDirectory(session.SourcePath, session.Profile) is { } directory
                ? TryDescribe(directory, modelId)
                : null;
        }
        catch (Exception e) when (DaggerfallModelPlacementIndex.IsArchiveReadFailure(e))
        {
            return null;
        }
    }

    /// <summary>
    ///     The note for <paramref name="modelId" /> from the BLOCKS.BSA in <paramref name="archiveDirectory" />, or
    ///     null when that archive is absent, unreadable or holds a block that fails to parse.
    /// </summary>
    /// <param name="archiveDirectory">The directory holding ARCH3D.BSA (ARENA2).</param>
    /// <param name="modelId">The ARCH3D object id.</param>
    /// <returns>The note, or null.</returns>
    internal static ClassicMeshPlacementNote? TryDescribe(string archiveDirectory, uint modelId)
    {
        ArgumentNullException.ThrowIfNull(archiveDirectory);
        try
        {
            return DaggerfallModelPlacementIndex.TryDescribe(archiveDirectory, modelId) is { } placement
                ? new ClassicMeshPlacementNote(placement)
                : null;
        }
        catch (Exception e) when (DaggerfallModelPlacementIndex.IsArchiveReadFailure(e))
        {
            return null;
        }
    }

    /// <summary>
    ///     The id a node is listed under when it is the first record of that id; false for <c>id~k</c> or a name.
    /// </summary>
    /// <param name="name">The node's listed name.</param>
    /// <param name="modelId">The id.</param>
    /// <returns>True for a canonical decimal id.</returns>
    internal static bool TryModelId(string name, out uint modelId)
    {
        ArgumentNullException.ThrowIfNull(name);
        modelId = 0;
        return XnGineBsaBackend.TryParseNumberedName(name, out var recordName, out var occurrence) && occurrence == 0
               && uint.TryParse(recordName, NumberStyles.None, CultureInfo.InvariantCulture, out modelId);
    }

    /// <summary>The status line: the model's name, its node count and the placement line.</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="name">The model's name.</param>
    /// <param name="nodes">The scene's node count.</param>
    /// <returns>The line.</returns>
    internal string Status(IStringCatalog catalog, string name, int nodes)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Format(StatusKey, name, nodes, DaggerfallModelPlacementText.Line(catalog, Placement));
    }

    /// <summary>The detail behind the line, one fact a line.</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>The detail.</returns>
    internal string Detail(IStringCatalog catalog)
    {
        return DaggerfallModelPlacementText.Detail(catalog, Placement);
    }

    /// <summary>
    ///     Whether the session's game is Daggerfall, decided as the preview decides it
    ///     (<see cref="ClassicMeshPreviewSource" />): the session's own profile, the install around its source, or an
    ///     opened numbered XnGine BSA (only ARCH3D.BSA is one).
    /// </summary>
    /// <param name="session">The browse session.</param>
    /// <param name="node">The mesh node.</param>
    /// <returns>True for Daggerfall.</returns>
    private static bool IsDaggerfall(AssetBrowseSession session, AssetNode node)
    {
        return session.Profile?.Game == BethesdaGame.Daggerfall
               || (ClassicGameLocator.DetectRootForFile(session.SourcePath)?.Profile.Game
                   ?? ClassicGameLocator.DetectFromDirectory(session.SourcePath)?.Game) == BethesdaGame.Daggerfall
               || ClassicMeshPreviewSource.IsNumberedXnGineBsaRecord(session, node);
    }
}
