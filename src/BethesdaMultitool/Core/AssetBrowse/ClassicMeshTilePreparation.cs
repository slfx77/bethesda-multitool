using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>One classic mesh prepared for its gallery tile, or why it was not.</summary>
/// <param name="Outcome">What preparation found.</param>
/// <param name="Scene">The preview's scene when <see cref="ClassicMeshTileOutcome.Prepared" />, else null.</param>
/// <param name="Read">The one bounded read the scene came from, or null when nothing was read.</param>
/// <param name="Detail">The 3dfx tag, or the reader's failure message; null otherwise.</param>
/// <param name="Bytes">The entry's listed size.</param>
/// <param name="Budget">The read budget that applied.</param>
internal sealed record ClassicMeshTilePreparation(ClassicMeshTileOutcome Outcome, BethesdaViewerScene? Scene,
    GameFileReadResult? Read, string? Detail, long Bytes, long Budget);
