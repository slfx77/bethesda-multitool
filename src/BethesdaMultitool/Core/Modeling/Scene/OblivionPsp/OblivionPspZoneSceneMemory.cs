using System.Globalization;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     The memory estimate of one Oblivion PSP zone (psp-zone-export), so Shared's gate admits the item against what the
///     read decodes rather than the entry's few megabytes.
/// </summary>
/// <remarks>
///     <para>
///         Source bytes: the zone entry's length. Working bytes: the decoded raster bound of the pack's persistent
///         dictionaries, which every zone's texture chain keeps live (each raster's structure payload times 8, the same
///         conservative authored-mip RGBA bound <c>RwPspTextureDictionaryRaster.TryDecode</c> checks; design review R-14),
///         plus <see cref="EntryFactor" /> times the entry's length for the zone's own rasters (that bound over every byte
///         of the entry) and its decoded world, placed meshes and vertex lists (Assumed), plus the writer workspace
///         (<see cref="BethesdaModelWorkflow.WriterWorkspaceBytes" />). The pack's catalog is read once per source and not
///         charged per zone (Inferred small: per-zone summaries and the raster-name index); the integration records the
///         measured peak of <c>scene convert GR.ARC --all</c> over 2006-11-21, whose Rhalta_2 (6,363,052 bytes) is the
///         largest zone.
///     </para>
/// </remarks>
internal static class OblivionPspZoneSceneMemory
{
    /// <summary>
    ///     The working bytes charged per entry byte: 8 for the zone's own rasters (the raster bound over the whole entry) and
    ///     8 for the decoded world, placed meshes and vertex lists (Assumed).
    /// </summary>
    public const long EntryFactor = 16;

    /// <summary>The decoded raster bound per stored raster byte (RwPspTextureDictionaryRaster.TryDecode's).</summary>
    public const long RasterFactor = 8;

    /// <summary>Estimates a zone item read through <see cref="OblivionPspZoneSource" />.</summary>
    /// <param name="item">The planned input.</param>
    /// <param name="estimate">The estimate, when the item is a zone.</param>
    /// <param name="cancellationToken">Cancels the catalog build the estimate may wait for.</param>
    /// <returns>True when the item is served by a zone source.</returns>
    public static bool TryEstimate(ModelInputItem item, out ModelMemoryEstimate? estimate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();
        estimate = null;
        if (item.Source.Source is not OblivionPspZoneSource zones)
        {
            return false;
        }

        var length = item.Source.Length ?? OblivionPspZoneSource.MaximumZoneBytes;
        var persistent = PersistentRasterBytes(zones.Catalog(cancellationToken).Persistent);
        var working = checked(persistent + EntryFactor * length + BethesdaModelWorkflow.WriterWorkspaceBytes);
        estimate = new ModelMemoryEstimate(length, working, string.Create(CultureInfo.InvariantCulture,
            $"Oblivion PSP zone: the {length}-byte entry; the pack's persistent dictionaries' decoded raster bound " +
            $"({persistent} bytes: stored raster payload x {RasterFactor}), {EntryFactor} x the entry for the zone's own " +
            $"rasters and its decoded geometry (Assumed), and {BethesdaModelWorkflow.WriterWorkspaceBytes / (1024 * 1024)} " +
            $"MiB of writer workspace."));
        return true;
    }

    /// <summary>The decoded raster bound of the persistent dictionaries: each raster's structure payload x 8.</summary>
    /// <param name="persistent">The pack's persistent dictionaries.</param>
    /// <returns>The bound in bytes.</returns>
    public static long PersistentRasterBytes(OblivionPspPersistentDictionaries persistent)
    {
        ArgumentNullException.ThrowIfNull(persistent);
        long total = 0;
        foreach (var live in persistent.LoadOrder)
        {
            foreach (var raster in live.Dictionary?.Rasters ?? [])
            {
                total = checked(total + raster.Structure.Payload.Length * RasterFactor);
            }
        }

        return total;
    }
}
