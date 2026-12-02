using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;

/// <summary>One cell's loaded terrain mesh and the grid square it belongs to.</summary>
/// <param name="Mesh">The runtime terrain mesh read from the cell's loaded LAND data.</param>
/// <param name="GridX">The cell's grid X, which names the GLB part.</param>
/// <param name="GridY">The cell's grid Y, which names the GLB part.</param>
internal readonly record struct CellTerrain(RuntimeTerrainMesh Mesh, int GridX, int GridY);

/// <summary>
///     The "GLB (cell terrain)" export, shared by the command line's <c>world cell --export-glb</c> and the Maps
///     pane's "Export as GLB (cell terrain)": one cell's runtime terrain mesh written by
///     <see cref="TerrainGlbExporter" /> to a hidden file beside the target, then moved over it in one step, so an
///     existing file is replaced only by a complete one. Only memory dumps carry a runtime terrain mesh
///     (<see cref="CellRecord.RuntimeTerrainMesh" />); a plugin's or a save's LAND heights have no GLB writer yet.
/// </summary>
internal static class CellTerrainGlbExport
{
    /// <summary>The terrain the GUI offers to export: an exterior, gridded cell with a loaded terrain mesh.</summary>
    /// <param name="cell">The selected cell, or null.</param>
    /// <param name="terrain">The cell's mesh and grid square when the method returns true.</param>
    /// <returns>Whether the cell can be exported.</returns>
    public static bool TryGetTerrain(CellRecord? cell, out CellTerrain terrain)
    {
        if (cell is { IsInterior: false, GridX: int gridX, GridY: int gridY, RuntimeTerrainMesh: { } mesh })
        {
            terrain = new CellTerrain(mesh, gridX, gridY);
            return true;
        }

        terrain = default;
        return false;
    }

    /// <summary>The file name a save picker suggests: the cell's editor ID (when it has one) and grid square.</summary>
    /// <param name="cell">The exported cell.</param>
    /// <param name="terrain">Its terrain, from <see cref="TryGetTerrain" />.</param>
    /// <returns>A file name ending in <c>.glb</c> with no characters a file system rejects.</returns>
    public static string SuggestedFileName(CellRecord cell, CellTerrain terrain)
    {
        ArgumentNullException.ThrowIfNull(cell);
        var stem = string.IsNullOrWhiteSpace(cell.EditorId) ? "cell" : cell.EditorId.Trim();
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(stem.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        return $"{safe}_{terrain.GridX}_{terrain.GridY}_terrain.glb";
    }

    /// <summary>
    ///     Writes the terrain to <paramref name="outputPath" />: the GLB goes to a hidden temporary file in the same
    ///     folder (created when missing) and replaces the target only once complete; a failure or a cancellation
    ///     leaves an existing target as it was. The caller has already confirmed replacing an existing file.
    /// </summary>
    /// <param name="terrain">The cell's terrain.</param>
    /// <param name="outputPath">The GLB file to write.</param>
    /// <param name="cancellationToken">Stops the export before the target is replaced.</param>
    /// <returns>A task that completes once the file is in place.</returns>
    /// <exception cref="ArgumentException">The terrain has no mesh, or the path names no file.</exception>
    public static Task WriteAsync(CellTerrain terrain, string outputPath, CancellationToken cancellationToken)
    {
        if (terrain.Mesh is null)
        {
            throw new ArgumentException("The terrain has no mesh.", nameof(terrain));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        var fullPath = Path.GetFullPath(outputPath);
        if (Path.GetDirectoryName(fullPath) is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
        }

        return AtomicFileWriter.WriteAsync(
            fullPath,
            (temporaryPath, token) =>
            {
                token.ThrowIfCancellationRequested();
                TerrainGlbExporter.Export(terrain.Mesh, terrain.GridX, terrain.GridY, temporaryPath);
                return Task.CompletedTask;
            },
            cancellationToken: cancellationToken);
    }
}
