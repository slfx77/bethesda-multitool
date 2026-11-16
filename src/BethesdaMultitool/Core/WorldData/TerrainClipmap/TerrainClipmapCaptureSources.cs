using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     The two inputs of Fallout 76's ground grids for <c>render world-terrain --view perspective</c>
///     (FO76-GROUND-CLI design D2), found from the plugin's folder and the world's EditorID exactly as
///     <c>world lod --terrain</c> finds them (WorldLodCommand): the folder's mesh archives
///     (<see cref="BsaDiscovery.DiscoverInDirectory" />), the world's <c>.lod</c> grid through
///     <see cref="ObjectLodArchiveIndex.Open" />, the Data folder of the archive that holds it, and the loose
///     <c>Terrain\&lt;EditorID&gt;.btd</c> there (<see cref="BtdTerrainInjector.LooseBtdPath" />, matched through
///     <see cref="HostPath.TryResolveExisting" />). Either input missing is an absence with its reason; the caller
///     fails with it and never falls back to the near ground. Owns the index (its archive readers) until disposed. The
///     window (WorldView3DControl.Cells.cs) and <c>world lod</c> keep their own lines.
/// </summary>
internal sealed class TerrainClipmapCaptureSources : IDisposable
{
    private TerrainClipmapCaptureSources(ObjectLodArchiveIndex? index, string? btdPath, string? absence)
    {
        Index = index;
        BtdPath = btdPath;
        Absence = absence;
    }

    /// <summary>The world's object LOD index (its <c>.lod</c> grid: <c>Index.Settings</c>); null when absent.</summary>
    internal ObjectLodArchiveIndex? Index { get; }

    /// <summary>The loose terrain file; null when absent.</summary>
    internal string? BtdPath { get; }

    /// <summary>Why the grids cannot be loaded; null when both inputs were found.</summary>
    internal string? Absence { get; }

    /// <summary>True when both inputs were found.</summary>
    [MemberNotNullWhen(true, nameof(Index), nameof(BtdPath))]
    internal bool IsFound => Index is not null && BtdPath is not null;

    /// <summary>
    ///     Finds the <c>.lod</c> grid and the loose terrain file of a world. Opens the mesh archives' readers (owned by
    ///     the result when found, closed otherwise); never opens the terrain file.
    /// </summary>
    /// <param name="pluginPath">The plugin; its folder is searched for mesh archives (or its Data child).</param>
    /// <param name="worldEditorId">The world's EditorID; null, empty or white space is an absence.</param>
    /// <param name="token">Cancels between archives.</param>
    /// <returns>The sources, found or with the absence text.</returns>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    internal static TerrainClipmapCaptureSources Locate(string pluginPath, string? worldEditorId,
        CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginPath);
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(worldEditorId))
        {
            return Absent("the worldspace has no EditorID");
        }

        if (Path.GetDirectoryName(Path.GetFullPath(pluginPath)) is not { } directory)
        {
            return Absent("the plugin has no folder");
        }

        var archives = BsaDiscovery.DiscoverInDirectory(directory).MeshesBsaPaths;
        ObjectLodArchiveIndex? index = null;
        try
        {
            index = ObjectLodArchiveIndex.Open(archives, worldEditorId, out var absence, token);
            if (index is null)
            {
                return Absent(absence ?? "the object LOD index did not open");
            }

            // As world lod --terrain: the Data folder is the one the .lod's archive came from, and on a case-sensitive
            // host the file is matched ignoring case.
            var dataDirectory = Path.GetDirectoryName(index.SettingsArchivePath) ?? directory;
            var loosePath = BtdTerrainInjector.LooseBtdPath(dataDirectory, worldEditorId);
            var btdPath = HostPath.TryResolveExisting(dataDirectory, Path.GetRelativePath(dataDirectory, loosePath));
            if (btdPath is null || !File.Exists(btdPath))
            {
                return Absent("no terrain file " + loosePath);
            }

            var result = new TerrainClipmapCaptureSources(index, btdPath, null);
            index = null;
            return result;
        }
        finally
        {
            index?.Dispose();
        }
    }

    /// <summary>Closes the index's archive readers.</summary>
    public void Dispose()
    {
        Index?.Dispose();
    }

    private static TerrainClipmapCaptureSources Absent(string absence)
    {
        return new TerrainClipmapCaptureSources(null, null, absence);
    }
}
