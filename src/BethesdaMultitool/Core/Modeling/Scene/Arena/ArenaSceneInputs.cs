using BethesdaMultitool.Core.Formats.Arena;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>What a reader hands the shared Arena scene read.</summary>
/// <param name="FormatId">The reader's format id, which the document carries.</param>
/// <param name="Name">The document's name: the file's stem.</param>
/// <param name="Sha256">The source's SHA-256, its provenance.</param>
/// <param name="Width">The map's width in voxels (64 for an RMD chunk), for marker positions.</param>
/// <param name="Levels">The levels to build, in file order.</param>
/// <param name="DefaultLevel">The level whose scene is the document's default.</param>
/// <param name="Map">The parsed map whose markers are listed, or null for an RMD chunk.</param>
/// <param name="SourceRow">The reader's own source row (the map or chunk row).</param>
/// <param name="SourceDiagnostics">The reader's own diagnostics, listed first.</param>
internal sealed record ArenaSceneInputs(
    string FormatId,
    string Name,
    string Sha256,
    int Width,
    IReadOnlyList<ArenaSceneLevel> Levels,
    int DefaultLevel,
    ArenaMifFile? Map,
    SceneNativeState SourceRow,
    IReadOnlyList<SceneDiagnostic> SourceDiagnostics)
{
    /// <summary>
    ///     The world view's palette light request (<see cref="ArenaScenePaletteLight" />), or null: a read nobody asks for
    ///     light (a conversion, the Assets pane, the CLI) keeps the viewer-lit materials.
    /// </summary>
    public ArenaSceneLightRequest? Light { get; init; }
}
