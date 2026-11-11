using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     What the per-cell bake needs to know about Fallout 4 precombined art (FO4-PRECOMBINE rule R6b, BMT's art gate,
///     not the engine's): whether any <c>* - Geometry.csg</c> is mounted, and whether a key's <c>_OC.NIF</c> resolves
///     in the mounted mesh sources. It owns nothing: the archive set and the geometry set belong to the reference
///     pipeline and its mesh cache.
/// </summary>
/// <param name="meshArchives">The mesh sources the decoder reads the NIF from.</param>
/// <param name="geometry">The geometry set the decoder reads the records from; null when no <c>.csg</c> exists.</param>
internal sealed class CombinedArtSource(MeshArchiveSet meshArchives, Lazy<CombinedSharedGeometrySet?> geometry)
    : ICombinedArtSource
{
    /// <summary>Whether a geometry set exists. The first call enumerates the directories; no file is opened.</summary>
    public bool HasGeometryFiles => geometry.Value is not null;

    /// <summary>
    ///     Whether <paramref name="modelPath" /> resolves to one entry of the mounted mesh sources, by the path the
    ///     decoder will ask for (<see cref="ReferenceModelPath.Normalize" />) and a recent probe
    ///     (<see cref="MeshArchiveSet.ContainsRecent" />). No bytes are read.
    /// </summary>
    /// <param name="modelPath">The R7 path, e.g. <c>PreCombined\0000E095_00000000_OC.NIF</c>.</param>
    /// <returns>True when the NIF can be drawn from.</returns>
    public bool HasModel(string modelPath) => meshArchives.ContainsRecent(ReferenceModelPath.Normalize(modelPath));

    /// <summary>
    ///     The directories the <c>.csg</c> files are looked for in, in mount order: the directory of each archive mount
    ///     and each loose-directory mount itself (a loose mount is the Data folder), each once, ordinal-ignore-case.
    /// </summary>
    /// <param name="plan">The mesh sources' plan.</param>
    /// <returns>The directories.</returns>
    internal static IReadOnlyList<string> GeometryDirectories(AssetSourcePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new List<string>();
        foreach (var mount in plan.Mounts)
        {
            var directory = mount.Kind == AssetMountKind.LooseDirectory ? mount.Path : Path.GetDirectoryName(mount.Path);
            if (string.IsNullOrEmpty(directory))
            {
                continue;
            }

            directory = Path.TrimEndingDirectorySeparator(directory);
            if (seen.Add(directory))
            {
                directories.Add(directory);
            }
        }

        return directories;
    }
}
